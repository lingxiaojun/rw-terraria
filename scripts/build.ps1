# 检查内容并构建、部署到游戏目录（不启动游戏）。-Release 用于在游戏内上传创意工坊前部署。
# 用法：powershell -File scripts/build.ps1 [-SkipCheck] [-Release]
param([switch]$SkipCheck, [switch]$Release)
. (Join-Path $PSScriptRoot "common.ps1")
$config = if ($Release) { "Release" } else { "Debug" }
$lock = Lock-Game
try { Build-Mod "" $config -SkipCheck:$SkipCheck }
finally { Unlock-Game $lock }
