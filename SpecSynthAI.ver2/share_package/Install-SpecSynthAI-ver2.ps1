# Installs the prebuilt "SpecSynth AI.ver2" add-in into Revit 2027 for the current Windows user.
# No Visual Studio / .NET SDK needed. Run with Revit CLOSED.
#
#   Double-click Install.cmd           (or)
#   powershell -ExecutionPolicy Bypass -File .\Install-SpecSynthAI-ver2.ps1
#   powershell -ExecutionPolicy Bypass -File .\Install-SpecSynthAI-ver2.ps1 -Uninstall
#   powershell -ExecutionPolicy Bypass -File .\Install-SpecSynthAI-ver2.ps1 -Python "C:\path\to\python.exe"
#   powershell -ExecutionPolicy Bypass -File .\Install-SpecSynthAI-ver2.ps1 -SetupAI    (or double-click Setup-AI-Assistant.cmd)
#
# -SetupAI (optional, once, after installing): downloads the Python packages for the AI Spec Assistant and the
# Companion website (about 2-4 GB, 10-20 minutes, needs internet). Everything else works without it.

param(
    [switch]$Uninstall,
    [string]$Python = '',
    [switch]$SetupAI,
    [string]$AddinsDir = ''      # for testing only; default is the Revit 2027 add-ins folder
)

$ErrorActionPreference = 'Stop'

$revitYear  = '2027'
$addinsDir  = if ($AddinsDir) { $AddinsDir } else { Join-Path $env:APPDATA "Autodesk\Revit\Addins\$revitYear" }
$installDir = Join-Path $addinsDir 'SpecSynthAI_ver2'
$manifest   = Join-Path $addinsDir 'SpecSynthAI_ver2.addin'
$addinId    = '4DEAC032-50DF-442E-AD96-0ADFBFBCE23A'   # same ID for the whole team

function Stop-IfRevitRunning {
    if ($AddinsDir) { return }   # test install into another folder: Revit does not use it
    if (Get-Process Revit -ErrorAction SilentlyContinue) {
        Write-Host ''
        Write-Host 'Revit is open. Please save your work, close Revit, and run this again.' -ForegroundColor Yellow
        exit 1
    }
}

# ------------------------------------------------------------------ uninstall
if ($Uninstall) {
    Stop-IfRevitRunning
    if (Test-Path $manifest)   { Remove-Item $manifest -Force }
    if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
    Write-Host 'SpecSynth AI.ver2 removed.' -ForegroundColor Green
    exit 0
}

# ------------------------------------------------------------------ AI Assistant + Companion (optional)
if ($SetupAI) {
    $backend = Join-Path $installDir 'SpecSynthAI_Backend'
    if (-not (Test-Path (Join-Path $backend 'api.py'))) {
        Write-Error "Install SpecSynth AI.ver2 first (Install.cmd), then run this again."
    }
    $venv  = Join-Path $backend '.venv'
    $venvPy = Join-Path $venv 'Scripts\python.exe'
    $req   = Join-Path $backend 'requirements.txt'
    Write-Host 'Setting up the AI Spec Assistant and Companion (Python 3.12). This downloads 2-4 GB and can take 10-20 minutes...'
    $uv = Get-Command uv -ErrorAction SilentlyContinue
    if ($uv) {
        # uv also downloads Python 3.12 by itself if it is missing
        if (-not (Test-Path $venvPy)) { & $uv.Source venv --python 3.12 $venv; if ($LASTEXITCODE) { Write-Error 'Creating the Python 3.12 environment failed.' } }
        & $uv.Source pip install --python $venvPy -r $req
    } else {
        $base = ''
        foreach ($v in '3.12', '3.11') {
            if (Get-Command py -ErrorAction SilentlyContinue) {
                try { $exe = & py "-$v" -c "import sys; print(sys.executable)" 2>$null; if ($LASTEXITCODE -eq 0 -and $exe) { $base = $exe; break } } catch { }
            }
        }
        if (-not $base) {
            Write-Host ''
            Write-Host 'Python 3.12 was not found. Install Python 3.12 from python.org (tick "Add python.exe to PATH"),' -ForegroundColor Yellow
            Write-Host 'then run Setup-AI-Assistant.cmd again. (Newer Pythons such as 3.14 are not supported by all AI packages yet.)' -ForegroundColor Yellow
            exit 1
        }
        if (-not (Test-Path $venvPy)) { & $base -m venv $venv; if ($LASTEXITCODE) { Write-Error 'Creating the Python environment failed.' } }
        & $venvPy -m pip install --upgrade pip
        & $venvPy -m pip install -r $req
    }
    if ($LASTEXITCODE) { Write-Error 'Installing the AI packages failed. See the messages above, then run this again.' }
    Write-Host ''
    Write-Host 'AI Spec Assistant and Companion are ready.' -ForegroundColor Green
    Write-Host "In Revit: AI Spec Assistant -> 'Start AI Backend' (the first start builds the search index, about a minute)."
    Write-Host 'Companion: ribbon AI -> Companion opens it in your browser.'
    exit 0
}

# ------------------------------------------------------------------ install
Stop-IfRevitRunning

$src = $PSScriptRoot
if (-not (Test-Path (Join-Path $src 'addin\SpecSynthAI.ver2.dll'))) {
    Write-Error "addin\SpecSynthAI.ver2.dll not found next to this script. Unzip the whole package first (do not run it from inside the zip)."
}

# Files from a downloaded zip carry a 'blocked' mark; Revit refuses to load blocked DLLs.
Get-ChildItem $src -Recurse -File | Unblock-File

New-Item -ItemType Directory -Force -Path $installDir | Out-Null

# Keep any run history from an earlier install of the optimisation engine.
Write-Host 'Copying add-in files...'
# Since 2026-12-03 the engine DLLs are named ThermalEngine.ver2.dll / ThermalEngine.UI.ver2.dll (the team add-in
# ships ThermalEngine.dll and Revit loads only the first file of a name). Remove old-named copies from older installs.
foreach ($old in 'ThermalEngine.dll', 'ThermalEngine.pdb', 'ThermalEngine.deps.json', 'ThermalEngine.UI.dll', 'ThermalEngine.UI.pdb',
                 'ThermalEngine.UI.exe', 'ThermalEngine.UI.deps.json', 'ThermalEngine.UI.runtimeconfig.json') {
    $f = Join-Path $installDir $old
    if (Test-Path $f) { Remove-Item $f -Force -ErrorAction SilentlyContinue }
}
Copy-Item (Join-Path $src 'addin\*') $installDir -Recurse -Force
Copy-Item (Join-Path $src 'Optimisation') $installDir -Recurse -Force

# AI Spec Assistant backend + Companion website (team code). Its search index, staged PDF extractions and
# Python environment are made on this computer and are never overwritten by an update.
$aiSrc = Join-Path $src 'AI_Backend'
if (Test-Path (Join-Path $aiSrc 'api.py')) {
    $aiDst = Join-Path $installDir 'SpecSynthAI_Backend'
    New-Item -ItemType Directory -Force -Path $aiDst | Out-Null
    robocopy $aiSrc $aiDst /E /NFL /NDL /NJH /NJS /NP /XD .venv chroma_db chroma_db_v3 chroma_db_staging /XF staging_extractions.db specsynth.db | Out-Null
    if ($LASTEXITCODE -ge 8) { Write-Error "Copying the AI backend failed (robocopy code $LASTEXITCODE)." }
    $global:LASTEXITCODE = 0
}

# Spanish building code (CTE DB-HE) tables for "Requirements from: Building code".
$cteSrc = Join-Path $src 'data\CTE_Dataset\data'
$cteDst = Join-Path $installDir 'data\CTE_Dataset\data'
if (Test-Path $cteSrc) {
    New-Item -ItemType Directory -Force -Path $cteDst | Out-Null
    Copy-Item (Join-Path $cteSrc '*') $cteDst -Force
}

# ---- find Python 3.8+ (the optimisation engine uses only the standard library)
function Test-Python([string]$exe) {
    if (-not $exe -or -not (Test-Path $exe)) { return $false }
    if ($exe -like '*\WindowsApps\*') { return $false }        # Microsoft Store stub, not a real Python
    try {
        $ok = & $exe -c "import sys; print(sys.version_info >= (3, 8))" 2>$null
        return ($ok -eq 'True')
    } catch { return $false }
}

$pythonExe = ''
if ($Python) {
    if (Test-Python $Python) { $pythonExe = (Resolve-Path $Python).Path }
    else { Write-Warning "The Python you gave ($Python) does not work or is older than 3.8; searching for another one." }
}
if (-not $pythonExe -and (Get-Command py -ErrorAction SilentlyContinue)) {
    try {
        $found = & py -3 -c "import sys; print(sys.executable)" 2>$null
        if (Test-Python $found) { $pythonExe = $found }
    } catch { }
}
if (-not $pythonExe) {
    foreach ($cmd in Get-Command python, python3 -All -ErrorAction SilentlyContinue) {
        if (Test-Python $cmd.Source) { $pythonExe = $cmd.Source; break }
    }
}
if (-not $pythonExe) {
    $candidates = @(
        "$env:LOCALAPPDATA\Python\bin\python.exe",
        "$env:USERPROFILE\anaconda3\python.exe",
        "$env:USERPROFILE\miniconda3\python.exe"
    ) + (Get-ChildItem "$env:LOCALAPPDATA\Programs\Python\Python3*\python.exe" -ErrorAction SilentlyContinue | ForEach-Object FullName)
    foreach ($c in $candidates) { if (Test-Python $c) { $pythonExe = $c; break } }
}

# ---- settings file with paths for THIS computer
$settings = [ordered]@{
    ResearchProjectRoot = (Join-Path $installDir 'Optimisation')
    PythonExecutable    = $pythonExe
    ProductDatasetPath  = ''     # empty = use the bundled master-1.0 catalogue
    CteDatasetPath      = $(if (Test-Path $cteDst) { $cteDst } else { '' })
}
$settings | ConvertTo-Json | Set-Content -Path (Join-Path $installDir 'specsynth_settings.json') -Encoding utf8

# ---- Revit manifest
@"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>SpecSynth AI.ver2</Name>
    <Assembly>SpecSynthAI_ver2\SpecSynthAI.ver2.dll</Assembly>
    <AddInId>$addinId</AddInId>
    <FullClassName>SpecSynthAI.App</FullClassName>
    <VendorId>IAAC9</VendorId>
    <VendorDescription>IAAC Research Studio Team 9</VendorDescription>
  </AddIn>
</RevitAddIns>
"@ | Set-Content -Path $manifest -Encoding utf8

Write-Host ''
Write-Host "Installed to $installDir" -ForegroundColor Green
if ($pythonExe) {
    Write-Host "Python for optimisation: $pythonExe"
} else {
    Write-Host 'No Python 3.8+ found: everything works except Optimisation.' -ForegroundColor Yellow
    Write-Host 'Install Python from python.org, then run this installer again (or pass -Python "C:\path\to\python.exe").'
}
Write-Host ''
if (-not (Test-Path (Join-Path $installDir 'SpecSynthAI_Backend\.venv\Scripts\python.exe'))) {
    Write-Host 'AI Spec Assistant + Companion: run Setup-AI-Assistant.cmd once (downloads the AI packages).' -ForegroundColor Yellow
}
Write-Host "Start Revit $revitYear and open the 'SpecSynth AI.ver2' tab."
Write-Host "If Revit asks about loading an unsigned add-in, choose 'Always Load'."
