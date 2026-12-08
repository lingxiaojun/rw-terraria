# 发布一个版本：定版本号与迁移段、检查内容、构建到游戏的模组文件夹并从中打包、提交并打 tag。
# 用法：powershell -File tools/release.ps1 0.1.0
# 任一步失败都撤回本次改动。不推送：结束时打印推送、上传 Release 与创意工坊的步骤。
param([Parameter(Mandatory = $true, Position = 0)][string]$Version)
. (Join-Path $PSScriptRoot "common.ps1")
$modinfo = Join-Path $Repo "mod\modinfo.json"
$migrations = Join-Path $Repo "content\migrations.json"
$tmlBuild = Join-Path $Repo "tml\RwTerraria\build.txt"
$thumb = Join-Path $Repo "mod\thumbnail.png"
$modDir = Join-Path $GameDir "RainWorld_Data\StreamingAssets\mods\rwterraria"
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
# 游戏的创意工坊上传器要求封面小于 1 MB、16:9
if (-not (Test-Path $thumb)) { throw "no mod/thumbnail.png: Steam Workshop upload needs one" }
if ((Get-Item $thumb).Length -ge 1MB) { throw "mod/thumbnail.png must be under 1 MB" }
Add-Type -AssemblyName System.Drawing
$img = [Drawing.Image]::FromFile($thumb); $ratio = $img.Height / $img.Width; $img.Dispose()
if ($ratio -lt 0.5616 -or $ratio -gt 0.5634) { throw "mod/thumbnail.png must be 16:9" }
dotnet run --project (Join-Path $Repo "tools\ContentCheck") -- $Repo
if ($LASTEXITCODE -ne 0) { throw "content check failed" }

$lock = Lock-Game
$committed = $false
try {
    Write-Text $modinfo ((Read-Text $modinfo) -replace '"version":\s*"[^"]*"', "`"version`": `"$Version`"")
    $m = Read-Text $migrations
    if ($m -notmatch '"next"\s*:') { throw "migrations.json has no next section" }
    Write-Text $migrations (($m -replace '"next"\s*:', "`"$Version`":") -replace '\s*\}\s*$', ",`n  `"next`": []`n}`n")

    # 构建 tml 模组随本模组发布；部署会先清空游戏的模组文件夹，所以打出的包与之后上传创意工坊的内容一致
    & (Join-Path $PSScriptRoot "tml.ps1")
    Remove-Item $zip -ErrorAction SilentlyContinue
    Build-Mod -SkipCheck
    # 条目路径用 /，非 Windows 的解压工具才认得目录
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
    $z = [IO.Compression.ZipFile]::Open($zip, "Create")
    try {
        foreach ($f in Get-ChildItem $modDir -Recurse -File) {
            $entry = "rwterraria/" + $f.FullName.Substring($modDir.Length + 1).Replace("\", "/")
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
    Unlock-Game $lock
    exit 1
}
Unlock-Game $lock

$repoUrl = (git -C $Repo remote get-url origin) -replace '\.git$', ''
Write-Host "released $Version -> $zip" -ForegroundColor Green
Write-Host "next:"
Write-Host "  1. git push --follow-tags"
Write-Host "  2. $repoUrl/releases/new?tag=v$Version  (upload the zip, paste the CHANGELOG section)"
Write-Host "  3. start Rain World, Remix > select the mod > Upload. Do not deploy again before uploading: the game's mod folder is this release now."
