# 内容百科：先部署当前 content（为此要游戏没开着）再生成网页到临时目录并在浏览器打开。部署是为了让你对 content 的改动能被审计指纹察觉。
# 配方与可获得物品要在游戏里推算，结果存在 local/ContentWiki/recipes.json：没有或与当前部署不符时询问是否跑一次游戏内审计（约一分钟）；-Recipes 直接跑，-NoOpen 只生成不打开。
# 用法：powershell -File tools/wiki.ps1 [-Recipes] [-NoOpen]
param([switch]$Recipes, [switch]$NoOpen)
. (Join-Path $PSScriptRoot "common.ps1")
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
$proj = Join-Path $Repo "tools\ContentWiki\ContentWiki.csproj"
$out = Join-Path $env:TEMP "rwterraria-wiki"
$audit = Join-Path $Repo "local\ContentWiki\recipes.json"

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

# 先部署，让已部署成 content 跟仓库一致；否则改了 content 也察觉不到（指纹比的是已部署的 mod）。-Recipes 走的审计自带部署，不重复。
if ($Recipes) { Invoke-Audit }
else { $lock = Lock-Game; try { Build-Mod } finally { Unlock-Game $lock } }
$code = Invoke-Wiki
if ($code -eq 3 -and -not $Recipes) {
    $c = "$(Read-Host "配方与可获得物品还没有与当前部署对应的游戏内审计结果，现在启动游戏更新？（约一分钟）[y/N]")".Trim()
    if ($c -match '^[yY]') { Invoke-Audit; $code = Invoke-Wiki }
}
if ($code -eq 3) { Write-Warning "配方沿用原版全量数据（未按本作删减）" }
elseif ($code -ne 0) { throw "wiki generation failed" }
if (-not $NoOpen) { Start-Process (Join-Path $out "index.html") }
