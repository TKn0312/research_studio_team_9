# Builds the teammate package share\SpecSynthAI_ver2_<date>.zip from this folder (no .NET SDK needed by teammates).
#   powershell -ExecutionPolicy Bypass -File .\make_share_package.ps1
# Contents: addin\ (built add-in, no *.pdb), Optimisation\, AI_Backend\ (team backend from SpecSynthAI.ver1 + ver2 api layer,
# incl. the team's companion app), data\CTE_Dataset\data\ (the 3 CSVs the add-in reads), installer scripts + README.

$ErrorActionPreference = 'Stop'
$root    = $PSScriptRoot
$studio  = Split-Path $root -Parent
$date    = Get-Date -Format 'yyyy-MM-dd'
$stage   = Join-Path $env:TEMP "SpecSynthAI_ver2_package_$date"
$pkg     = Join-Path $stage 'SpecSynthAI_ver2'
$zip     = Join-Path $studio "share\SpecSynthAI_ver2_$date.zip"

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $pkg | Out-Null

Write-Host 'Building the add-in...'
dotnet build (Join-Path $root 'SpecSynthAI\SpecSynthAI.csproj') -c Release -o (Join-Path $pkg 'addin') | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Error 'Build failed (run dotnet build to see why).' }
Get-ChildItem (Join-Path $pkg 'addin') -Recurse -Include *.pdb | Remove-Item -Force

Write-Host 'Copying optimisation engine, AI backend and CTE data...'
robocopy (Join-Path $root 'Optimisation') (Join-Path $pkg 'Optimisation') /E /NFL /NDL /NJH /NJS /NP /XD __pycache__ | Out-Null
$teamBackend = Join-Path $studio 'SpecSynthAI.ver1\SpecSynthAI_Backend'
if (-not (Test-Path (Join-Path $teamBackend 'api.py'))) { $teamBackend = Join-Path $studio 'SpecSynthAI_Backend' }   # inside the team repo
$ai = Join-Path $pkg 'AI_Backend'
robocopy $teamBackend $ai /E /NFL /NDL /NJH /NJS /NP /XD __pycache__ .venv chroma_db chroma_db_v3 chroma_db_staging extracted_swatches /XF staging_extractions.db specsynth.db *.pyc | Out-Null
Copy-Item (Join-Path $teamBackend 'api.py') (Join-Path $ai 'team_api.py') -Force      # same layering as install.ps1
Copy-Item (Join-Path $root 'AiBackend_ver2\api.py') (Join-Path $ai 'api.py') -Force
# 2026-12-05 additions (same as install.ps1): catalogue v3.1 when the dataset package is on this machine,
# the two-track clustering results (/api/cluster-map-v31) and the Yoshino detail drawings (next to the DLL).
$catalogueV31 = Join-Path $studio '..\dataset\SpecSynth_Production_Catalogue_v3.0\01_Master_Database\SpecSynth_Production_Catalogue_v3.0.sqlite'
if (Test-Path $catalogueV31) { Copy-Item $catalogueV31 (Join-Path $ai 'SpecSynth_Production_Catalogue_v3.0.sqlite') -Force }
$clu = Join-Path $root 'AiBackend_ver2\clustering_v3_1'
if (Test-Path (Join-Path $clu 'two_tracks_v3_1.sqlite')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $ai 'clustering_v3_1') | Out-Null
    foreach ($f in 'two_tracks_v3_1.sqlite', 'assembly_clusters_v3_1.sqlite') { Copy-Item (Join-Path $clu $f) (Join-Path $ai 'clustering_v3_1') -Force }
}
$drawings = Join-Path $studio 'data\Yoshino\section_drawings'
if (Test-Path (Join-Path $drawings 'index.json')) {
    $drawDst = Join-Path $pkg 'addin\YoshinoDrawings'
    New-Item -ItemType Directory -Force -Path $drawDst | Out-Null
    Copy-Item (Join-Path $drawings 'index.json') $drawDst -Force
    Copy-Item (Join-Path $drawings '*.png') $drawDst -Force
}
$cte = Join-Path $pkg 'data\CTE_Dataset\data'
New-Item -ItemType Directory -Force -Path $cte | Out-Null
foreach ($f in 'parameters.csv', 'climate_zones.csv', 'documents.csv') { Copy-Item (Join-Path $studio "data\CTE_Dataset\data\$f") $cte }
Copy-Item (Join-Path $studio 'data\CTE_Dataset\README.md') (Join-Path $pkg 'data\CTE_Dataset\README.md')
$global:LASTEXITCODE = 0

Copy-Item (Join-Path $root 'share_package\*') $pkg -Force

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $pkg -DestinationPath $zip
Remove-Item $stage -Recurse -Force
Write-Host "Package: $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)"
