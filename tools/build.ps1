# 检查内容并构建、部署到游戏目录；-Start 再经 Steam 启动游戏（dev.bat 用）。
# 用法：powershell -File tools/build.ps1 [-SkipCheck] [-Start]
param([switch]$SkipCheck, [switch]$Start)
. (Join-Path $PSScriptRoot "common.ps1")
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
$lock = Lock-Game
try {
    Build-Mod -SkipCheck:$SkipCheck
    if ($Start) { Start-Process "steam://rungameid/312520" }
}
finally { Unlock-Game $lock }
