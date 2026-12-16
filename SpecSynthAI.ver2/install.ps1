# Builds "SpecSynth.AI" and installs it into Revit 2027 for the current Windows user.
# It installs next to the original SpecSynth AI add-in (separate folder, tab and DLL name).
# Usage (best with Revit closed):   powershell -ExecutionPolicy Bypass -File .\install.ps1

$ErrorActionPreference = 'Stop'

$revitYear  = '2027'
$addinsDir  = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$revitYear"
$installDir = Join-Path $addinsDir 'SpecSynthAI_ver2'
$manifest   = Join-Path $addinsDir 'SpecSynthAI_ver2.addin'
$project    = Join-Path $PSScriptRoot 'SpecSynthAI\SpecSynthAI.csproj'

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Write-Warning 'Revit is running: changes take effect after you restart Revit (an update fails while ver2 is loaded).'
}

# Since 2026-12-03 ver2's engine is built as ThermalEngine.ver2.dll / ThermalEngine.UI.ver2.dll (the team add-in
# ships ThermalEngine.dll and Revit loads only the first file of a name). Remove the old-named copies.
foreach ($old in 'ThermalEngine.dll', 'ThermalEngine.pdb', 'ThermalEngine.UI.dll', 'ThermalEngine.UI.pdb',
                 'ThermalEngine.UI.exe', 'ThermalEngine.UI.deps.json', 'ThermalEngine.UI.runtimeconfig.json') {
    $f = Join-Path $installDir $old
    if (Test-Path $f) { Remove-Item $f -Force -ErrorAction SilentlyContinue }
}

Write-Host "Building SpecSynth AI..."
dotnet build $project -c Release -o $installDir
if ($LASTEXITCODE -ne 0) { Write-Error 'Build failed. See the messages above.' }

# ---- AI Spec Assistant backend (team feature from GitHub) ----
# The backend code + its v3.0 catalogue come from the read-only GitHub clone (SpecSynthAI.ver1), so there is
# one source copy. It is deployed next to the add-in (like the team add-in does), because the backend writes
# its search index and staged PDF extractions into its own folder. Those runtime files are never overwritten.
$teamBackend = Join-Path $PSScriptRoot '..\SpecSynthAI.ver1\SpecSynthAI_Backend'
# Inside the team repo (SpecSynthAI.ver2\ is a folder of the repo) the backend is the repo's own SpecSynthAI_Backend.
if (-not (Test-Path (Join-Path $teamBackend 'api.py'))) { $teamBackend = Join-Path $PSScriptRoot '..\SpecSynthAI_Backend' }
$backendDir  = Join-Path $installDir 'SpecSynthAI_Backend'
$teamVenv    = Join-Path $PSScriptRoot '..\Team9_AI_Backend\.venv'
if (Test-Path (Join-Path $teamBackend 'api.py')) {
    robocopy $teamBackend $backendDir /E /NFL /NDL /NJH /NJS /NP `
        /XD __pycache__ .venv chroma_db chroma_db_v3 chroma_db_staging extracted_swatches `
        /XF staging_extractions.db specsynth.db *.pyc | Out-Null
    if ($LASTEXITCODE -ge 8) { Write-Error "Copying the AI backend failed (robocopy code $LASTEXITCODE)." }
    $global:LASTEXITCODE = 0
    # Catalogue v3.1 (2026-12-05): the team copy above is the older v3.0 data. When the rebuilt catalogue from the
    # dataset package is on this machine, it replaces that copy in the INSTALL folder only (same file name and
    # schema, extra rows + additive tables). Without the package (e.g. a fresh repo copy) the team copy stays.
    $catalogueV31 = Join-Path $PSScriptRoot '..\..\dataset\SpecSynth_Production_Catalogue_v3.0\01_Master_Database\SpecSynth_Production_Catalogue_v3.0.sqlite'
    if (Test-Path $catalogueV31) {
        Copy-Item $catalogueV31 (Join-Path $backendDir 'SpecSynth_Production_Catalogue_v3.0.sqlite') -Force
        # The search index (chroma_db_v3) refreshes itself at backend start when the product / assembly ids change
        # (v3_engine.ensure_chroma_indexed), so it is kept here.
        Write-Host "Catalogue v3.1 installed from the dataset package."
    }
    # ver2 layer (AiBackend_ver2\api.py): the team api.py runs as team_api.py, and the ver2 api.py wraps it to
    # return the limits the query understood + U-value / fire-rating labels. Team files stay unchanged.
    $ver2Api = Join-Path $PSScriptRoot 'AiBackend_ver2\api.py'
    if (Test-Path $ver2Api) {
        Copy-Item (Join-Path $teamBackend 'api.py') (Join-Path $backendDir 'team_api.py') -Force
        Copy-Item $ver2Api (Join-Path $backendDir 'api.py') -Force
        # ver2 helper modules (2026-12-05): web product search, EPD carbon, climate, ver2 companion. New files only;
        # no team file has these names.
        Get-ChildItem (Join-Path $PSScriptRoot 'AiBackend_ver2') -Filter '*_ver2.py' | ForEach-Object {
            Copy-Item $_.FullName (Join-Path $backendDir $_.Name) -Force
        }
        # Companion (2026-12-05): the team companion_app.py runs unchanged as team_companion_app.py ("Team v3.0
        # companion" page); the ver2 companion_app.py adds the v3.1 page. Launchers still start companion_app.py.
        $ver2Comp = Join-Path $PSScriptRoot 'AiBackend_ver2\companion_app.py'
        if ((Test-Path $ver2Comp) -and (Test-Path (Join-Path $teamBackend 'companion_app.py'))) {
            Copy-Item (Join-Path $teamBackend 'companion_app.py') (Join-Path $backendDir 'team_companion_app.py') -Force
            Copy-Item $ver2Comp (Join-Path $backendDir 'companion_app.py') -Force
        }
        # Two-track clustering v3.1 results for /api/cluster-map-v31 (read-only; made by two_tracks_v3_1.py).
        $clu = Join-Path $PSScriptRoot 'AiBackend_ver2\clustering_v3_1'
        if (Test-Path (Join-Path $clu 'two_tracks_v3_1.sqlite')) {
            $cluDst = Join-Path $backendDir 'clustering_v3_1'
            New-Item -ItemType Directory -Force -Path $cluDst | Out-Null
            # + map positions and the k-selection report for the ver2 companion (companion_team_v31_ver2.py)
            foreach ($f in 'two_tracks_v3_1.sqlite', 'assembly_clusters_v3_1.sqlite', 'projections_v3_1.sqlite', 'two_tracks_v3_1_report.json') {
                if (Test-Path (Join-Path $clu $f)) { Copy-Item (Join-Path $clu $f) $cluDst -Force }
            }
            # 2026-12-14: the shared Yoshino dataset (one source copy in data\Yoshino), so Similar walls can name the
            # exterior-wall systems of the Tiger EX catalogue for exterior walls (similar_walls_ver2.py, read-only).
            $yoshinoJson = Join-Path (Split-Path $PSScriptRoot -Parent) 'data\Yoshino\yoshino_partition_systems.json'
            if (Test-Path $yoshinoJson) { Copy-Item $yoshinoJson $cluDst -Force }
        }
    }
    # The pane's 'Start AI Backend' button looks for SpecSynthAI_Backend\.venv\Scripts\python.exe.
    # Point it at the shared Python environment in Team9_AI_Backend (a link, not a copy).
    $venvLink = Join-Path $backendDir '.venv'
    if ((Test-Path $teamVenv) -and -not (Test-Path $venvLink)) {
        New-Item -ItemType Junction -Path $venvLink -Target (Resolve-Path $teamVenv) | Out-Null
    }
    Write-Host "AI backend deployed to $backendDir"
    if (-not (Test-Path (Join-Path $venvLink 'Scripts\python.exe'))) {
        Write-Host "AI Assistant + Companion: run share_package\Setup-AI-Assistant.cmd once (downloads the AI's Python packages)." -ForegroundColor Yellow
    }
} else {
    Write-Warning "AI backend not found at $teamBackend (run 'git pull' in SpecSynthAI.ver1). AI Assistant will stay offline."
}

# Detail drawings for the Workflow pane's Assembly step (2026-12-05): SpecSynth's own section drawings of the Yoshino
# walls, made by data\Yoshino\make_section_drawings.py (one source copy in the shared data folder). Without the
# folder (e.g. a fresh repo copy) the pane simply shows no drawing.
$drawingsSrc = Join-Path (Split-Path $PSScriptRoot -Parent) 'data\Yoshino\section_drawings'
if (Test-Path (Join-Path $drawingsSrc 'index.json')) {
    $drawingsDst = Join-Path $installDir 'YoshinoDrawings'
    New-Item -ItemType Directory -Force -Path $drawingsDst | Out-Null
    Copy-Item (Join-Path $drawingsSrc 'index.json') $drawingsDst -Force
    Copy-Item (Join-Path $drawingsSrc '*.png') $drawingsDst -Force
    Write-Host "Yoshino detail drawings installed to $drawingsDst"
}

# Keep an existing settings file (machine-specific paths) instead of resetting it.
# (dotnet build only copies specsynth_settings.json when the source copy is newer.)
# Only an EMPTY ResearchProjectRoot is filled in (fresh install, e.g. from the repo): this folder's Optimisation\.
# The CTE tables are then found next to it (..\data\CTE_Dataset\data). Values already set are never changed.
$settingsFile = Join-Path $installDir 'specsynth_settings.json'
if (Test-Path $settingsFile) {
    $text = Get-Content $settingsFile -Raw
    $pattern = '"ResearchProjectRoot"\s*:\s*""'
    if ($text -match $pattern) {
        $opt = (Join-Path $PSScriptRoot 'Optimisation').Replace('\', '\\')
        Set-Content -Path $settingsFile -Value ($text -replace $pattern, ('"ResearchProjectRoot": "' + $opt + '"')) -Encoding utf8 -NoNewline
        Write-Host "Set ResearchProjectRoot in $settingsFile"
    }
}

# CTE building-code tables that come with the repo copy (data\CTE_Dataset\data at the repo root, next to this folder).
# CteDatasetPath is filled in only when it is missing or empty; a value already set is never changed.
$cteRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'data\CTE_Dataset\data'
if ((Test-Path $settingsFile) -and (Test-Path (Join-Path $cteRepo 'parameters.csv'))) {
    $text = Get-Content $settingsFile -Raw
    $cteJson = $cteRepo.Replace('\', '\\')
    $emptyCte = '"CteDatasetPath"\s*:\s*""'
    $new = $null
    if ($text -match $emptyCte) {
        $new = $text -replace $emptyCte, ('"CteDatasetPath": "' + $cteJson + '"')
    } elseif ($text -notmatch '"CteDatasetPath"') {
        $new = ([regex]'\{').Replace($text, ("{`r`n  `"CteDatasetPath`": `"" + $cteJson + "`",`r`n"), 1)
    }
    if ($new) {
        Set-Content -Path $settingsFile -Value $new -Encoding utf8 -NoNewline
        Write-Host "Set CteDatasetPath in $settingsFile"
    }
}

if (-not (Test-Path $manifest)) {
    $guid = [guid]::NewGuid().ToString().ToUpper()
    @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>SpecSynth.AI</Name>
    <Assembly>SpecSynthAI_ver2\SpecSynthAI.ver2.dll</Assembly>
    <AddInId>$guid</AddInId>
    <FullClassName>SpecSynthAI.App</FullClassName>
    <VendorId>IAAC9</VendorId>
    <VendorDescription>IAAC Research Studio Team 9</VendorDescription>
  </AddIn>
</RevitAddIns>
"@ | Set-Content -Path $manifest -Encoding utf8
    Write-Host "Created manifest: $manifest"
}

Write-Host ""
Write-Host "Installed to $installDir"
Write-Host "Start Revit $revitYear and open the 'SpecSynth.AI' tab."
Write-Host "Optional: set Python paths in $installDir\specsynth_settings.json"
