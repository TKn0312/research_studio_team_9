param(
    [string]$ProjectRoot = "D:\02_LEARNING\02_Masters_IAAC_AI_Architecture\10-Term_01\03-Research Studio\SpecSynth_AI",
    [string]$Python = "C:\Users\FawadSaleem\Anaconda3\envs\arch_ai\python.exe"
)
$ErrorActionPreference = "Stop"
$master = Join-Path $ProjectRoot "04_Product_Dataset\10_Master_Database\SpecSynth_Master_Database_v1.0\database\SpecSynth_Master_v1.0.sqlite"
$exporter = Join-Path $ProjectRoot "04_Product_Dataset\10_Master_Database\SpecSynth_Master_Database_v1.0\integration\python\export_master_to_revit_json.py"
$out = Join-Path $ProjectRoot "04_Product_Dataset\10_Master_Database\SpecSynth_Master_Database_v1.0\integration\exports\revit_json"
& $Python $exporter --db $master --out $out
if ($LASTEXITCODE -ne 0) { throw "Dataset export failed with exit code $LASTEXITCODE" }
Write-Host "Export complete: $out"
