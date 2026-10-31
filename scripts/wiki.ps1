# 内容百科：按当前 content 生成网页到临时目录并在浏览器打开（不需要游戏）。
# 配方与可获得物品要在游戏里推算，结果存在 local/recipes.json：没有或与当前部署不符时询问是否跑一次游戏内审计（约一分钟）；-Recipes 直接跑，-NoOpen 只生成不打开。
# 用法：powershell -File scripts/wiki.ps1 [-Recipes] [-NoOpen]
param([switch]$Recipes, [switch]$NoOpen)
. (Join-Path $PSScriptRoot "common.ps1")
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
$proj = Join-Path $Repo "tools\ContentWiki\ContentWiki.csproj"
$out = Join-Path $env:TEMP "rwterraria-wiki"
$audit = Join-Path $Repo "local\recipes.json"

function Invoke-Audit {
    $scenario = Join-Path $env:TEMP "rwterraria-recipe-audit.json"
    New-Item -ItemType Directory -Force (Split-Path $audit) | Out-Null
    $cfg = [ordered]@{ name = "recipe_audit"; room = "SU_A22"; spawn = @(25, 12); steps = @(@{ type = "wait"; ticks = 20 }, @{ type = "recipeAudit"; out = $audit }) }
    [IO.File]::WriteAllText($scenario, ($cfg | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "run-autotest.ps1") $scenario
    Remove-Item $scenario -ErrorAction SilentlyContinue
    if ($LASTEXITCODE -ne 0) { throw "配方审计失败" }
}

# 退出码 3：网页已写出，但配方没有与当前部署对应的审计
function Invoke-Wiki {
    Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
    dotnet run --project $proj -c Release -v q -- $Repo --rw $GameDir --out $out | Out-Host
    return $LASTEXITCODE
}

if ($Recipes) { Invoke-Audit }
$code = Invoke-Wiki
if ($code -eq 3 -and -not $Recipes) {
    $c = "$(Read-Host "配方与可获得物品还没有与当前部署对应的游戏内审计结果，现在启动游戏更新？（约一分钟）[y/N]")".Trim()
    if ($c -match '^[yY]') { Invoke-Audit; $code = Invoke-Wiki }
}
if ($code -eq 3) { Write-Warning "配方沿用原版全量数据（未按本作删减）" }
elseif ($code -ne 0) { throw "wiki generation failed" }
if (-not $NoOpen) { Start-Process (Join-Path $out "index.html") }
