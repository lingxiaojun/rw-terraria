# 构建 tModLoader 模组 tml/RwTerraria：先把版本号与雨世界模组对齐、共用 content 的物品与回响数值、贴图、翻译（含按键名）、配方、宝藏袋掉落复制进去、列出代码用到的雨世界素材，再编译打包到 tModLoader 的 Mods 目录（不需要开游戏），并复制到 mod/tml 随雨世界模组发布。
# 用法：powershell -File tools/tml.ps1 [-Mod 模组目录（默认 tml/RwTerraria，并行开发时用各自的副本）] [-CompileOnly（只编译不打包，tModLoader 开着时也能用）] [-NoLock（调用方已持有锁）]
# 打包时持全局锁，避免多个同时打包、或与手动开着的 tModLoader 冲突。
param([string]$Mod, [switch]$CompileOnly, [switch]$NoLock)
$ErrorActionPreference = "Stop"
$Repo = Split-Path $PSScriptRoot -Parent
$mod = if ($Mod) { (Resolve-Path $Mod).Path } else { Join-Path $Repo "tml\RwTerraria" }
if (-not $NoLock -and -not $CompileOnly) {
    $lock = New-Object Threading.Mutex($false, "Global\RwTerrariaTml")
    try { [void]$lock.WaitOne() } catch [Threading.AbandonedMutexException] { }
}
$utf8 = New-Object Text.UTF8Encoding $false

function Fresh($name) {
    $dir = Join-Path $mod $name
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force $dir | Out-Null
    return $dir
}

$build = Join-Path $mod "build.txt"
$version = ([IO.File]::ReadAllText((Join-Path $Repo "mod\modinfo.json")) | ConvertFrom-Json).version
[IO.File]::WriteAllText($build, ([IO.File]::ReadAllText($build) -replace '(?m)^version = .*$', "version = $version"), $utf8)

$assets = Fresh "Assets"
Copy-Item (Join-Path $Repo "content\items\sprites\*.png") $assets
Copy-Item (Join-Path $Repo "content\sounds") (Join-Path $assets "Sounds") -Recurse

# 翻译没变就不重写，免得开着的 tModLoader 热重载刷屏
$loc = Join-Path $mod "Localization"
New-Item -ItemType Directory -Force $loc | Out-Null
$written = @()
function WriteLoc($name, $text) {
    $path = Join-Path $loc $name
    if (-not (Test-Path $path) -or [IO.File]::ReadAllText($path) -ne $text) { [IO.File]::WriteAllText($path, $text, $utf8) }
    $script:written += $name
}
foreach ($l in @(@("English", "en-US"), @("Chinese", "zh-Hans"))) {
    foreach ($f in @(@("item", ""), @("ui", ".ui"))) {
        WriteLoc "$($l[1])_Mods.RwTerraria$($f[1]).hjson" ([IO.File]::ReadAllText((Join-Path $Repo "content\lang\$($l[0])\$($f[0]).json")))
    }
    $menu = [IO.File]::ReadAllText((Join-Path $Repo "content\lang\$($l[0])\menu.json")) | ConvertFrom-Json
    $keys = [ordered]@{}
    foreach ($k in "EchoStance", "EchoBlink", "EchoStill") { $keys["$k.DisplayName"] = $menu."menu.action.$($k.Substring(0, 1).ToLower() + $k.Substring(1))" }
    WriteLoc "$($l[1])_Mods.RwTerraria.Keybinds.hjson" ($keys | ConvertTo-Json)
}
Get-ChildItem $loc | Where-Object { $written -notcontains $_.Name } | Remove-Item

$data = Fresh "Data"
Copy-Item (Join-Path $Repo "content\items\recipes.json") $data
Copy-Item (Join-Path $Repo "content\items\items.json") $data
Copy-Item (Join-Path $Repo "content\game.json") $data
$bags = [ordered]@{}
foreach ($m in Get-ChildItem (Join-Path $Repo "content\monsters") -Directory) {
    $file = Join-Path $m.FullName "monster.json"
    if (-not (Test-Path $file)) { continue }
    $drops = ([IO.File]::ReadAllText($file) | ConvertFrom-Json).drops
    if ($drops.bag) { $bags[$drops.bag] = $drops.items }
}
[IO.File]::WriteAllText((Join-Path $data "bags.json"), ($bags | ConvertTo-Json -Depth 6), $utf8)

# 雨世界素材清单：代码里 RwSound.Play/Loop("名") 的音效条目；RwSim.Elements 的图集元素，调 RwMesh.Sprite 的行里的字符串，及任何 "名@N"（缩到 N 像素的版本，连同原尺寸一起导出）。元素名要整个写出来，不拼接。
# 素材本身不随模组发布，由雨世界模组照清单从本机雨世界导出。
$code = Get-ChildItem $mod -Recurse -Filter *.cs | Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' }
function Names($pattern, $line = '.') { $code | Select-String -Pattern $line | ForEach-Object { [regex]::Matches($_.Line, $pattern) } | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique }
$manifest = @(Names 'RwSound\.(?:Play|Loop)\("(\w+)"' | ForEach-Object { "Sounds/$_" }) +
    @(@(Names '\["(\w+)"\] = new\(\d') + @(Names '"(\w+)"' 'RwMesh\.Sprite\(') + @(Names '"(?:RwTerraria/RwSprites/)?([\w-]+@\d+)"') + @(Names '"(?:RwTerraria/RwSprites/)?([\w-]+)@\d+"') | Sort-Object -Unique | ForEach-Object { "RwSprites/$_" })
$dist = Join-Path $Repo "mod\tml"
New-Item -ItemType Directory -Force $dist | Out-Null
[IO.File]::WriteAllLines((Join-Path $dist "assets.txt"), $manifest, $utf8)

# tModLoader 游戏内“开发模组”菜单只认 ModSources 下的目录，链接过去以便在游戏里重新构建
$sources = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "My Games\Terraria\tModLoader\ModSources"
New-Item -ItemType Directory -Force $sources | Out-Null
if (-not $Mod -and -not (Test-Path (Join-Path $sources "RwTerraria"))) { New-Item -ItemType Junction -Path (Join-Path $sources "RwTerraria") -Target $mod | Out-Null }

dotnet build $mod -c Release -v q -nologo $(if ($CompileOnly) { "-p:BuildMod=false" })
if ($LASTEXITCODE -ne 0) { throw "tModLoader 模组构建失败" }
# 随雨世界模组发布：部署时 mod/tml 整个复制过去，玩家通关导出时装进 tML
if (-not $CompileOnly) { Copy-Item (Join-Path ([Environment]::GetFolderPath("MyDocuments")) "My Games\Terraria\tModLoader\Mods\RwTerraria.tmod") $dist }
