# 脚本共用：游戏锁、内容检查与构建部署。play、run-autotest、wiki、release、build 都先 dot-source 本文件。
$ErrorActionPreference = "Stop"
$Repo = Split-Path $PSScriptRoot -Parent
$GameDir = "$(dotnet msbuild (Join-Path $Repo "src/RwTerraria") -t:PrintRainWorldDir -nologo -v:m)".Trim()
if (-not (Test-Path (Join-Path $GameDir "RainWorld.exe"))) { throw "找不到雨世界，请检查 LocalPaths.props 中的 RainWorldDir。" }

# 构建、部署、启动游戏都独占同一把全局锁（多个 worktree 共用一个游戏目录）。返回持有的锁，用 Unlock-Game 释放。
function Lock-Game([int]$MaxWaitMin = 30) {
    $m = New-Object System.Threading.Mutex($false, "Global\rwterraria-autotest")
    $deadline = (Get-Date).AddMinutes($MaxWaitMin)
    while ($true) {
        try { if ($m.WaitOne(30000)) { break } }
        catch [System.Threading.AbandonedMutexException] { break }
        if ((Get-Date) -gt $deadline) { throw "等待游戏锁超时。" }
        Write-Host "正在等待其他开发工具完成…"
    }
    if (Get-Process RainWorld -ErrorAction SilentlyContinue) { $m.ReleaseMutex(); throw "雨世界已在运行。" }
    return $m
}

function Unlock-Game($m) { $m.ReleaseMutex(); $m.Dispose() }

# 先过内容检查（几秒），再构建部署。$Out 为空时部署到游戏目录；否则部署到 $Out（发版用暂存目录）。
function Build-Mod([string]$Out = "", [string]$Config = "Debug", [switch]$SkipCheck) {
    if (-not $SkipCheck) {
        dotnet run --project (Join-Path $Repo "tools\ContentCheck") -- $Repo
        if ($LASTEXITCODE -ne 0) { throw "内容检查未通过" }
    }
    $deployArgs = @("-p:Deploy=true")
    if ($Out) { $deployArgs += "-p:ModDir=$Out" }
    dotnet build (Join-Path $Repo "src\RwTerraria") -c $Config -v q -nologo @deployArgs
    if ($LASTEXITCODE -ne 0) { throw "构建失败" }
}
