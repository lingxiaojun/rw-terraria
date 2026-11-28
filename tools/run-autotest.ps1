# 执行一个游戏内场景脚本：加全局锁，构建、放置配置、启动游戏、等待退出、清理。PASS 时不留输出；FAIL 时输出留在 %TEMP%\rwterraria-autotest\<场景名>。
# 用法：powershell -File tools/run-autotest.ps1 <场景.json> [-TimeoutSec 180] [-MaxWaitMin 30] [-Keep]（-Keep：PASS 也保留输出，看截图用）
# 场景里有 client 时是联机测试：本机再开一个游戏进程当客户端（走 Meadow 局域网），两边都 PASS 才算通过；client 里写客户端的 steps。
param(
    [Parameter(Position = 0)][string]$Test,
    [int]$TimeoutSec = 180,
    [int]$MaxWaitMin = 30,
    [switch]$Keep
)
if (-not $Test) { throw "give a scenario json" }
. (Join-Path $PSScriptRoot "common.ps1")
$testPath = (Resolve-Path -LiteralPath $Test).Path

# 拾荒者城市的场景要先在同目录 run-note.md 写清问题、证据、不跑会怎样和次数（最多 4），一份说明只够启动这么多次，防止出了问题就重跑
function Assert-RunNote([string]$path) {
    if ((Split-Path $path -Leaf) -notmatch '^scav-') { return }
    $note = Join-Path (Split-Path $path) "run-note.md"
    $usedFile = "$note.used"
    $text = if (Test-Path $note) { Get-Content $note -Raw -Encoding UTF8 } else { "" }
    $fields = "问题", "证据", "不跑会怎样", "次数"
    $blank = @($fields | Where-Object { $text -notmatch "(?m)^$_：[ \t]*[^\s]" })
    if ($blank) { Write-Host "拒绝启动：run-note.md 缺 $($blank -join '、')。先看日志、图和源码找到原因，写清这次要回答什么，不要问用户。"; exit 3 }
    $limit = [Math]::Max(1, [Math]::Min(4, [int]([regex]::Match($text, "(?m)^次数：[ \t]*(\d+)").Groups[1].Value)))
    $stamp = (Get-Item $note).LastWriteTimeUtc.Ticks
    $used = 0
    if (Test-Path $usedFile) { $old = (Get-Content $usedFile -Raw).Trim() -split " "; if ($old[0] -eq "$stamp") { $used = [int]$old[1] } }
    if ($used -ge $limit) { Write-Host "拒绝启动：这份 run-note.md 的 $limit 次已用完。先看上次结果，判断是否真要再跑；要跑就重写说明，写明这次和上次有什么不同，不要问用户。"; exit 3 }
    Set-Content $usedFile "$stamp $($used + 1)"
}
Assert-RunNote $testPath

$name = (Get-Content $testPath -Raw -Encoding UTF8 | ConvertFrom-Json).name
if (-not $name) { $name = "unnamed" }
$outRoot = Join-Path $env:TEMP "rwterraria-autotest"

function Invoke-Test([string]$path) {
    $sessionRoot = Join-Path $env:USERPROFILE "AppData\LocalLow\Videocult\Rain World"
    $regKey = "HKCU\Software\Videocult\Rain World"
    $regBackup = Join-Path $env:TEMP "rwterraria-autotest-reg.reg"
    # 游戏启动时应用 mod 会改写启用列表，测试后恢复
    $modList = Join-Path $GameDir "RainWorld_Data\StreamingAssets\enabledMods.txt"
    $modListBackup = Join-Path $env:TEMP "rwterraria-autotest-enabledMods.txt"
    $config = Join-Path $GameDir "rwterraria-autotest.json"
    $outDir = Join-Path $outRoot $name

    $cfg = Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json
    $cfg | Add-Member -NotePropertyName name -NotePropertyValue $name -Force
    $cfg | Add-Member -NotePropertyName outputDir -NotePropertyValue $outRoot -Force

    # 持锁期间残留的配置/存档只可能来自被杀掉的旧运行
    Remove-Item $config -ErrorAction SilentlyContinue
    Get-ChildItem $sessionRoot -Directory -Filter "rwterraria_autotest*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item $outDir -Recurse -Force -ErrorAction SilentlyContinue
    $client = $cfg.client
    $clientConfig = Join-Path $env:TEMP "rwterraria-autotest-client.json"
    $sync = Join-Path $env:TEMP "rwterraria-autotest-sync"
    if ($client) {
        Remove-Item $sync -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory $sync | Out-Null
        $cfg.PSObject.Properties.Remove("client")
        $cfg | Add-Member -NotePropertyName online -NotePropertyValue ([pscustomobject]@{ role = "host"; sync = $sync }) -Force
        foreach ($k in "speed", "vanilla", "timeoutSec", "difficulty") { if ($cfg.$k -ne $null -and $client.$k -eq $null) { $client | Add-Member -NotePropertyName $k -NotePropertyValue $cfg.$k } }
        $client | Add-Member -NotePropertyName name -NotePropertyValue "$name-client" -Force
        $client | Add-Member -NotePropertyName outputDir -NotePropertyValue $outRoot -Force
        $client | Add-Member -NotePropertyName online -NotePropertyValue ([pscustomobject]@{ role = "client"; sync = $sync }) -Force
        Remove-Item (Join-Path $outRoot "$name-client") -Recurse -Force -ErrorAction SilentlyContinue
        [IO.File]::WriteAllText($clientConfig, ($client | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding $false))
    }
    [IO.File]::WriteAllText($config, ($cfg | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding $false))

    # Unity 退出时会把窗口模式写入注册表，测试后恢复
    cmd /c ('reg export "{0}" "{1}" /y >nul 2>&1' -f $regKey, $regBackup)
    Copy-Item $modList $modListBackup -Force
    try {
        # 本 mod 的必需前置（modinfo requirements）测试时一并启用：按 id 在创意工坊目录里找到它，加进启用列表
        $workshop = Join-Path $GameDir "..\..\workshop\content\312520"
        foreach ($id in (Get-Content (Join-Path $Repo "mod/modinfo.json") -Raw -Encoding UTF8 | ConvertFrom-Json).requirements) {
            $dir = Get-ChildItem $workshop -Directory | Where-Object { (Test-Path "$($_.FullName)\modinfo.json") -and (Get-Content "$($_.FullName)\modinfo.json" -Raw | ConvertFrom-Json).id -eq $id } | Select-Object -First 1
            if (-not $dir) { throw "找不到必需前置 $id，请先在创意工坊订阅" }
            $line = "[WORKSHOP]$($dir.FullName)"
            $cur = [IO.File]::ReadAllText($modList)
            if (-not $cur.Contains($line)) { [IO.File]::WriteAllText($modList, $cur.TrimEnd() + "`r`n" + $line) }
        }
        $window = "-screen-fullscreen", "0", "-screen-width", "1366", "-screen-height", "768"
        $proc = Start-Process (Join-Path $GameDir "RainWorld.exe") -ArgumentList $window -WorkingDirectory $GameDir -PassThru
        try { $proc.PriorityClass = "BelowNormal" } catch { }
        $procs = @($proc)
        if ($client) {
            Start-Sleep -Seconds 5
            $procs += Start-Process (Join-Path $GameDir "RainWorld.exe") -ArgumentList ($window + "+rwt_config", "`"$clientConfig`"") -WorkingDirectory $GameDir -PassThru
        }
        $deadline = (Get-Date).AddSeconds($TimeoutSec)
        foreach ($p in $procs) {
            $left = [Math]::Max(1000, ($deadline - (Get-Date)).TotalMilliseconds)
            if (-not $p.WaitForExit([int]$left)) {
                Write-Warning "timeout after $TimeoutSec s, killing game ($name)"
                Stop-Process -Id $p.Id -Force
                $p.WaitForExit()
            }
        }
    }
    finally {
        Remove-Item $config, $clientConfig -ErrorAction SilentlyContinue
        Remove-Item $sync -Recurse -Force -ErrorAction SilentlyContinue
        Get-ChildItem $sessionRoot -Directory -Filter "rwterraria_autotest*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        cmd /c ('reg import "{0}" >nul 2>&1' -f $regBackup)
        Remove-Item $regBackup -ErrorAction SilentlyContinue
        Copy-Item $modListBackup $modList -Force
        Remove-Item $modListBackup -ErrorAction SilentlyContinue
    }

    $dirs = @($outDir); if ($client) { $dirs += Join-Path $outRoot "$name-client" }
    $pass = $true
    foreach ($d in $dirs) {
        $logPath = Join-Path $d "log.txt"
        $result = if (Test-Path $logPath) { Select-String -Path $logPath -Pattern "RESULT: (\w+)" | Select-Object -Last 1 }
        if ($result -and $result.Matches[0].Groups[1].Value -eq "PASS") { continue }
        $pass = $false
        Write-Host "输出：$d"
        if ($result) { Write-Host $result.Line } elseif (Test-Path $logPath) { Write-Host "RESULT: none (game exited or was killed before finishing)" } else { Write-Host "no log written" }
    }
    if ($pass) { if ($Keep) { Write-Host "PASS，输出：$outRoot" } else { Remove-Item $outRoot -Recurse -Force } }
    return $pass
}

$lock = Lock-Game $MaxWaitMin
try {
    Build-Mod
    $ok = @(Invoke-Test $testPath)[-1]
    $code = if ($ok) { 0 } else { 1 }
}
finally { Unlock-Game $lock }
exit $code
