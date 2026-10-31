# 执行一个游戏内场景脚本：加全局锁，构建、放置配置、启动游戏、等待退出、清理。PASS 时不留输出；FAIL 时输出留在 %TEMP%\rwterraria-autotest\<场景名>。
# 用法：powershell -File scripts/run-autotest.ps1 <场景.json> [-TimeoutSec 180] [-MaxWaitMin 30] [-Keep]（-Keep：PASS 也保留输出，看截图用）
# 测试配置自包含；角色可在 character 对象中内联。联机测试写成 peers 数组（各带 online.role），同时启动多个游戏。
param(
    [Parameter(Position = 0)][string]$Test,
    [int]$TimeoutSec = 180,
    [int]$MaxWaitMin = 30,
    [switch]$Keep
)
if (-not $Test) { throw "give a scenario json" }
. (Join-Path $PSScriptRoot "common.ps1")
$testPath = (Resolve-Path -LiteralPath $Test).Path
$name = (Get-Content $testPath -Raw -Encoding UTF8 | ConvertFrom-Json).name
if (-not $name) { $name = "unnamed" }
$outRoot = Join-Path $env:TEMP "rwterraria-autotest"

# 运行一个测试，返回是否 PASS。配置里有 peers 时同时开多个游戏（联机测试），每个 peer 是一份完整配置，全部 PASS 才算通过。
function Invoke-Test([string]$path) {
    $sessionRoot = Join-Path $env:USERPROFILE "AppData\LocalLow\Videocult\Rain World"
    $regKey = "HKCU\Software\Videocult\Rain World"
    $regBackup = Join-Path $env:TEMP "rwterraria-autotest-reg.reg"
    # 游戏启动时应用 mod 会改写启用列表，测试后恢复
    $modList = Join-Path $GameDir "RainWorld_Data\StreamingAssets\enabledMods.txt"
    $modListBackup = Join-Path $env:TEMP "rwterraria-autotest-enabledMods.txt"

    $cfg = Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json
    $peers = @(if ($cfg.peers) { $cfg.peers } else { $cfg })
    $runs = @()
    for ($i = 0; $i -lt $peers.Count; $i++) {
        $p = $peers[$i]
        $peerName = if ($cfg.peers) { "$name-$($p.online.role)" } else { $name }
        $p | Add-Member -NotePropertyName name -NotePropertyValue $peerName -Force
        $p | Add-Member -NotePropertyName outputDir -NotePropertyValue $outRoot -Force
        # 单个配置用 rwterraria-autotest.json；多个用 -<序号>，游戏实例按启动顺序认领
        $file = if ($cfg.peers) { "rwterraria-autotest-$i.json" } else { "rwterraria-autotest.json" }
        $runs += [pscustomobject]@{ Config = (Join-Path $GameDir $file); OutDir = (Join-Path $outRoot $peerName); Cfg = $p; Proc = $null }
    }

    # 持锁期间残留的配置/存档只可能来自被杀掉的旧运行
    Get-ChildItem $GameDir -Filter "rwterraria-autotest*.*" | Where-Object { $_.Extension -in ".json", ".lock" } | Remove-Item -ErrorAction SilentlyContinue
    Get-ChildItem $sessionRoot -Directory -Filter "rwterraria_autotest*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    foreach ($r in $runs) {
        Remove-Item $r.OutDir -Recurse -Force -ErrorAction SilentlyContinue
        [IO.File]::WriteAllText($r.Config, ($r.Cfg | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding $false))
    }

    # Unity 退出时会把窗口模式写入注册表，测试后恢复
    cmd /c ('reg export "{0}" "{1}" /y >nul 2>&1' -f $regKey, $regBackup)
    Copy-Item $modList $modListBackup -Force
    try {
        foreach ($r in $runs) {
            $r.Proc = Start-Process (Join-Path $GameDir "RainWorld.exe") -WorkingDirectory $GameDir -PassThru
            # 多个实例同时应用 mod 会互相覆盖文件：等这个实例到主菜单（也已认领配置、占住默认端口）再开下一个
            if ($runs.Count -gt 1) {
                $log = Join-Path $r.OutDir "log.txt"
                $wait = (Get-Date).AddSeconds($TimeoutSec)
                while (-not ((Test-Path $log) -and (Select-String -Path $log -Pattern "main menu reached" -Quiet)) -and -not $r.Proc.HasExited -and (Get-Date) -lt $wait) { Start-Sleep -Seconds 2 }
            }
        }
        $deadline = (Get-Date).AddSeconds($TimeoutSec)
        foreach ($r in $runs) {
            $left = [Math]::Max(0, ($deadline - (Get-Date)).TotalMilliseconds)
            if (-not $r.Proc.WaitForExit([int]$left)) {
                Write-Warning "timeout after $TimeoutSec s, killing game ($($r.Cfg.name))"
                Stop-Process -Id $r.Proc.Id -Force
                $r.Proc.WaitForExit()
            }
        }
    }
    finally {
        foreach ($r in $runs) { Remove-Item $r.Config -ErrorAction SilentlyContinue }
        Get-ChildItem $sessionRoot -Directory -Filter "rwterraria_autotest*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        cmd /c ('reg import "{0}" >nul 2>&1' -f $regBackup)
        Remove-Item $regBackup -ErrorAction SilentlyContinue
        Copy-Item $modListBackup $modList -Force
        Remove-Item $modListBackup -ErrorAction SilentlyContinue
    }

    $allPass = $true
    foreach ($r in $runs) {
        $logPath = Join-Path $r.OutDir "log.txt"
        $result = if (Test-Path $logPath) { Select-String -Path $logPath -Pattern "RESULT: (\w+)" | Select-Object -Last 1 }
        if ($result -and $result.Matches[0].Groups[1].Value -eq "PASS") { continue }
        $allPass = $false
        Write-Host "输出：$($r.OutDir)"
        if ($result) { Write-Host $result.Line } elseif (Test-Path $logPath) { Write-Host "RESULT: none (game exited or was killed before finishing)" } else { Write-Host "no log written" }
    }
    if ($allPass) { if ($Keep) { Write-Host "PASS，输出：$outRoot" } else { Remove-Item $outRoot -Recurse -Force }; return $true }
    return $false
}

$lock = Lock-Game $MaxWaitMin
try {
    Build-Mod
    $ok = @(Invoke-Test $testPath)[-1]
    $code = if ($ok) { 0 } else { 1 }
}
finally { Unlock-Game $lock }
exit $code
