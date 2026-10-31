# 发布一个版本：定版本号与迁移段、检查内容、打包、提交并打 tag。
# 用法：powershell -File scripts/release.ps1 0.1.0
# 任一步失败都撤回本次改动。不推送：结束时打印推送与上传 Release 的命令。
param([Parameter(Mandatory = $true, Position = 0)][string]$Version)
. (Join-Path $PSScriptRoot "common.ps1")
$modinfo = Join-Path $Repo "src\RwTerraria\modinfo.json"
$migrations = Join-Path $Repo "content\base\migrations.json"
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
if ([version]$Version -le [version]$old) { throw "version $Version is not newer than $old" }
dotnet run --project (Join-Path $Repo "tools\ContentCheck") -- $Repo
if ($LASTEXITCODE -ne 0) { throw "content check failed" }


$committed = $false
try {
    # 版本号与迁移段：next 定名为本版本，再开一个空的 next
    Write-Text $modinfo ((Read-Text $modinfo) -replace '"version":\s*"[^"]*"', "`"version`": `"$Version`"")
    $m = Read-Text $migrations
    if ($m -notmatch '"next"\s*:') { throw "migrations.json has no next section" }
    Write-Text $migrations (($m -replace '"next"\s*:', "`"$Version`":") -replace '\s*\}\s*$', ",`n  `"next`": []`n}`n")

    # 只打包 mod 本体（部署目标改到暂存目录，用后即删）
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    Remove-Item $zip -ErrorAction SilentlyContinue
    Build-Mod $stage "Release" -SkipCheck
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

    Invoke-Git add -- $modinfo $migrations
    Invoke-Git commit -q -m "release $Version"
    $committed = $true
    Invoke-Git tag "v$Version"
}
catch {
    Write-Host "release aborted: $_" -ForegroundColor Red
    if ($committed) { git -C $Repo reset -q --mixed HEAD~1 }
    git -C $Repo checkout -- $modinfo $migrations
    exit 1
}

if (-not (Test-Path (Join-Path $stage "thumbnail.png"))) { Write-Warning "no src/RwTerraria/thumbnail.png: Steam Workshop upload needs one" }
Remove-Item $stage -Recurse -Force
Write-Host "released $Version -> $zip" -ForegroundColor Green
Write-Host "publish: git push --follow-tags; gh release create v$Version `"$zip`""
