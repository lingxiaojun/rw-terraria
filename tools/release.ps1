# 发布一个版本：定版本号与迁移段、检查内容、打包、提交并打 tag。
# 用法：powershell -File tools/release.ps1 0.1.0
# 任一步失败都撤回本次改动。不推送：结束时打印推送与上传 Release 的命令。
param([Parameter(Mandatory = $true, Position = 0)][string]$Version)
. (Join-Path $PSScriptRoot "common.ps1")
$modinfo = Join-Path $Repo "mod\modinfo.json"
$migrations = Join-Path $Repo "content\migrations.json"
$tmlBuild = Join-Path $Repo "tml\RwTerraria\build.txt"
$stage = Join-Path $env:TEMP "rwterraria-release"
$zip = Join-Path $Repo "local\release\rwterraria-$Version.zip"
$utf8 = New-Object Text.UTF8Encoding $false

function Read-Text([string]$p) { [IO.File]::ReadAllText($p, $utf8) }
function Write-Text([string]$p, [string]$s) { [IO.File]::WriteAllText($p, $s, $utf8) }
function Invoke-Git { git -C $Repo @args; if ($LASTEXITCODE -ne 0) { throw "git $args failed" } }

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "version must look like 1.2.3" }
if (git -C $Repo status --porcelain) { throw "working tree not clean: commit or stash first" }
if (git -C $Repo tag -l "v$Version") { throw "tag v$Version already exists" }
$old = (Read-Text $modinfo | ConvertFrom-Json).version
if ([version]$Version -lt [version]$old) { throw "version $Version is older than $old" }
if (-not (Select-String -Path (Join-Path $Repo "CHANGELOG.md") -Pattern "^## $([regex]::Escape($Version))\b" -Quiet)) { throw "CHANGELOG.md has no '## $Version' section" }
$oldest = [regex]::Match((Read-Text (Join-Path $Repo "src\RwTerraria\Saves\SaveVersion.cs")), 'Oldest = "([^"]+)"').Groups[1].Value
if ([version]$oldest -gt [version]$Version) { throw "SaveVersion.Oldest $oldest is newer than ${Version}: every save would be refused" }
dotnet run --project (Join-Path $Repo "tools\ContentCheck") -- $Repo
if ($LASTEXITCODE -ne 0) { throw "content check failed" }


$committed = $false
try {
    Write-Text $modinfo ((Read-Text $modinfo) -replace '"version":\s*"[^"]*"', "`"version`": `"$Version`"")
    $m = Read-Text $migrations
    if ($m -notmatch '"next"\s*:') { throw "migrations.json has no next section" }
    Write-Text $migrations (($m -replace '"next"\s*:', "`"$Version`":") -replace '\s*\}\s*$', ",`n  `"next`": []`n}`n")

    # 只打包 mod 本体，含随它发布的 tml 模组（部署目标改到暂存目录，用后即删）
    & (Join-Path $PSScriptRoot "tml.ps1")
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    Remove-Item $zip -ErrorAction SilentlyContinue
    Build-Mod $stage -SkipCheck
    # 部族所在区域要有导航图包，且是按这次构建的导航键建的，否则玩家那边全部现场建图
    $region = (Read-Text (Join-Path $Repo "content\game.json") | ConvertFrom-Json).clans.region
    $navkey = Join-Path $Repo "mod\navcache\navkey"
    $built = (Get-Content (Join-Path $stage "plugins\RwTerraria.navkey") -TotalCount 1).Trim()
    if (-not (Test-Path (Join-Path $stage "navcache\$region.navpack"))) { throw "no nav pack for clan region ${region}: run tools/Clan/nav.sh build $region" }
    if (-not (Test-Path $navkey) -or (Get-Content $navkey -TotalCount 1).Trim() -ne $built) { throw "nav packs are not built for nav key ${built}: run tools/Clan/nav.sh build $region" }
    # 条目路径用 /，非 Windows 的解压工具才认得目录
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
    $z = [IO.Compression.ZipFile]::Open($zip, "Create")
    try {
        foreach ($f in Get-ChildItem $stage -Recurse -File) {
            $entry = "rwterraria/" + $f.FullName.Substring($stage.Length + 1).Replace("\", "/")
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $f.FullName, $entry, "Optimal")
        }
    }
    finally { $z.Dispose() }

    Invoke-Git add -- $modinfo $migrations $tmlBuild
    Invoke-Git commit -q -m "release $Version"
    $committed = $true
    Invoke-Git tag "v$Version"
}
catch {
    Write-Host "release aborted: $_" -ForegroundColor Red
    if ($committed) { git -C $Repo reset -q --mixed HEAD~1 }
    git -C $Repo checkout -- $modinfo $migrations $tmlBuild
    exit 1
}

if (-not (Test-Path (Join-Path $stage "thumbnail.png"))) { Write-Warning "no mod/thumbnail.png: Steam Workshop upload needs one" }
Remove-Item $stage -Recurse -Force
Write-Host "released $Version -> $zip" -ForegroundColor Green
Write-Host "publish: git push --follow-tags; gh release create v$Version `"$zip`""
