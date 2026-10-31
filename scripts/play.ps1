# 开发工具入口（dev.bat 调用）：启动游戏，或生成内容百科。游戏统一经 Steam 启动，使用正常菜单与正式存档。
param()
. (Join-Path $PSScriptRoot "common.ps1")
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8; $OutputEncoding = [Text.Encoding]::UTF8 } catch {}

Write-Host ""
Write-Host "==== 雨世界泰拉 ====" -ForegroundColor Cyan
Write-Host "  1  启动游戏"
Write-Host "  2  内容百科"
$choice = (Read-Host "选择编号（直接回车 = 1）").Trim()
switch ($choice) {
    "2" { & (Join-Path $PSScriptRoot "wiki.ps1"); exit $LASTEXITCODE }
    "" { }
    "1" { }
    default { throw "编号应为 1-2" }
}

$lock = Lock-Game
try {
    Write-Host "构建并部署…"
    Build-Mod
    Write-Host "启动游戏…"
    Start-Process "steam://rungameid/312520"
}
finally { Unlock-Game $lock }
