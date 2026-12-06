# SpecSynth AI: clean working copy

This folder is a separate, cleaned-up copy of the Revit plug-in from
`TKn0312/research_studio_team_9` (main, commit `a18cf53`, 26 Nov 2026).
It is **not** connected to GitHub, and nothing in the GitHub repository was changed.

## Contents

| Folder / file | What it is |
|---|---|
| `SpecSynthAI/` | The Revit 2027 add-in |
| `01_Thermal_Engine/` | Thermal calculation library (U-value etc.) |
| `ThermalEngine.UI/` | Thermal engine window used by the add-in |
| `SpecSynthAI.slnx` | One solution with all three projects |
| `install.ps1` | Builds and installs the add-in into Revit 2027 in one step |

The ML engine, docs, specs, tests and demo outputs stay in the GitHub repo. They are not part of the plug-in build.

## Name: "SpecSynth AI.ver2"

This copy installs as **SpecSynth AI.ver2**, next to the classmates' original **SpecSynth AI**. It has its own:
- ribbon tab and pane title: `SpecSynth AI.ver2`
- DLL: `SpecSynthAI.ver2.dll`, in `%APPDATA%\Autodesk\Revit\Addins\2027\SpecSynthAI_ver2\`
- dockable pane IDs (`ComplianceModePaneProvider`, `ProjectPerformancePaneProvider`), so both versions can load at the same time

The stored-data IDs (heatmap recovery, material metadata) and the requirements file in `%LOCALAPPDATA%` are **shared** with the original, so both versions read the same model data.

## Install

Best with Revit closed. In this folder run:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

## What was cleaned up

### Builds out of the box
- **Project references fixed.** They pointed to `..\..\..\06_AI_Performance_Engine\...`, a folder on one team member's PC. They now point to `..\01_Thermal_Engine` and `..\ThermalEngine.UI`.
- **Duplicate engine copy removed.** `SpecSynthAI/01_Thermal_Engine` (an older copy, including its `bin/obj` build output) is gone, so the engine code is no longer compiled twice.
- **NuGet DLLs copied automatically.** `CopyLocalLockFileAssemblies` puts ClosedXML and its dependencies next to the add-in. Revit needs them for the Excel export.
- **Revit path is one setting.** Set `RevitInstallDir` in the `.csproj` if Revit is installed somewhere else.

### No more paths from one person's computer
- `OptimisationExecutionService` and `OptimisationRunHistoryService` had hardcoded paths:
  `D:\02_LEARNING\...\SpecSynth_AI` and `C:\Users\FawadSaleem\Anaconda3\envs\arch_ai\python.exe`.
- Both paths now come from **`specsynth_settings.json`**, installed next to `SpecSynthAI.dll`.
  If a path is empty, the command now says which setting to fill in and where the file is.
- New code: `SpecSynthAI/Services/SpecSynthSettings.cs`.

### Simpler, friendlier ribbon
Before: 14 buttons in one "Inspection" panel, with test tools mixed in among the everyday ones.
After:

| Panel | Buttons |
|---|---|
| **Check** | Inspect Element · Wall Performance · Compliance Mode · Performance Dashboard |
| **Project** | Project Requirements · Material Importer |
| **Export** | Thermal Schedule · Project Walls |
| **Developer** | *Developer Tools* drop-down: Thermal Extraction Test, Validate Thermal Classification, Assembly Evaluation, Pipeline Integration Test, Assembly Dataset Pipeline, Test Optimisation Result |

Every button now has a hover tooltip. Command class names are unchanged, so behaviour is the same.

### Removed (unused, still on GitHub)
- `Commands/ExportScheduleCommand.cs`: empty class
- `Commands/OpenComplianceModePaneCommand.cs`: not used anywhere (Compliance Mode button does the same)
- `Commands/RunAssemblyDatasetPipelineCommand.cs`: not on the ribbon, hardcoded `D:\` path (the "Test" version with file pickers is kept)
- `Diagnostics/DiagnosticValidationRunner.cs`, `Diagnostics/OptimisationIntegrationValidationRunner.cs`: never called
- `project_requirements_backup.json`: old backup, not used
- `ThermalEngine.UI/ThermalEngine.UI.slnx`: replaced by the single solution

### Small code fixes
- `ComplianceChecker.CheckThermalConductivity` now declares that `product` may be null. It already returned `CANNOT VERIFY` in that case, so behaviour is unchanged.
- Build warnings went from 14 to 11. The remaining ones are null-safety warnings in `ComplianceSelectionHandler`, `ProductThermalLayerMapper`, `WallAssemblyDatasetMapper` and `ProjectPerformancePane`.

### Not changed (on purpose, per `AGENTS.md`)
- Requirement thresholds, `products.json`, `project_requirements.json`
- PASS / FAIL / CANNOT VERIFY logic and wording
- Heatmap recovery, compliance pane, performance dashboard behaviour

## Status
- Builds with 0 errors.
- **Not yet tested inside Revit.** Check the new ribbon layout and the buttons after installing.

## Suggested next steps
1. **Optimisation:** `run_optimisation.py` (expected in `05_Research_Experiments/04_Integration`) is not in the GitHub repo, so optimisation can't run on any machine but Fawad's yet. Add it to the repo, then point `ResearchProjectRoot` at it.
2. **One product catalogue loader:** `products.json` is located and loaded separately in about 9 places (commands, events, services). One shared loader would make errors consistent and simpler to fix.
3. **Icons:** only 2 of the 14 buttons have icons.
4. **Remaining null warnings:** worth fixing, since some could crash on walls with missing data.
5. **Back to GitHub (team decision):** the reference-path fix and removing the duplicate `SpecSynthAI/01_Thermal_Engine` would let anyone build the main repo.

## 2026-11-30 sync with GitHub (commit 5f48372)
- Upstream plug-in code (SpecSynthAI/) and thermal engine: unchanged (06_AI_Performance_Engine copies are byte-identical).
- Bundled 04_Product_Dataset/02_Datasets/Development/specsynth_products_seed_v1.0.0.json (unchanged copy) so Material Importer opens it by default.
- run_optimisation.py now exists upstream, but its engine 02_Pipeline/run_stage7_2_surrogate_nsga2.py is still missing, so optimisation cannot run yet; settings left empty.

## 2026-12-01 optimisation engine, Catalogue v3.0, promo restyle
- **Optimisation works again.** The team's `run_stage7_2_surrogate_nsga2.py` was never committed. It is rebuilt in `Optimisation\05_Research_Experiments\02_Pipeline\` (stdlib only), from Stage 6.1 NSGA-II + the saved Stage 9.10 results. `run_optimisation.py`, catalogue, schemas copied unchanged from the GitHub clone.
  Tests: `python -m unittest discover -s tests -v` in `Optimisation\05_Research_Experiments` replays 19 saved Revit request/result pairs (all pass; log in tests\last_test_run.txt). Carbon/cost stay synthetic_illustrative.
- **Material Library reads Production Catalogue v3.0** (`Services\CatalogueV3Adapter.cs`): products.json (+ sibling tables) or the single relational JSON. Only VERIFIED / PARTIALLY_VERIFIED / PRELIMINARY, non-superseded evidence is used; each value keeps source_id. Catalogue v3 has no Revit material mapping, so import stays blocked (correct).
- New setting `ProductDatasetPath` (opens by default). Installed settings set ResearchProjectRoot, PythonExecutable, ProductDatasetPath.
- **Promo-video look** (`UI\SpecSynthTheme.cs`): black ground + blue glow + grid, charcoal 12 px cards, mono spaced labels, serif accent headings, dark controls, brand ribbon icons. Old light colours are mapped in `SpecSynthTheme.MapHex`. Pre-theme UI copy: scratchpad only.

## 2026-12-02 compressive strength fix
- **Bug (also on GitHub):** `Models\Product.cs` had no JSON names on `CompressiveStrengthKPa` / `CompressiveStrengthToleranceKPa`, so the `SnakeCaseLower` policy expected `compressive_strength_k_pa` and every product loaded from products.json had compressive strength **0 kPa** (e.g. SSAI_PIR_Insulation: file 250, add-in 0). This affected the thermal schedule column and the product validation check.
- **Fix:** added `[JsonPropertyName("compressive_strength_kPa")]` and `[JsonPropertyName("compressive_strength_tolerance_kPa")]`. No data or threshold changed.
- Verified: the contract check in `Team9_Catalogue_DB\...\12_Catalogue_Pipeline\tests\contract_check` (compiled against this copy) now reads 250 kPa; the full add-in builds in Release (0 errors). **Not yet installed into Revit.**
- Same one-line fix suggested for the GitHub repo (team decision).

## 2026-12-02 optimisation rebuilt (to work like Fawad's recording)

Why: the optimisation in the GitHub code could never run. The dashboard sent a request with no wall
(`baseline_assembly` empty), in mode `controlled_stage7_2`, which the Stage 9.10 adapter rejects. The C# reader also
rejected the adapter's `schema_version` 1.1.0 results, and the run history could not parse `SSAI-OPT-…-fff` IDs.
The catalogue engine shown in the recording ("Catalogue — Discrete Product Variants") was never pushed to GitHub
(main `5f48372`, branch `kaz`); only its inputs, tests and 14 saved Revit runs were.

Changes (clean copy only; GitHub clone untouched):
* `Optimisation/05_Research_Experiments/05_Catalogue_Optimisation_Integration/` copied from the team repo, plus
  `02_Scripts/run_catalogue_discrete_optimisation.py` (rebuilt engine, standard library only) and
  `03_Tests/test_golden_revit_runs.py`. The team's 6 tests pass, and all 14 saved Revit runs and the example
  result are reproduced field for field. Intended difference: `catalogue.dataset_version` now reports the declared
  `master-1.0` (the original wrote null).
* `Optimisation/05_Research_Experiments/04_Integration/output/`: the team's 126 saved Stage 9.10 / 7.2 run files
  (timestamps kept), so RUNS shows the history.
* C#: `OptimisationRequest.cs` (replaceable layer, priority weights, engine modes), `OptimisationResult.cs`
  (catalogue fields), `OptimisationJsonService.cs`, `OptimisationRunHistoryService.cs` / `…HistoryItem.cs` (both
  run folders, engine labels, data-integrity warnings), `Services/OptimisationExecutionService.cs` (engine paths,
  wall baseline required, catalogue carbon+cost refused), `UI/CatalogueOptimisationResultsView.cs` (new),
  `UI/OptimisationResultsView.cs` (limitations text, priority column), `UI/ProjectPerformancePane.cs`
  (tabs OVERVIEW / WALL / OPTIMISE / RUNS / AI INSIGHTS; the inspected wall becomes the baseline; engine,
  replaceable layer, priorities, constraints, export request JSON; catalogue run comparison).
* Checked outside Revit (scratch harness, 22 checks): both engines run through the C# service with real Python;
  the catalogue Pareto front equals Fawad's saved run, and the Stage 9.10 top solution equals the saved run. Not yet checked inside Revit.

## 2026-12-02 Material Importer rebuilt (Construction Product Intelligence)

Rebuilt from Fawad's screen recording (the window's code was never pushed to GitHub).

- `SpecSynthAI/UI/MaterialImporterWindow.cs` — new window: Open catalogue / Export quality report / Export SKU readiness;
  dataset card with 5 tiles; Product Explorer (search, category, data status, variant readiness, multi-property
  filter with Match ALL/ANY, sort by property Low/High); tabs OVERVIEW, PROPERTIES & EVIDENCE, VARIANTS, COMPARE,
  DATA QUALITY, RAW JSON; Revit import eligibility card + Import into Revit. Previous version kept in the session scratchpad.
- `SpecSynthAI/Services/ProductCatalogueWorkspace.cs` — loads the master-1.0 export (products + variants + sources) and
  assesses every variant: INCOMPLETE (no positive thickness or λ), BLOCKED (no / unresolved / non-evidence source,
  λ only typical/approximate/range, PRELIMINARY, or a name Revit cannot use), ELIGIBLE otherwise.
  "Eligible" = dataset readiness, not an independent manufacturer audit; published data_status is shown, never rewritten.
  Reproduces the video exactly: 182 products, 1,941 variants, 58 manufacturers, 1,749 eligible, 189 incomplete, 3 blocked
  (Promat Masterboard, λ 'manufacturer_typical'); VERIFIED + Import ready = 10 products.
  Other datasets (seed v1.0.0, Production Catalogue v3.0) still open through ProductLibraryService.
- Import: one Revit material per variant, named "<product> - <variant ID>"; RevitMaterialCreationService.ValidateProduct
  still runs before the request. `Product` gained ParentProductId / VariantId / Sku (JsonIgnore); the success dialog
  now lists Product ID, Variant ID and SKU.
- `ProductCatalogue/master-1.0/` — copy of the team's master-1.0 Revit export (unchanged), shipped next to the DLL and
  opened by default (after ProductDatasetPath in specsynth_settings.json, if set).
- Note: 222 of the 1,749 eligible variants are published as PARTIALLY_VERIFIED (same as the video's rule).

## 2026-12-02 optimisation fix for real Revit walls + visibility fixes

**Why optimisation did not work in Revit:** it refused every ordinary Revit wall. The test wall
`M_Exterior - CMU on Mtl. Stud` (from the Revit journal) has an air layer and a metal-stud layer with no λ, and two
0 mm layers (air, vapour retarder). The request validator and both Python engines rejected any layer without λ or
thickness, and Stage 9.10 also needed a complete baseline U-value. The errors only showed in the small status bar.

Fixes (no conductivity is ever invented; PASS/FAIL/CANNOT VERIFY untouched):
* 0 mm layers are left out of the request (they have no thermal resistance).
* New OPTIMISE option (on by default): *keep layers without a verified λ, resistance counted as 0*. They keep their
  thickness (wall-thickness limit) and are sent as `thermal_resistance_excluded: true`. The baseline U is then
  conservative (upper bound), calculated with the engine's own Rsi 0.13 / Rse 0.04. An unknown-λ layer chosen as the
  replaceable layer never blocks a run.
* Python: `04_Integration/run_optimisation.py`, `02_Pipeline/run_stage7_2_surrogate_nsga2.py` and
  `run_catalogue_discrete_optimisation.py` accept the flag (R = 0) and list the excluded fixed layers in the message
  / report. Requests without the flag behave exactly as before: all team tests and golden Revit runs still pass.
* Replaceable layer is pre-selected: an insulation layer, else a stud / cavity layer.
* Run messages (errors and success) now show under the Run button, not only in the status bar.
* The Run handler makes sure it resumes on the UI thread after Python (otherwise UI updates would throw on a worker thread).

Visibility:
* Status bar scrolls (was cut at 90 px, so the project-analysis report was clipped).
* RUNS: compare drop-downs showed the class name `SpecSynthAI.…OptimisationRunHistoryItem`; they now show the run label.
* RUNS: data-integrity box was a cream (#FFF9EB) light box; now dark amber.
* Project Model Overview: the wall classification table had both scrollbars disabled, so the U-value / target / status
  columns and extra rows were unreachable; KPI labels wrapped instead of clipped.

Checked outside Revit with a WPF render harness (scratchpad): the user's wall runs end to end through the real pane and
Python, Stage 9.10 (U + carbon + cost) gives 52 Pareto solutions, catalogue U + carbon 13 and U + cost 2. Harness runs were deleted from the run folders.
Compared with the GitHub plug-in, no command or method is missing (the 5 removed files were unused, see above).
Installed into Revit 2027 on 2026-12-02 15:28 (settings kept). Not yet tested inside Revit.

## 2026-12-03 layer picker for optimisation
* Clicking Run with no layer chosen (or a 0 mm layer) no longer fails: it opens **Choose the layer to optimise**
  (`UI/ReplaceableLayerDialog.cs`): the wall section drawn to scale + the layer list, recommended layer pre-selected,
  0 mm layers greyed out. The run continues with the chosen layer; Cancel stops it.
* New button under the drop-down: *Choose layer from wall section…* opens the same dialog at any time.
* Recommendation from the wall assembly: insulation name → stud / cavity / frame → air gap → lowest known λ → thickest layer.
* Checked with the render harness (dialog and pane with the user's CMU/metal-stud wall). Installed 2026-12-03 10:28; not yet tested inside Revit.

## 2026-12-03 checked in Revit (GuestRoom_K1-1.rvt) and fixed
Checked in the running Revit: the catalogue run SSAI-CAT-20261203-103414-528 worked end to end (request → Python →
13 Pareto solutions, chart, table, RUNS history). Found and fixed:
* **Single-layer walls.** `SS NW-1 party wall 169` is one 169 mm "Gypsum Wall Board" layer, so replacing it replaced the
  whole wall (fixed layers 0 mm, R = 0). The pane, the layer dialog and the success message now warn about this and
  say how to fix it in Revit (Edit Type > Structure). This also explains the earlier empty layer drop-down: the old
  suggestion only knew insulation / stud names.
* **Mouse wheel stuck** over tables / charts inside the pane: `SpecSynthTheme.Apply` now forwards the wheel to the next
  scroll area that can move (all ver2 windows).
* **Result tables cut off** at pane width: key columns first (U, kgCO₂e/m² or price, thickness), product name wraps;
  price / currency columns only when the run has prices.
* Baseline text now updates when the layer drop-down is changed by hand.
Rendered with the harness. Installed 2026-12-03; the wheel fix and the new columns are not yet checked inside Revit.

## 2026-12-03 — Revit check, mouse wheel (built, not installed yet)

- Checked in Revit: the single-layer WARNING shows in the OPTIMISE baseline box (amber) for `SS NW-1 party wall 169`.
- Mouse wheel over the dashboard still did not scroll inside Revit (PageUp/PageDown did). Cause: the wheel handler left
  scrolling to WPF's default step, which gets lost in Revit's dockable pane. `SpecSynthTheme.ForwardWheel` now always
  scrolls the nearest scroll area that can move itself (48 px per notch, or 3 rows for DataGrid/ListBox).
- Builds with 0 errors. Needs install (close Revit, run install.ps1). Results table and success message were not re-checked
  in Revit because the automation tool's clicks don't reach the pane; they were checked earlier in the render harness.
- Installed 2026-12-03 10:51. User confirmed in Revit with a real mouse: the dashboard scrolls with the wheel.
  (Automated clicks from the computer-use tool don't reach the pane's buttons; that is a tool limit, not an add-in bug.)

## 2026-12-03 — 0 mm layers no longer count as errors (installed 11:30)

- Checked in Revit: Wall Performance on `M_Exterior - CMU on Mtl. Stud` listed the 0 mm Air and Vapor Retarder as
  "Invalid thickness" errors. A 0 mm layer adds no thermal resistance, so it is not an error.
- `01_Thermal_Engine/Services/ThermalCalculator.cs`: 0 mm layers are left out before validation, with a warning
  ("Left out (0 mm, adds no thermal resistance): …"). Negative or non-numeric thickness is still an error; a wall with only
  0 mm layers gives "no layers with a thickness". No λ is invented: Air 15 mm and Metal Stud still block the U-value.
- `UI/ProjectPerformancePane.cs` and `Services/LayerDiagnosticService.cs` matched wall layers to results by position; they
  now skip the same 0 mm layers so the lists stay aligned.
- `Commands/CalculateWallPerformanceCommand.cs`: the report shows a NOTES section with these warnings.
- Tested with a small console check: the CMU wall now shows only the 2 real λ errors; with 0 mm layers and known λ
  the U-value is 2.2216 W/(m²·K), same as by hand. Builds with 0 errors. Not run in Revit yet.

## 2026-12-03 — AI Spec Assistant ported from GitHub (installed 11:44)

- ver1 pulled to `763f630` (team/main). Ported only the AI Spec Assistant from `03cc32b` + `cd1d095`:
  `UI/AiAssistantPane.cs`, `Services/AiBackendClient.cs`, `Commands/OpenAiAssistantCommand.cs` copied unchanged.
- `Providers/AiAssistantPaneProvider.cs`: own pane id 35BF05F3-… (the team add-in uses B83E1C42-…; Revit refuses duplicates),
  title "SpecSynth AI.ver2 Assistant", `SpecSynthTheme.Apply` for dark controls + wheel scrolling.
- `UI/SpecSynthTheme.TeamPanes.cs` (new, `SpecSynthTheme` is now `partial`): the team theme names (BgCanvas, CreateCard,
  CreatePrimaryButton, CreateStatusPill, …) mapped onto the ver2 brand palette. New ribbon panel "AI" with an Assistant icon.
- Not taken: the obsidian re-styling of Compliance/Performance/Importer/Requirements/Inspection panes (visual only; ver2 has its own theme).
- `install.ps1`: copies `..\SpecSynthAI.ver1\SpecSynthAI_Backend` to `<install>\SpecSynthAI_Backend` (never overwrites
  chroma_db_v3, chroma_db_staging, staging_extractions.db, extracted_swatches) and links `.venv` -> `Team9_AI_Backend\.venv`.
- Tested: add-in builds (0 errors); GitHub's `test_audit_regression.py` passes with the Team9 venv (scratch copy);
  backend on a test port answered health/query/layers exactly as the C# client reads them. Not run in Revit yet.
- Note: only one backend can own port 8000. If the team add-in's (older) backend is running, both panes talk to that one.
- Installed 11:44. Old team backend on port 8000 stopped (user OK); new backend started from <install>\SpecSynthAI_Backend and answered /health (4984 assemblies, 255 products) and a query on port 8000. Pane not yet opened in Revit.

## 2026-12-03 — Revit check of the AI Assistant; engine name clash found (built, not installed yet)

- Checked in Revit: "SpecSynth AI.ver2 Assistant" pane opens, shows Live · synced, the example query returns 4 Yoshino
  A-2000 walls, View Layers and wheel scrolling work. Ribbon panel "AI" shows. Project analysis runs (15 walls, 12 types).
- FOUND: Revit had loaded ThermalEngine.dll and ThermalEngine.UI.dll from the TEAM add-in (SpecSynthAI_Team9) only. Same file
  name -> Revit loads the first one, so ver2 silently ran the team engine (0 mm fix not active, light "white card" overview).
  Fix: ver2 builds them as ThermalEngine.ver2.dll / ThermalEngine.UI.ver2.dll (AssemblyName only; namespaces unchanged);
  install.ps1 deletes the old-named copies. Views load under the new name (tested in a small WPF check).
- ThermalEngine.UI/Views/ProjectOverviewView.xaml + LayerAnalysisView.xaml: light colours mapped to the ver2 dark palette
  (rendered to PNG to check). Backups of the previous XAML were kept in %TEMP% only.
- Data notes (team catalogue, not changed): A-2000 WI U = 0.494 is ESTIMATED_BY_DATASET_AUTHOR / PRELIMINARY with no source,
  yet the pane shows it like a fact; its "1 hour" fire rating is a Japanese national certification marked NOT_TRANSFERABLE
  to EN 13501-2 ("usable for EU compliance: False").
- Installed 11:54/11:57 (ThermalEngine.ver2.dll, ThermalEngine.UI.ver2.dll). Not yet re-checked in Revit.

## 2026-12-03 — Query → model plan, step 1: show what the query understood (installed 12:00)

- New `AiBackend_ver2\api.py` (ver2-owned). install.ps1 deploys the team `api.py` as `team_api.py` and this file as
  `api.py` (the pane starts `python api.py`, so no C# change). Team files unchanged; catalogue opened read-only.
- POST /api/query now also returns `constraints` (the limits the engine filtered on: max thickness mm, max U W/m²K,
  min TLD dB, max mass kg/m², fire text, manufacturer, class) and the answer starts with "Understood: ...".
  The plan is captured from the engine's own call (no second Gemini call).
- Labels: data_status gets "· U ESTIMATED / U CALCULATED / U DECLARED" (from assembly_performance.value_type);
  fire ratings with NOT_TRANSFERABLE in the notes get "· national, not EN 13501-2" and a CANNOT VERIFY note in the answer.
  Each wall also gets `evidence` {value types, statuses, source_name, source_url} for the model check (step 2).
- Tested: scratch copy on port 8011 (4 queries), team test_audit_regression PASSED with the layer (4984 / 255),
  live backend on 8000 restarted from the install folder and answers with layer ver2-constraints-1. Not yet seen in Revit.
- Checked in Revit 12:05-12:07 (GuestRoom_K1-1.rvt): AI pane shows "Understood: max thickness 150 mm · min TLD 56 dB · fire
  rating contains '1 hour'", pills "PARTIALLY_VERIFIED · U ESTIMATED", fire "· national, not EN 13501-2" and the CANNOT VERIFY
  note. Wall Performance (title "SpecSynth AI.ver2") on M_Exterior - CMU on Mtl. Stud: 0 mm Air + Vapor Retarder now listed
  under NOTES, not errors -> the ver2 engine is the one loaded. Still INCOMPLETE (correct): Air 15 mm and Metal Stud Layer have
  no conductivity in Revit. Performance Dashboard overview cards are dark (15 walls, 12 types, 9 valid, 3 invalid, 1 failed,
  1 unsupported). Cosmetic: card labels wrap mid-word in a narrow pane ("CALCULATIO / NS").

## 2026-12-03 — Query → model plan, step 2: check model wall types against the query (installed 12:13)

- Backend (`AiBackend_ver2\api.py`, layer ver2-constraints-2): remembers the last question and serves it at
  GET /api/last-query (query, limits, catalogue matches with evidence). 404 until a question is asked.
- New ver2 strip under the AI Assistant ("CHECK MODEL AGAINST THIS QUERY · VER2", can be hidden):
  `UI/QueryModelCheckPanel.cs`, `Events/QueryModelCheckEventHandler.cs`, `Services/QueryModelCheck.cs`;
  `Providers/AiAssistantPaneProvider.cs` hosts the team pane (unchanged) + the strip.
- "Check model": every placed wall type vs the limits. Thickness = type Width; U = ver2 ThermalEngine (same as Wall
  Performance); TLD = a type parameter with "TLD" in its name, else CANNOT VERIFY; fire = type parameter "Fire Rating"
  compared in minutes ("1 hour" = "60 min" = "EI 60"), unreadable text -> CANNOT VERIFY; mass -> CANNOT VERIFY;
  manufacturer / class / λ are catalogue-only and skipped. Overall: any FAIL -> FAIL, else any CANNOT VERIFY -> CANNOT VERIFY.
  Each line has a tooltip with the evidence (which parameter / calculation the value came from).
- "Colour walls in view": uses the existing Compliance Heatmap session + recovery snapshot (green / red / blue),
  so Check > Compliance Mode resets it. Only view overrides; nothing drawn or changed in the model.
- Project requirements (U thresholds) are NOT overwritten by a query.
- Tested outside Revit: 17 rule/endpoint checks passed (scratchpad qcheck), team regression passed.
- Checked in Revit 12:15-12:16 (GuestRoom_K1-1.rvt), query "1 hour fire-rated partition under 150 mm with TLD >= 56":
  12 wall types -> 0 PASS · 3 FAIL · 9 CANNOT VERIFY (e.g. M_Exterior - CMU on Mtl. Stud 197 mm > 150 mm FAIL; no TLD
  parameter and empty Fire Rating -> CANNOT VERIFY). Tooltips show the evidence. "Colour walls in view": 15 walls,
  4 FAIL red / 11 CANNOT VERIFY blue, Compliance pane shows "3D · query check". Check > Compliance Mode reset: 15 restored,
  recovery data removed. "Ask a question in the Assistant first" shown when no query yet.
- Cosmetic: strip title runs under "HIDE" in a narrow pane.

## 2026-12-03 — Query → model plan, step 3: catalogue options + "Link" to wall type (installed 12:20)

- Each FAIL / CANNOT VERIFY card in the Check model strip lists up to 3 catalogue walls from the last query, closest in
  thickness to the model wall first, with the gap ("136 mm (−61 mm vs model) · U 0.494 W/m²K (−0.106 vs model) · ...").
  Tooltip = evidence (source document, status, link).
- "Link" writes 5 shared TYPE parameters (group SpecSynth, Identity Data) on the wall type after a Yes/No dialog:
  SpecSynth_Catalogue_ID, _Catalogue_Name, _Evidence, _Evidence_URL (URL type), _Linked_Query. Fixed GUIDs
  6F1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C41..45; shared parameter file %LOCALAPPDATA%\SpecSynthAI\SpecSynth_ver2_SharedParameters.txt
  (the user's own shared parameter file setting is restored afterwards). Text only: layers / thickness / geometry unchanged.
  Ctrl+Z undoes it. Computed templates without a source document can't be linked (button disabled, AGENTS.md evidence rule).
- Backend layer ver2-constraints-3 adds source_title to the evidence.
- Strip title shortened to "CHECK MODEL · VER2" (no longer runs under HIDE).
- Tested outside Revit: 23 rule/endpoint checks OK. Parameter creation/writing not yet run in Revit.
- Checked in Revit 12:24 (GuestRoom_K1-1.rvt): options listed per FAIL / CANNOT VERIFY type with gaps and evidence tooltip.
  Link A-2000 WI-S -> "M_Exterior - CMU on Mtl. Stud": confirmation dialog listed all 5 values, Yes -> Edit Type > Identity
  Data shows SpecSynth_Catalogue_ID ACT_V15_YG_A_2000_WI_S, _Name, _Evidence (Yoshino catalogue 0137_002-2109 ...),
  _Evidence_URL https://www.catalabo.org/catalog/detail/434550000, _Linked_Query ("..." · model check FAIL · linked
  2026-12-03 12:24). Manufacturer / URL / Type Comments untouched. The link was left in the (unsaved) model.
- Noticed: Revit's own "Thermal Transmittance (U)" for that type is 0.3472 W/m²K, while the ver2 engine says CANNOT VERIFY
  (Air 15 mm + Metal Stud Layer have no λ). Revit's analytic value is not product evidence; could be shown as a reference.

## 2026-12-03 — Query → model plan, step 4: query limits -> OPTIMISE tab (installed 12:27)

- OPTIMISE > Optimisation constraints: button "Use limits from AI Assistant query" (`UI/ProjectPerformancePane.QueryLimits.cs`,
  2 hook lines in ProjectPerformancePane.cs). Max thickness -> "Maximum wall thickness (mm)" constraint. Max U -> after a run,
  a banner above the results: "Query limit max U x W/m²K: n of N Pareto solutions PASS, m FAIL. Best U ...". The optimiser
  itself has no U limit (it minimises U). TLD / fire / mass / min thickness are listed as "not optimised here".
- Rules in `Services/QueryModelCheck.cs` (OptimiserHandOff). Tested outside Revit: 27 checks OK.
- Found (team question parser, not changed): "U-value below 0.35" is understood, "U value less than 0.3" is not
  (no max_u_value). Without a Gemini key only the heuristic parser runs.
- Checked in Revit 12:29 (GuestRoom_K1-1.rvt): query "external wall under 200 mm with U-value below 0.35" -> Understood
  max thickness 200 mm · max U 0.35. OPTIMISE > "Use limits from AI Assistant query" set Maximum wall thickness 350 -> 200 and
  listed both limits. Baseline M_Exterior - CMU on Mtl. Stud; Stage 9.10 run SSAI-OPT-20261203-122931-973: 8 Pareto solutions;
  banner "Query limit max U 0.35 W/m²K: 1 of 8 Pareto solutions PASS, 7 FAIL. Best U in this run: 0.339 W/m²K."
  (Stage 9.10 carbon/cost are synthetic_illustrative, shown by the existing results view.)
- Query -> model plan: steps 1-4 done; step 5 (honest U / fire labels) was delivered with step 1.

## 2026-12-03 — Overview label fix (installed 12:32)

- ThermalEngine.UI/Views/ProjectOverviewView.xaml: MetricLabel uses WrapWithOverflow (never splits a word). Shorter labels with
  the full meaning as tooltip: VALID CALCULATIONS -> VALID U-VALUES; SUCCESSFUL / FAILED EXTRACTIONS -> READ OK / READ FAILED;
  INVALID CALCULATIONS -> NO VALID U; UNSUPPORTED WALLS -> UNSUPPORTED. Card subtitles wrap instead of being cut off.
  Rendered at 380 px to check. Backup of the previous XAML in %TEMP%\ProjectOverviewView.before-labels.xaml.
- Checked in Revit 12:33: labels show as whole words (READ OK 11 · READ FAILED 1 · NO VALID U 3 · UNSUPPORTED 1; 15 walls,
  12 types, 9 valid). Subtitles wrap. Leftover: "VALID U-VALUES" breaks at the hyphen ("VALID U- / VALUES"); next install
  could use a non-breaking hyphen (U+2011).

## 2026-12-03 — Friendlier, interactive Check model (installed 12:38)

- User chose: click card -> show walls, and a resizable split.
- `Providers/AiAssistantPaneProvider.cs`: team search on top, drag handle (GridSplitter), Check model panel below
  (3:2 split, min heights 160 / 90). HIDE collapses the panel to its header and remembers the split.
- `UI/QueryModelCheckPanel.cs`: panel fills its height (no 300 px cap). Click a wall type card -> its walls are selected and
  zoomed to in Revit (selection + view only; message if not visible in the active view). Selected card has a blue border.
  Selecting walls in Revit highlights + scrolls to their card (Revit SelectionChanged, starts after the first Check model).
- `Events/QueryModelCheckEventHandler.cs`: Mode.Show (SetElementIds + ShowElements on walls visible in the view),
  WallTypeSelectedInRevit event.
- Overview: "VALID U‑VALUES" uses a non-breaking hyphen (no more "U- / VALUES").

### Revit check of the interactive Check model (2026-12-03, 12:40, GuestRoom_K1-1.rvt, 3D view)
- Split layout: search on top, drag handle, Check model below. Dragging the handle up gave the results more room. OK.
- Check model: 12 wall types, 0 PASS · 3 FAIL · 9 CANNOT VERIFY. OK.
- Click card "M_Exterior - CMU on Mtl. Stud" → its wall is selected and zoomed to, card gets a blue border, status "Selected 1 wall(s) in '{3D}'". OK.
- Select a "Generic - 150mm" wall in Revit → the panel scrolls to the Generic card and highlights it. OK.
- HIDE → panel folds to one header line, search gets the full height. SHOW → panel comes back. OK.
- Found: SHOW did not put the handle back exactly where it was (only the bottom row height was remembered).
  Fixed in AiAssistantPaneProvider.cs (remembers both rows). Builds with 0 errors. NOT installed or tested in Revit yet.
- Installed 12:43 and checked in Revit 12:44: dragged the handle up, HIDE, SHOW → the handle came back to exactly the same place. OK.

## Assistant redesign: "Architect's journey" workflow (2026-12-03, not installed yet)
Modelled on the team poster, brand colours unchanged. The ver2 Assistant pane now shows `UI/Workflow/SpecSynthWorkflowPane.cs`
(the team's AiAssistantPane.cs is unchanged and no longer shown in ver2). One screen per step, numbered stepper on top:
1. Ask: one chat-style box (Enter = search), example chips, backend start card only when offline, PDF import folded away.
2. Results: "You asked" + understood limits as pills; cards with a layer thumbnail, U / mm / TLD / fire coloured PASS/FAIL against
   the limits, evidence dot (verified / partly / estimated); sort chips; List / Map toggle. Map = catalogue clusters at their
   median thickness and U (real values from /api/clusters; there are no PCA coordinates), results as dots, limits dashed.
3. Assembly: section drawn to scale (coloured, hatched insulation/masonry), layer list, value tiles (PASS teal / FAIL red / no limit),
   tabs General / Thermal / Source (open document) / BIM (Link to the wall type selected in Revit: text parameters only, asks first).
4. Model: Check model with a PASS/FAIL/CANNOT VERIFY bar, filter chips, one-line rows; click = select walls + details.
5. Optimise: what the optimiser uses vs not, button opens OPTIMISE and fills the limits.
New files: Services/AssemblyDetailClient.cs, UI/Workflow/LayerVisuals.cs, UI/Workflow/SpecSynthWorkflowPane.cs.
Changed: QueryModelCheckPanel.cs (compact), QueryModelCheckEventHandler.cs (link-to-selection, open pane),
ProjectPerformancePane.QueryLimits.cs + ProjectPerformancePaneProvider.cs (ApplyQueryLimitsFromAssistant), AiAssistantPaneProvider.cs.
No backend change. Builds with 0 errors. Rendered offline with real backend data (preview harness in scratch). NOT yet run in Revit.
### Revit check of the redesign (installed 13:04, tested 13:11-13:13, GuestRoom_K1-1.rvt)
- 1 Ask → send: search ran, jumped to 2 Results (4 Yoshino walls, thumbnails, limit pills). OK.
- 3 Assembly: section + layers + tiles (thickness/TLD PASS teal), layer tooltip, tabs. OK.
- BIM "Link to the selected wall type" with a Generic - 150mm wall selected: confirmation dialog named the right type and evidence; answered No (nothing written). OK.
- 4 Model: summary bar, FAIL filter (3 rows), selecting a wall in Revit opened + highlighted its row. OK.
- 5 Optimise: BUG — button pointed at a pane id that is never registered (OPTIMISE is a tab in the shared Compliance/Performance pane), so nothing opened.
  Fixed: opens ComplianceModePaneProvider pane, starts the same services as the Performance Dashboard button, selects Performance → OPTIMISE, fills limits; errors are now reported.
  Builds 0 errors. NOT installed / tested in Revit yet.

## Cluster visualisation (2026-12-03, not installed in Revit yet)
Correction: the team's clustering DOES store 2-D PCA coordinates per wall (assembly_clusters.sqlite: pca_1, pca_2, cluster_id for all 4,984).
- Backend (ver2 layer, read-only): GET /api/cluster-map → points [id, cluster, pca_1, pca_2] + cluster profiles. VER2_LAYER ver2-constraints-4.
  Tested on port 8011 (4,984 points, 9 clusters, ~430 KB) and deployed to the running backend (restarted).
- Pane: Results › Map › "Clusters" = PCA scatter of every wall coloured by cluster (teal/red avoided: they mean PASS/FAIL), results as big dots,
  opened wall ringed, hover tooltip, click a result to open, legend click focuses a cluster. "Thickness × U" keeps the median-bubble chart.
  Assembly step: "Similar walls · clustering" mini map focused on the wall's cluster + cluster medians vs this wall.
- New file UI/Workflow/ClusterScatter.cs. Builds 0 errors; previewed offline with real data.
### Revit check of cluster map + Optimise fix (installed 13:20, tested 13:21-13:22, GuestRoom_K1-1.rvt)
- Results › Map › Clusters: 4,984 dots in 9 colours, 4 results as big dots in C5, legend "4 yours · 81". OK.
- Legend click (C3) focuses that cluster, others faded. OK.
- Click the result dot → opened A-2000 WI; Assembly shows "Similar walls · clustering" (C5, wall ringed, medians vs wall). OK.
- 5 Optimise → button opened the SpecSynth pane on Performance Dashboard › OPTIMISE, "Maximum wall thickness (mm)" = 150 filled, applied/not-optimised note shown. OK (not run).

## Optimise + check logic review (2026-12-03, 13:30)

Checked in Revit 2027 (GuestRoom_K1-1) with the 13:20 build, plus the result file of run SSAI-OPT-20261203-132753-957.

- Model check rules: sound. Thickness is rounded to 0.1 mm, U to 0.001 W/m²K, FAIL beats CANNOT VERIFY, and the fire parser reads h / min / EI / REI.
  - Bug fixed: a TLD written as text ("56 dB (D-56)") was read as 5656. It now uses the first number (`QueryCheckRules.FirstNumber`).
  - Max U now uses `CountAtOrBelow(values, limit, 0.0005)`.
- Optimiser: max wall thickness is a real constraint. Stage 9.10 gave 38 Pareto solutions, walls 40–150 mm, none over 150 mm, all feasible, U 0.130–0.855 W/m²K.
- Optimise banner rewritten: it checks max U and max thickness separately on every solution and lists the limits the optimiser ignores (TLD, fire, mass). It used to show nothing when the query had no max U.
- Workability gaps (not fixed):
  - OPTIMISE needs a baseline wall first (WALL tab → Inspect Wall), otherwise "No wall baseline". The Assistant's Optimise step doesn't say so.
  - Carbon and cost are `synthetic_illustrative`, and the materials are synthetic archetypes (PIR A, mineral wool B, wood fibre C, phenolic D).
  - A wall with unassigned materials gives U = CANNOT VERIFY. Revit's own Thermal Transmittance is not shown as a reference.
  - A single-layer wall (Generic 150 mm) gets its whole layer replaced.
- Status: built with 0 errors (scratch buildcheck). NOT installed yet: TLD fix and new banner. Not run in Revit.

## Optimise moved into the Assistant (2026-12-03, ~14:30)

Why: the Optimise step only opened a second pane (Performance → OPTIMISE), which needed a separate WALL-tab inspect first. Now step 5 does it all in the Assistant pane.

- New `UI/Workflow/SpecSynthWorkflowPane.Optimise.cs` (the pane is now `partial`):
  ① Your wall: "Pick a wall in Revit" → section drawing, U now / thickness tiles (PASS/FAIL against the question), tap a layer to choose the one to improve (suggested one pre-selected), single-layer and "no λ" notes.
  ② What matters: chips Warmer / Less carbon / Lower cost; Generic insulation vs Catalogue products; max wall thickness follows the question until the user types a number.
  ③ Options: summary (n PASS max U), trade-off chart (`OptimiseChart.cs`: wall mm × U, ◇ = wall now, dashed limit lines, click a dot), cards "Thinnest that passes / Warmest / Least carbon / Cheapest / Best balance", full list, honest data note.
  Old OPTIMISE tab kept as "Advanced settings, run history and run comparison ›".
- New `Services/OptimiseBaseline.cs`: layer suggestion, conservative U, thermal baseline, shared by both places (ProjectPerformancePane now calls it).
- `QueryModelCheckEventHandler`: `RequestPickWall` runs the same PickObject + extraction as the WALL tab.
- Same engine defaults as the tab (insulation 40–200 mm, step 10, NSGA-II 40 × 60, keep unknown-λ layers at R = 0).
- Bug found while testing: the max-thickness box kept 350 mm instead of the question's 300 mm (pane built before the question). Fixed; rerun gave walls 208–298 mm.
- Also fixed: earlier Python edits had left `\r\r\n` line endings in ProjectPerformancePane(.QueryLimits).cs and ComplianceModePaneProvider.cs.
- Tested offline (preview harness, real Python engines, fake 5-layer wall, "External wall U-value below 0.25 under 300 mm"): Stage 9.10 → 23 options, 12 PASS; Catalogue → 11 options (URSA products with EPD source IDs), 3 PASS.
- Installed with install.ps1. NOT yet tested inside Revit (the wall pick needs Revit).
- Revit check (13:43–13:45, GuestRoom_K1-1): question "External wall U-value below 0.25 under 300 mm" → step 5 → Pick a wall → "M_Exterior - CMU on Mtl. Stud" (7 layers, 197 mm, U CANNOT VERIFY because Air has no λ), Metal Stud Layer suggested. Generic insulation run: 25 options, walls 187–297 mm (max 300 from the question), 14 of 25 PASS max U 0.25. Chart, option cards and clicking a dot ("YOUR CHOICE") all work. Catalogue mode was only tested offline.

## Requirements from project or building code (2026-12-03, ~14:15)

User: "we need to use project requirement or a code based requirement".
- Steps 4 (model check) and 5 (optimise) now start with a "Requirements from" switch: My question / Project / Building code. The choice is saved per computer in %LOCALAPPDATA%\SpecSynthAI\ver2_requirement_choice.json (nothing is written to the model).
  - Project: the team's ProjectRequirementsStore (REQ-THERMAL-002 external wall U, REQ-THERMAL-003 internal wall U), "Edit project requirements…" opens the existing RequirementsDialog. Says so when the values are only defaults.
  - Building code: province + altitude → climate zone (DB-HE Anejo B, climate_zones.csv) → exterior walls U-limit (Tabla 3.1.1.a-HE1) and interior walls U-limit (Tabla 3.2-HE1: different units / same use / no limit). Evidence on each limit: table, page, param_id, DB-HE version, PDF link. Fire (DB-SI) and sound (DB-HR) are not set from the code; the card says so.
- New `Services/RequirementSources.cs` (RequirementChoice, CteData reading the shared data\CTE_Dataset\data CSVs, RequirementBuilder). Optional setting `CteDatasetPath`; otherwise the folder is found next to the ver2 folder (no copy of the dataset).
- `QueryLimit` has `AppliesTo` (wall Function) and `Evidence`; the check applies each limit only to walls with that Function and adds "requirement: <source>" to the evidence. Walls with another Function (e.g. Foundation) → CANNOT VERIFY "none of the chosen requirements is for this kind of wall".
- Step 5: the picked wall's Function (read in RunPickWall) picks the limit; max thickness only comes from the question (the code has none), otherwise the box stays editable (default 350 mm).
- Tested offline: Barcelona 0 m → C2 → exterior U ≤ 0.49 (CTE-P0040, p.16), interior U ≤ 0.95 (CTE-P0129, p.18); test wall U 0.311 PASS; optimiser run 30 options. Built, NOT installed yet (Revit open), not run in Revit.
- Revit check (13:52–13:54, GuestRoom_K1-1): step 4 "Building code" → Barcelona 0 m → C2 → exterior U ≤ 0.49, interior U ≤ 0.95. Check model: 0 PASS / 9 FAIL / 3 CANNOT VERIFY (e.g. "SS NW-1 party wall 169": max U 0.49 (exterior walls), model 2.326 → FAIL; curtain wall "_Not Defined": Function Curtain → CANNOT VERIFY; Generic 150 mm and CMU on Mtl. Stud: layers without λ → CANNOT VERIFY). All 12 wall types in this model are Exterior/Curtain, so the interior limit was NOT exercised in Revit.
  Step 5: picked "M_Exterior - CMU on Mtl. Stud" → "Max U 0.49 (Building code CTE · zone C2 · exterior walls)"; run: 34 options, 31 PASS, thinnest passing 70 mm wood fibre, U 0.455, wall 217 mm.
- Small fix after the test (built, not installed): empty tooltip box on the optimise chart / cluster map (ToolTip owned by the element popped up empty) → PlacementTarget, opened by hand only.
- Tooltip fix installed (install.ps1, 0 errors). Not yet looked at in Revit.

## GitHub update aa7a1b4 incorporated (2026-12-03, ~14:10)

User: "update the data according to the github. identify what is updated and that is the only one to be incorporated", then "why only data" (take the whole update).
- ver1 pulled (fast-forward only) 763f630 → aa7a1b4. Changed in that commit, and nothing else:
  - `SpecSynthAI_Backend/assembly_clusters.csv` + `.sqlite`: new table `assembly_projections` (PCA-3, UMAP 2-D/3-D, t-SNE 2-D/3-D for all 4,984 assemblies). Existing cluster columns/values unchanged (0 differences checked).
  - New: `companion_app.py` (Streamlit "Technical Companion": Home, Overview & Provenance, Cluster Map UMAP/t-SNE/PCA, GA/Pareto, Database & Staging explorer; reads the DBs read-only), `compute_projections.py`, `.streamlit/config.toml`, `assets/hero_revit.jpg`.
  - `requirements.txt`: + streamlit, plotly, scikit-learn, umap-learn.
- Team9_AI_Backend\.venv: those packages added with `uv pip` (17 new packages; numpy, pandas, starlette versions unchanged).
- install.ps1 re-run (0 errors): the new files are deployed into the add-in's SpecSynthAI_Backend. No C# change, no ver2 code change.
- New launcher `Team9_AI_Backend\Start-Companion-App.cmd` (local only, 127.0.0.1:8501).
- Tested: backend restarted, /health, /api/clusters, /api/cluster-map (4,984 points) all 200, a query returns results. Companion app: all 5 tabs render, 0 Python exceptions (only Streamlit deprecation warnings about `use_container_width`). NOT re-tested in Revit after this update (the Assistant pane code did not change).

## Cluster map views + Companion panel (2026-12-03, ~14:35)

User: "Switch + panel"; rule: "lets not change the teams app" (companion_app.py untouched).
- Backend (ver2 layer only, AiBackend_ver2\api.py): /api/cluster-map adds `views` {umap, tsne} ([x, y] per point, same order as `points`) read from the team table `assembly_projections`. Existing `points`, `clusters`, `method` checked identical before/after (4,984 points).
- Assistant cluster map: PCA / UMAP / t-SNE switch above the map (PCA default; switch hidden if the backend has no views). UMAP/t-SNE show a note that distances between groups mean little. Axis labels follow the view (PCA label position unchanged). The "Similar walls" card stays PCA.
- New ribbon button AI › Companion → dockable pane "SpecSynth AI.ver2 Companion" (WebView2, compile-time reference only, Revit supplies it — same as ver4). Starts companion_app.py on 127.0.0.1:8501 if not already running (Services/CompanionLauncher.cs), reuses a running one, stops only its own process when Revit closes. View-only; external links open in the browser. Error text + "Try again" / "Open in browser" if it cannot start.
- Built 0 errors, installed. Preview harness: PCA, UMAP, t-SNE shots OK, rest of the flow unchanged. Revit test (14:38, GuestRoom_K1-1): switch PCA → UMAP → t-SNE → PCA works in the Assistant; AI › Companion opened the pane, started the app by itself (~35 s first load) and showed it; clicking a tab inside works. Not tested: closing Revit stops the app (StopOurs), error path when Python is missing.
- Change (user: "we want to open website when clicking companion"): AI › Companion is now a split button. Main click = OpenCompanionWebCommand: opens http://127.0.0.1:8501 in the web browser; if the app is not running it starts it and first shows a local dark "starting…" page (%LOCALAPPDATA%\SpecSynthAI\ver2_companion_starting.html) that switches by itself when ready (tested in headless Edge). Drop-down keeps "Companion in Revit" (the panel, unchanged). Built 0 errors; installed 14:45. Checked: closing Revit stopped the companion it had started (port 8501 free, no streamlit process). Revit test 14:46-14:49: Companion click wrote the starting page, Revit started the app, Edge showed 'SpecSynth.AI - Technical Companion'; drop-down 'Companion in Revit' opened the panel and reused the running app.

## Duplicates removed + README (2026-12-03, ~15:00)

User: "what we have now is the final thing and dont remove the soumiyas web thing / remove duplicates / we need to have a proper repos structure for the readme"; then "ur recommendation".
- GitHub checked: team/main and origin/main still aa7a1b4 (nothing new). origin has an old branch `kaz` (one upload, 2026-11-04: docs, pitch deck, video, demo xlsx; unrelated history) — nothing to take.
- Duplicate scan by file content (md5) across studio\261122. Moved to the Recycle Bin (restorable):
  - share\SpecSynthAI_ver2\ (unzipped copy of share\SpecSynthAI_ver2_2026-12-02.zip; zip checked to contain every file except the 3 *.pdb).
  - uninstalled_addins\SpecSynthAI_Team9_backup_2026-11-26\ (old team add-in DLLs; no .addin manifest in it; source is in ver1).
- Kept on purpose: duplicates inside SpecSynthAI.ver1 (team repo, read-only); ver2's own Optimisation\ and ProductCatalogue\ (installed settings point to them, the optimiser differs from GitHub); the companion app; the small .addin backups in uninstalled_addins (AddInIds).
- share\SpecSynthAI_ver2_2026-12-02.zip is now the only package and is OUTDATED (before today's Assistant / requirements / companion). A new teammate package also needs the AI backend + CTE data set up — not done.
- Added README.md (repo structure, outside dependencies, install, run, ribbon, rules, status) and .gitignore. No folder moved. Build 0 errors.

## New teammate package (2026-12-03, ~15:10)

User: "Yes, make it" (new share package of the final version).
- share\SpecSynthAI_ver2_2026-12-03.zip (7.7 MB, 293 files, no *.pdb), made by the new `make_share_package.ps1`. Old 2026-12-02 zip moved to the Recycle Bin.
- Contents: addin\ (today's build), Optimisation\, AI_Backend\ (team backend from ver1 incl. companion_app.py, team api.py as team_api.py + ver2 api.py layer, same as install.ps1), data\CTE_Dataset\ (parameters / climate_zones / documents CSV + README), installer.
- Installer sources now live in `share_package\` (taken from the old zip and extended, old behaviour kept): also copies the AI backend (runtime index / staging / .venv never overwritten) and the CTE tables, writes CteDatasetPath, removes old-named ThermalEngine*.dll from older installs; new `-SetupAI` (Setup-AI-Assistant.cmd) makes SpecSynthAI_Backend\.venv with uv (fetches Python 3.12) or py -3.12/-3.11 + pip, then installs requirements.txt; `-AddinsDir` for test installs (skips the Revit-open check).
- Sandbox test (temp folder, not the real Revit folder): install OK, settings OK; -SetupAI 62 s here (uv cache; a teammate downloads 2-4 GB); backend from the package on port 8010: /health OK, cluster-map 4,984 points + umap/tsne, query returned 5; companion on 8611 started. Sandbox removed.
- Not tested: a real teammate PC (fresh Windows, no uv cache), install via Install.cmd double-click into Revit, the pip (no-uv) path.

## Published to GitHub (2026-12-03 / pushed after the usage break)

User: "this is the final version and i want to push it to github. so my team mate can pull it as main." Rule changed in CLAUDE.md.
- TKn0312 has read-only access to iaac-maai/research_studio_team_9, so: separate sparse clone (temp folder, core.longpaths) of the fork, branch `ver2-final` from team/main aa7a1b4, commit ba024fa (433 files: SpecSynthAI.ver2/ without bin/obj/caches, data/CTE_Dataset/ 3 CSV + README, one new README section). No team folder changed.
- Local paths written as %USERPROFILE% (3 text files); scan for user name / email / API keys: 0 hits.
- Pushed to TKn0312/research_studio_team_9 branch ver2-final; pull request https://github.com/iaac-maai/research_studio_team_9/pull/5 into main (mergeable, no CI). Teammates get it on main after an admin merges it.
- install.ps1 / make_share_package.ps1 now fall back to ..\SpecSynthAI_Backend (repo layout); install.ps1 fills an EMPTY ResearchProjectRoot. Not yet run from the repo layout.
- SpecSynthAI.ver1 untouched (still a mirror of GitHub).

## CTE tables not found on a teammate's PC (2026-12-05)

After PR #5 a teammate saw "CTE dataset not found" on Building code. The tables ARE in the repo (data/CTE_Dataset/data at the repo root), but the add-in only finds them via CteDatasetPath or by walking up from ResearchProjectRoot, and install.ps1 kept an older non-empty ResearchProjectRoot. Fix: install.ps1 now fills a missing/EMPTY CteDatasetPath with <repo root>\data\CTE_Dataset\data (values already set are never changed). No C# change. Tested on 3 sample settings files (missing / empty / set); not run on the teammate's PC or in Revit.
