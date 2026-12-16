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

## Stage 1: Read again fix, groups, Show in 3D, Fix first (2026-12-09)

User: highlight PASS / FAIL / CANNOT VERIFY walls and isolate the rest; "read project again not working"; see exterior / interior / specific walls as a group ("dont make it look too complex"); connect orientation. Agreed plan: steps 1 (Read again) + 2 (stage-1 pane). Steps 3 (Fix dialog) and 4 (Rules / Results / More as dialogs) are NOT done yet.
- **Read again** (two causes fixed): (a) `QueryModelCheckEventHandler` kept one `_mode`, so a request made before Revit ran the previous one dropped it; requests now wait in a queue and one Execute runs them all in order (`Enqueue`, `RunMode`; errors go to %TEMP%\SpecSynth_ver2_pane.log). Same for every caller (classic Model step, Compare, Optimise). (b) stage-1 links used mouse-UP, which stops arriving in the Revit dock (same finding as the 1·2·3 tabs on 2026-12-05); they now react on press (`OnPress` / `LinkText` / `PressTabs`). Plus a 30 s time-out message and "last read hh:mm".
- **Group switch** All / Exterior / Interior / Selected in Revit (`SpecSynthWorkflowPane.Groups.cs`): tiles, U check by area, Show in 3D, Fix first, wall list, carbon and compass all follow it. "All" keeps the old numbers (mean U over exterior walls). Selected = the walls selected in Revit (handler mode `ReadSelection`).
- **Show in 3D** (handler `QueryModelCheckEventHandler.View3D.cs`, modes `Show3D` / `Clear3D`): makes once and reuses the 3D view "SpecSynth - Compliance 3D", colours the walls teal PASS / red FAIL / amber CANNOT VERIFY / grey no rule (pane colours), isolates them (Revit temporary isolate), opens the view and zooms. Toggles PASS / FAIL / CANNOT VERIFY choose which statuses are shown. "Show everything again" ends the isolate and removes the colours. Only that view changes (one undo-able transaction); not linked to the Compliance Mode heatmap.
- **Fix first**: FAIL / CANNOT VERIFY wall types split by facing direction, ranked by (U − limit) × area in W/K; with an EPW also kWh/yr (× HDD × 24 / 1000) and yearly sun on that side. Labelled a simplified estimate.
- Built 0 errors (14 warnings, none new). Offline harness (scratch `stage1`, preview data, CTE C2): All / Exterior / Interior / Selected render; press tests switch group and toggles; ranking checked by hand (party wall (2.33−0.95)×80 = 110 W/K). Installed with install.ps1.
- **NOT tested in Revit**: Read again in the dock, Show in 3D (view creation, isolate inside a transaction, view switch), Show everything again, Selected in Revit, the queue with the classic steps.

## Fix window, add-insulation, similar walls, "if you swap" (2026-12-09)

- **Fix window** (`UI/Workflow/SpecSynthWorkflowPane.FixDialog.cs`): "Fix this wall" in 1 · Project now opens a separate, modeless window with four steps (① Why, ② Options, ③ Fine-tune, ④ Create). The pane's stage 2 then shows "Bring the Fix window to the front" and "Show it in the pane instead". The old in-pane route still works and has a link "Open this in the Fix window".
  - ② Options has three tabs, each with a method strip (CATALOGUE → CLUSTER → OPTIMISE → REVIT TYPE):
    - **Similar walls (cluster):** places your wall among the v3.1 groups (R = real library groups, W = K-Means clusters, PRELIMINARY), shows a scatter coloured by group, and lists the nearest passing walls, one per system.
    - **Optimised:** a Pareto chart of the catalogue engine (teal, real products) and NSGA-II generic (amber, PRELIMINARY); click a dot to choose it.
    - **Catalogue search:** question, answers, web.
  - ③ Explore live has "Use this as my option".
  - ④ Create shows how to use the new type (select the walls, Type Selector, Read again).
- **Add insulation instead of replacing:** single-layer walls, or walls with no insulation zone, get a virtual "+ New insulation layer". The new type keeps every layer and inserts insulation as a shell layer (`InsertShellLayers`).
- **Backend:** new route `POST /api/similar-walls` (`AiBackend_ver2/similar_walls_ver2.py`); `VER2_LAYER = ver2-constraints-9`. **A backend that is already running must be restarted** to get it (otherwise the tab says to restart).
- **Results:**
  - The mean U tile uses exterior walls, or "all walls" when the model has no exterior wall with a U.
  - New tiles "IF YOU SWAP · PASSES U / MEAN U" predict the result if the placed walls of each source type used the newest created type. SpecSynth still never swaps walls.
- **Tested offline only** (WPF harness, test backend on port 8011): all four steps, the three tabs, the pane pointer, and the Results tiles.
- **NOT tested in Revit:**
  - the window owner and focus next to Revit
  - Create wall type with an inserted shell layer (the `SetNumberOfShellLayers` path)
  - "Select the walls" from step ④
  - the 3D view from stage 1

### Check run (2026-12-09, afternoon)

- **Build:** 0 errors. The warnings are the old MSB3277 reference-version notes.
- **Backend** (installed copy, tested on port 8011): all 14 routes answer.
  - `/api/similar-walls` handles no U, U = 0, bad JSON and an empty body.
  - A thickness ≤ 0 now gets a clear 400 error (fixed in `similar_walls_ver2.py`).
  - The audit regression suite passes once its product count is updated: it expects 255 products, the catalogue now has 293 (stale before today; the test file was left unchanged).
- **Offline harnesses:** stage 1 and the Fix window both run without errors.
- **Tested in Revit** (Villa62, real mouse input):
  - Read again works (shows "Reading the walls…", then a new "last read" time).
  - The groups work: Exterior shows 71 walls.
  - Show in 3D works: it creates the view and isolates the walls; the FAIL-only filter shows the 12 failing walls in red; "Show everything again" clears it.
  - Fix this wall opens the Fix window and reads the wall.
  - Removing and re-adding the insulation layer works.
  - Optimised shows the Pareto chart; choosing an option, ③ +10 mm, ④ and "See the results" all work.
  - The pane's stage 2 points to the open window.
- **Test artifact, not a bug:** clicks on the right half of the Fix window failed in automated tests. The Claude app's invisible "streaming message" overlay covered that part of the screen (found with UI Automation). Moving the window left fixed it.
- **Fixed afterwards** (needs an install while Revit is closed): when the user changes the thickness in ③ / ④, the evidence (on screen and in the new type's evidence parameter) now says "thickness changed by the user from X mm to Y mm". Before, it kept citing the catalogue variant's thickness.
- **Still NOT tested in Revit:**
  - "Create wall type" with the inserted shell layer
  - "Select the walls" in step ④
  - the "If you swap" tiles with a real created type
  - Similar walls against the restarted backend

### Create wall type tested in Revit (2026-12-09, 16:06, user approved one test type)

- **Created in Villa62:** "WA_Int_Hollow-Block_150 · URSA PUREONE Pure Floc KD (blown glass wool) 70 mm".
  - The confirmation text was right.
  - Layers: CMU_Hollow 150 mm stays the core, and the new 70 mm "SpecSynth · URSA…" layer (Thermal/Air) is on the interior side. Width 0.2200 m.
  - Revit's own U for the type: 0.0754 BTU/h·ft²·°F ≈ 0.43 W/m²K. SpecSynth predicted 0.399; Revit uses its own surface values and thermal assets, and it also differs for the original type.
- **Select the walls** (step ④) selects the 10 walls.
- **Results:** shows the type and the "If you swap" tiles (passes U 0 % → 2 %, mean U 2.268 → 0.543 predicted).
- **Fixed after the test** (built, NOT yet installed or re-tested in Revit):
  1. `InsertShellLayers`: `SetLayers` cleared the type's **Structural Material** (it went blank). The index is now kept, shifted by the inserted layers when the layer goes on the exterior.
  2. Results now refreshes right after a type is created, even when 3 · Results is already on screen.
- **The test type created before these fixes has a blank Structural Material.** Delete it, or undo it in Revit, before re-testing.

### Assistant look changes (2026-12-09, evening, user's list; looks only, no behaviour changed)

- **Text 10 % larger, in proportion:** the whole pane and the Fix window are scaled by `UiScale = 1.1` (`SpecSynthWorkflowPane.cs`). The Fix window opens 590 px wide (was 540).
- **Title bar** (`SpecSynthTheme.CreateBrandHeader`, which `AiAssistantPane` also uses): "SpecSynth.AI" is bold 17 (was semibold 15), the module badge is bold 10.5, and the subtitle is white (was muted grey). The name and badge now wrap in a narrow pane instead of being cut off.
- **Live badge:** the whole badge is filled: green `#1FA36B` when live, red `#FF5A6E` when offline, with bold white text. While it checks or starts, it stays neutral grey. The text and the click behaviour are unchanged (`SetLiveBadge`).
- **No more ovals:** status pills, chips, the "See it in 3D" PASS / FAIL / CANNOT VERIFY toggles, the Model-check filter chips and the live badge now use 4 px rounded corners. Real circles (step dots, colour dots, the send button) are unchanged.
- **Stage tabs 1 · 2 · 3:** labels are centred horizontally and vertically, with even padding.
- **Stage 1 heading:** "Your project: Villa62" (Revit document title, with any ".rvt" removed), shown once the walls have been read. The grey title line above the WALLS tile was removed. The classic Project step is unchanged.
- **Checked:** build 0 errors. An offline render harness (scratchpad `look`, pane width 440 = the Revit dock) covered stage 1 with live and offline badges, all 4 Fix window steps, and Results.
- **NOT yet checked in Revit:** see the install line below.
- **Installed** with install.ps1 on 2026-12-09 at 16:40, with Revit closed (0 errors). This install also includes the two earlier fixes: Structural Material kept in `InsertShellLayers`, and Results refreshing after a type is created. **None of these has been checked in Revit yet.**
- **Follow-up (user):** the ticked "See it in 3D" toggles (✓ PASS / ✓ FAIL / ✓ CANNOT VERIFY) now have white text (was black; `Toggle` in `.Groups.cs`). Built with 0 errors and checked in the offline render. Not installed yet, because Revit was open.
- **Inspect Element (user, 2026-12-09):** it no longer goes straight into Revit's pick mode, which greys out the ribbon and looked broken. If a wall is already selected, it inspects that wall at once. Otherwise a "Select an element" dialog opens, with a **"Pick a wall now"** button that keeps the old pick route, and Close. Before this change it was checked in Revit: the window opens, and on WF_Int_IPL-001_40 and BS_IWDB-001_100 it says "No insulation layers" because it only reads layers with the Insulation function. The change builds with 0 errors but is **not yet installed or tested in Revit**. Wall Performance is unchanged and still picks right away.

## One pane, organised (2026-12-09)

User: "we need only 1 final pane which has all the features in an organised and clean manner" / "try to organise the layout and ui".

- **Rules once:** one RULES line under the 1 · 2 · 3 tabs, shared by every stage. "change ▾" opens the full Requirements card at the top of the page on screen. Stage pages no longer repeat the card. The separate Fix window still shows it, because it has no tabs.
- **One legend:** teal PASS, red FAIL, amber CANNOT VERIFY, grey no rule, under the U-value bar. "Colour walls in view" now uses the same brand colours; it used green / red / blue before (`QueryModelCheckEventHandler.RunColour`).
- **1 · Project:** foldable sections: See it in the model (3D card + "colour the active view"), Fix first, Wall types, Carbon · facing · climate (closed at first), More tools (closed at first).
- **2 · Fix a wall:** "Fix this wall" now opens the four steps (① Why ② Options ③ Fine-tune ④ Create) inside the pane, with Back / Next. "Open in a separate window" (the earlier Fix window) and "Show all on one page" (the earlier stage 2) are kept as links. Both routes use the same cards (`AddFixStepCards`).
- **3 · Results:** export buttons (Thermal schedule · Excel, Project walls · JSON).
- **More tools:** every ribbon tool, started from the pane through `UIApplication.PostCommand` (new `QueryModelCheckEventHandler.Tools.cs`, id `CustomCtrl_%CustomCtrl_%SpecSynth.AI%Panel%Button`), plus Companion, the classic 6-step view and advanced optimiser settings. The ribbon is unchanged.
- New file `UI/Workflow/SpecSynthWorkflowPane.OnePane.cs`. Team files unchanged.
- **Checked:** build 0 errors. Offline render harness at dock width: all three stages, rules open / close, folding, the four steps, one-page mode, the separate window and the classic view; press tests all changed the right state. Installed with install.ps1.
- **NOT tested in Revit:** the PostCommand ids (More tools, export buttons) are only checked in Revit; if one is wrong, the pane says so and points to the ribbon. Not changed: the Compliance pane legend (may still show blue for CANNOT VERIFY), the classic 6-step pages (they still show the Requirements card on each page).
- **Revit test (19:36–19:37, Villa62):** in the pane: ② Options › Optimised tab, choosing an option ("Chosen: 40 mm URSA PUREONE…"), ④ Create (wall type not created), 1 · Project tab, rules "change ▾" / Done, the folds, MORE TOOLS. More tools › Performance dashboard and › Material importer started their ribbon commands, so the PostCommand ids work. Not clicked in Revit: Create wall type, the export buttons, Inspect / Wall performance (pick tools), Compliance mode. An invisible Claude app window covered the right of the screen during the test; Revit was moved left and maximised again afterwards (test artefact, not a SpecSynth bug).

## Follow-up fixes after the Revit test (2026-12-09, user: "fix these as well")

- **AI backend:** the running backend was ver2's own but the old layer (`ver2-constraints-8`). Stopped it and started the installed one (`ver2-constraints-9`). Similar walls then worked in Revit (WS_Ext_Con_260: groups, scatter, real and computed walls).
- **Similar walls after a failure:** the pane kept the error for that wall and never asked again; the old retry could also loop while the backend was off. Now opening the Similar walls tab, or the new "Try again" link, asks the backend again (`RetrySimilar`, FixDialog.cs). No automatic loop.
- **Colours, one set everywhere:** Compliance mode (`ApplyComplianceHeatmapCommand`, `ComplianceModePane` legend and counts) now uses teal PASS #2EC4B6, red FAIL #FF5A6E, amber CANNOT VERIFY #FFB547, brand blue #4361EE for the legacy WARNING (was green / red / amber / blue). The classic Model step tooltip says the same.
- **Project walls export message:** "Best Performing Assembly" is now "Lowest U-value wall type (not a PASS / FAIL result)". The JSON file's fields are unchanged.
- **Revit test of the remaining tools from More tools (19:41–19:42):** Compliance mode on → off (481 walls coloured, then restored), Wall performance (pick → report), Inspect element (new dialog → pick → inspection window), Thermal schedule ("no insulation layers": Villa62 has no layer with the Insulation function, a model data issue), Project walls JSON (written to Documents). All started from the pane.
- Built 0 errors; offline harness re-run OK. Installed with install.ps1 (19:45). NOT yet tested in Revit after the install.
- Not changed: `Team9_AI_Backend\Start-AI-Backend.cmd` still starts the Team9 backend (it is shared with ver1); ver2's pane starts its own backend from the live badge.
- **Re-install (2026-12-11):** install.ps1 ran again with Revit closed (0 errors). The installed DLL contains the white toggle text and the "Select an element" step for Inspect Element. Another session's Revit test (2026-12-09, 19:41) covered Inspect element's dialog → pick → window. **Not yet tested in Revit:** an already-selected wall going straight to the window, and the white ✓ PASS / FAIL / CANNOT VERIFY text.
- **Tested in Revit (2026-12-11, 11:15, Villa62, after the re-install):**
  - Nothing selected → Inspect Element shows the "Select an element" message (Pick a wall now / Close). Close returns to a normal ribbon.
  - Wall WF_Int_IPPL-001_30 selected first → the Insulation Inspection window opens at once, with no pick mode ("No insulation layers", as expected for this type).
  - The ticked ✓ PASS / ✓ FAIL / ✓ CANNOT VERIFY buttons show white text.
  - Not re-tested today: the "Pick a wall now" route (the other session tested it on 2026-12-09).

## Stage 1 "1 · Project": rules card and heading (2026-12-11, user request)

- **Rules card (workflow pane only; `RequirementsCard`, `SpecSynthWorkflowPane.Requirements.cs`):** no "REQUIREMENTS FROM" label; the switch shows only "Project requirement" (was "Project") and "Building code" ("My question" removed). If the saved choice was "My question", the pane switches it to Project requirement and saves that (when stage 1 or the card is shown, so the RULES line and the checks follow). The classic 6-step view keeps the old card with all three sources (old route kept).
- **Limit rows (`LimitRow(…, large: true)`):** "Exterior walls / Interior walls" 15 pt, the value `U ≤ 0.3` 20 pt bold, unit 13 pt. The file path ("saved in C:\…\project_requirements.json") is no longer shown under a project requirement; the requirement ID and description stay, and the full evidence (path included) is in the tooltip. The Building code rows keep their "PDF ↗" evidence link. Evidence strings themselves are unchanged (checks and tooltips use them).
- **"Edit project requirements":** now a primary button ("✎ Edit project requirements", 13 pt) that opens the same `RequirementsDialog`. The classic view keeps the small link.
- **Heading (`RenderProjectStage`, Stages.cs):** "Your project: " in plain ink (black in the light theme, near-white in the dark theme), the model name brand blue #4361EE, bold, italic. The name follows the model active in Revit: new `Services\ActiveModel.cs`, set from `UIControlledApplication.ViewActivated` in `App.cs`; the pane repaints stage 1 when it changes. If the walls on screen were read from another model, an amber note says "The walls below are from X. Press Read again to check Y." (no automatic re-read).
- Checked: `dotnet build` 0 errors (built to a scratch folder, not installed). Offline render of the real `RequirementsCard` (Project requirement source) looks as asked. **Not tested in Revit:** the heading, the live name on switching models, the button opening the dialog inside the Revit dock, and the Building code card (the offline harness has no CTE settings). Installed with install.ps1 (2026-12-11, Revit closed, 0 errors); still to be tested in Revit.
- **Rules box, Close inside it (2026-12-11, user: "Integrate Close in this box, and remove the RULES tab"):** the RULES line under the 1 · 2 · 3 tabs is hidden (`PaintRulesLine`, OnePane.cs; code kept). The box at the top of each stage (`AddRulesCard`) is always there: closed it is one line "Rules: Project requirements · Change ▾", open it shows the Requirements card with "Close ▴" in its own header (the "Done ▴" link at the bottom is gone). Stages 2 and 3 get the same box. The Fix window's own rules expander (`RulesBar`) is unchanged. Build 0 errors; offline render of the box open and closed OK. Not yet tested in Revit.
- **Simpler rules box (2026-12-11, user: "omit another grey box"):** inside the stage rules box the Requirements card has no grey panel of its own (`RequirementsCard(compact, bare: true)`); the Project requirement / Building code switch keeps its box. Classic view, Optimise and the Fix window still get the panel (default `bare: false`). Build 0 errors, offline render OK, not yet tested in Revit.
- **Background Light / Dark switch (2026-12-11, user: "enlarge … easier to understand which mode"):** `CreateThemeSwitch` (SpecSynthTheme.TeamPanes.cs, only caller the Workflow pane header) is now "Background" + a two-button pill, 12 pt; the chosen look is filled brand blue with white bold text and a ✓, the other is plain. Clicking a button picks that look (was: click the text to flip). Saved choice, "restart Revit to apply" note and the restart rule are unchanged. Build 0 errors, offline render OK, not yet tested in Revit.
- **Installed (2026-12-11, 18:23, Revit closed, 0 errors):** the rules box (Close inside, no inner grey box) and the Light / Dark switch. Not yet tested in Revit.
- **Edit button and title (2026-12-11, user):** "Edit project requirements" is now an outline button (brand-blue border and text, no fill, light blue tint on hover, 11 pt like the switch), so it no longer looks like the selected tab; it opens on press (OnPress). The rules box title drops "Rules: " and shows just "Project requirements" (or the building code line). Build 0 errors, offline render OK, not yet tested in Revit.
- **Light / Dark switch, smaller (2026-12-11, user):** text 10 pt like the "live" badge in the title bar (was 12), no ✓ (the blue fill shows the choice), slightly smaller padding. Build 0 errors, offline render OK, not yet tested in Revit.
- **Installed (2026-12-11, 18:32, Revit closed, 0 errors):** outline Edit button, "Project requirements" title without "Rules:", 10 pt Light / Dark switch without ✓. Not yet tested in Revit.
- **"Read again" merged into "Show in 3D" (2026-12-11, user chose option A):** checked first: Show in 3D used the last reading (it never read the model), so removing Read again alone would have lost up-to-date colours/numbers after model changes, retry after a failed read and re-reading after a model switch. Now:
  - **Show in 3D** reads the model first, then opens the 3D view from that fresh reading (`ReadThenShow3D`, Groups.cs; `ReadProject(then)` in Project.cs runs `then` only after a successful read that did not time out). The button says "Reading the walls…" and is disabled while reading.
  - **Stage 1** no longer shows "Read again" once the walls are read. "Read my project ›" stays while nothing is read, and "Try reading again ›" appears after a failed or timed-out read.
  - **Model switch:** when another model becomes active (ViewActivated → `ActiveModel`), the pane reads it at once (`OnActiveModelChanged`, Stages.cs).
  - Each new reading clears the old "Selected … wall(s)" message. Texts that said "Read again" now name Show in 3D / "Read the project again" (stage 3 keeps its own button; the classic Project step keeps its "Read again ›" button).
  - Lost on purpose (option A): refreshing the numbers without switching to the 3D view (except via stage 3's "Read the project again").
  - Build 0 errors. **Not tested in Revit** (needs Revit): Show in 3D after a wall swap, model switching, failed-read retry.
- **Installed (2026-12-11, 18:58, Revit closed, 0 errors):** option A (Show in 3D reads first, no Read again in stage 1, re-read on model switch). Not yet tested in Revit.
- **"See in the model" box (2026-12-11, user: "make the attached as one tab 'See in the model', similar to 'Project requirements'"):** in stage 1, last read, the All / Exterior / Interior / Selected switch, the four tiles, the U-value bar with its legend, the PASS / FAIL / CANNOT VERIFY ticks, Show in 3D and "colour the walls in the active view" are now one box with the rules box's look (blue border, title, "Close ▴" / "Open ▾"). New helper `TitledBox` (OnePane.cs); flag `_modelOpen` (open by default). The box opens by itself while reading, before the first reading and after a failed read, so those messages are never hidden. The old "SEE IT IN THE MODEL" fold is gone and Show in 3D has no grey card of its own (`Show3DCard` returns the bare panel; its only caller is stage 1). FIX FIRST, WALL TYPES, CARBON and MORE TOOLS stay below as folds.
- **Line endings:** shell (sed) edits today turned `SpecSynthWorkflowPane.Stages.cs` from CRLF into LF; it is CRLF again (1231/1231, no `\r\r`). `Groups.cs`, `FixDialog.cs` and `Project.cs` are consistent LF (their original ending is unknown; the compiler does not mind). Future scripted edits should use PowerShell or the Edit tool, not Git Bash sed.
- Build 0 errors. Not rendered offline (stage 1 needs a model reading). Not tested in Revit.
- **Installed (2026-12-11, 19:05, Revit closed, 0 errors):** the "See in the model" box. Not yet tested in Revit.
- **"See in the model" order and status boxes (2026-12-11, user):**
  - Show in 3D is the first line of the box, with "last read HH:mm" and "Show everything again" next to it (`Show3DRow`, Groups.cs). "Read my project ›" / "Try reading again ›" appear only before the first reading or after a failed one.
  - The ✓ PASS / ✓ FAIL / ✓ CANNOT VERIFY ticks and the ● dot legend are gone. One row of boxes under the U-value bar remains (`StageStatusBar`): filled colour, white bold text, "PASS 0 m² · 0%" etc. The boxes also choose Show in 3D's walls: click one to leave it out (then outline only, text in its colour), click again to bring it back. Grey "no rule" walls go into the 3D view only when all three are in, as before. The explanation is under the boxes (`Show3DNote`).
  - The classic Project step keeps the old `StatusBar` with outline pills; `StatusLegend` and `Toggle` are no longer used by stage 1.
  - Build 0 errors. Offline render of the boxes (all three states) OK; the Show in 3D row needs RevitAPIUI and could not be rendered offline. Not tested in Revit.
- **Installed (2026-12-11, 19:13, Revit closed, 0 errors):** Show in 3D first with last read, filled status boxes as the 3D filter. Not yet tested in Revit.
- **Show in 3D: All / Exterior / Interior (2026-12-11, user: "it shows exterior walls"):** tested in Revit first (Villa62, 19:14–19:18): the groups were already right (All 481 walls, Exterior 71, Interior 409), but every group looked like the whole building because (1) Villa62's façades are two wall types, an outer leaf with Function = Exterior and an inner lining with Function = Interior, and (2) almost all walls are CANNOT VERIFY (amber) and all other walls were hidden. Change in `RunShow3D` (QueryModelCheckEventHandler.View3D.cs): the chosen walls are coloured as before; every other wall stays in the view as light see-through grey (halftone, 75 % transparent, #D5D8DF); non-wall elements stay hidden. The message now says "N wall(s) in colour … The other M wall(s) in light grey." The pane note says the same and, for Exterior / Interior, that the split comes from each wall type's Function. "Show everything again" already clears every wall's override. Build 0 errors; not installed yet (Revit open), so the new look is not tested in Revit.
- **Tested in Revit (2026-12-11, 19:23, Villa62, after the 19:19 install):** Exterior → "71 wall(s) in colour … The other 410 wall(s) in light grey" (outer leaves amber, inner walls faint grey); Interior → "409 wall(s) in colour: 0 PASS · 12 FAIL · 397 CANNOT VERIFY. The other 72 wall(s) in light grey" (red FAIL walls visible); All → "481 wall(s) in colour … 1 no rule (grey)". Interior still shows the building outline because Villa62's façade inner linings are typed Function = Interior (model data). Pane left on All. Not re-tested: Selected in Revit, Show everything again with the grey walls.

### Stage 1: group switch updates the 3D view at once (2026-12-11)
- User: clicking All / Exterior / Interior should show those walls without clicking Show in 3D each time.
- `PickGroup` (Groups.cs) now calls new `ShowGroupIn3D()`: uses the last reading (fast); with no reading yet it reads first; does nothing without rules or while reading. Selected reads the Revit selection, then shows it (`ReadSelectionIntoGroup(showAfter:true)`; the "Use the walls selected…" link is unchanged).
- Show in 3D button kept: it reads the model again, then shows. Note text under the bar mentions the new behaviour.
- Build 0 errors; Groups.cs LF, no \r\r\n. Installed after Revit closed.
- **Tested in Revit (19:32, Villa62), group click only, no Show in 3D:** Exterior → 3D view opened, 71 walls in colour, 410 grey: PASS. Interior → 409 in colour (12 FAIL red), 72 grey: PASS. All → 481 in colour: PASS. Pane left on All. Not tested: Selected (reads the Revit selection, then shows).

### Stage 1: Show in 3D shows only the chosen group (2026-12-11, later)
- User (screenshots): Exterior still showed interior walls in grey; Interior still showed exterior walls. "I only want to see exterior / interior walls".
- View3D.cs: new `ShowOtherWallsGrey` (default false). The grey see-through context is off: only the chosen walls are isolated; everything else is hidden. Set it true to bring the grey context back (code kept).
- Message and pane note updated. Build 0 errors; both files LF, no \r\r\n. Installed (Revit was closed).
- Model note: in Villa62 each façade has an outer leaf (Function = Exterior) and an inner lining (Function = Interior), so Interior still traces the building outline with the linings.
- **Tested in Revit (19:42, Villa62):** Exterior → only the 71 exterior walls visible, nothing else: PASS. Interior → only the 409 interior walls visible (exterior leaves hidden; the façade inner linings typed Interior still trace the outline): PASS. All → 481 walls: PASS. Pane left on All. Not tested: Selected. Note: Revit was briefly 'not responding' right after start-up; clicks worked once it settled.

## Villa62 model: façade linings moved to Exterior (2026-12-11, model data only, no code change)

Why: Stage 1 "Interior" still traced the building outline. The add-in groups walls by each wall type's Function, and Villa62 models façade linings and finishes as separate walls typed Interior.

Changed in Revit through the UI (not saved by me; the user saves or undoes):
- `WF_Int_IPPL-001_30` (32 walls, all on the façade): Function set to Exterior.
- `BS_IWDB-001_100` (66 walls, board lining around the two curved wings): Function set to Exterior.
- `WF_Int_IPNT-001_30` (paint, 205 walls, used both inside and on the façade): split. New type `WF_Ext_IPNT-001_30` (copy, Function = Exterior). The 48 walls on the long left/right façade edges were switched to it; the other 157 keep the old type.

Result (Show in 3D, read 22:16): Exterior 71 → 217 walls, Interior 409 → 263 walls. Undo history checked: only type changes, no wall moved.
Left as Interior: a few façade-side tile pieces (`WF_Int_ICT-001_30`) and short finish pieces at the curved ends.

## 1 · Project: "Check compliance" button (2026-12-11)

- `Show in 3D ›` renamed **Check compliance ›** (same action: reads the walls again, then opens the coloured 3D view).
- "last read HH:mm" moved from beside the button to under it (`Show3DRow` is now a 2×2 Grid).
- "Show everything again" renamed **Show all** (same action, `Clear3D`).
- Texts that named the button updated: the note under the status boxes, the box tooltips ("In the 3D view"), the "walls are from another model" note, the box-open tooltip, the Fix dialog step 3.
- Build: 0 errors. Line endings checked (no `\r\r\n`). Not yet seen in Revit: needs `install.ps1` with Revit closed.

## 1 · Project: Apple-style pill buttons with hover colour (2026-12-11)

- New helper `SpecSynthTheme.CreatePillButton(text, filled)` in `UI\SpecSynthTheme.TeamPanes.cs` (fully rounded; existing button helpers and the global Button style unchanged).
- **Check compliance** = filled blue pill (no "›"); hover turns it lighter blue (#7D8CFF) with a white edge.
- **Show all** = outline pill (blue border, light-blue text), was a text link; hover fills it solid blue with white text. Same action (`Clear3D`).
- Build: 0 errors, line endings checked. Not installed / not seen in Revit: Revit was open.
- Later the same day (user: "omit this comments"): the long note under the PASS / FAIL boxes ("Check compliance opens the view…") is no longer shown. Only the short "Choose the rules above first" hint remains, shown when no rules are chosen. `Show3DNote` kept unchanged.
- Later (user): shape back to a rectangle with rounded corners (CornerRadius 8). **Show all**: white background, blue border and blue text; hover → blue background, white text. Check compliance unchanged (blue, lighter on hover). Build 0 errors; not installed (Revit open).
- Fix (user: hover text of Show all was invisible, blue on blue): the trigger set the Button's own Foreground, which loses to the colour set directly on the Button. Hover and disabled now set `TextElement.Foreground` on the named ContentPresenter "c" → white text on hover. Build 0 errors.

## 1 · Project: "All" colours the active view (2026-12-11)

- User: "when All is selected, show the model in active view, the same as 'Or colour the walls in the active view instead'".
- `ShowGroupIn3D` and `ReadThenShow3D` (Check compliance): with group **All** they call the new `ColourAllInActiveView` = `RequestClear3D` (ends the compliance 3D view's isolate + colours, same as Show all) then `ColourWallsInView` (the existing link's action) on the active view. Exterior / Interior / Selected still use the isolated compliance 3D view. The PASS / FAIL / CV boxes do not filter the All colouring (the link never did).
- Build 0 errors, installed. Not seen in Revit yet.
- Later (user, screenshot of the {3D} view: "show this active view when All is selected"): All now opens Revit's own default 3D view ("{3D}", or "{3D - user}" in a workshared model) and colours the walls there. New `QueryModelCheckEventHandler.RequestColourInDefault3D`; `RunColour` switches `uiDoc.ActiveView` to that view first. If the model has no {3D} view, the active view is coloured (as before). The link "Or colour the walls in the active view instead" is unchanged (still the active view). Known: a second colouring while one is still shown gives "A heatmap is already shown. Reset it first" (existing rule of the colour route). Build 0 errors; not installed (Revit open).
- Later (user: "remove the attached"): the link "Or colour the walls in the active view instead" is removed from the See in the model box. `ColourWallsInView` stays (All uses it). To colour a plan or section, the Compliance Mode tools in the ribbon remain. Build 0 errors; not installed (Revit open).
- Later (user: "remove this" for "263 wall(s) in colour: … Only this view's graphics changed."): new `QuietIfDone` in Groups.cs hides the success line after Show3D and after the All colouring ("Coloured N walls…"). Problem messages (failed, no walls in view, heatmap already shown, open a project) still show. Build 0 errors; not installed (Revit open).

## CANNOT VERIFY colour: amber → grey #9A9498 (2026-12-11)

- User: "change the colour for CANNOT VERIFY to Aesthetic Gray #9A9498".
- New `SpecSynthTheme.CannotVerify` / `CannotVerifyColor` / `CannotVerifyBg` (#211F21) / `CannotVerifyBorder` (#47434A), with light-theme shades in the light palette. `Amber` itself is unchanged: warning notes and other amber uses (insulation, "partly verified", backend box, `CvText` in the AI pane) stay amber.
- Switched to grey: status badges (`CreateStatusPill`), the PASS / FAIL / CANNOT VERIFY boxes and bars (Groups, OnePane, Project, Stages ×2), QueryModelCheckPanel (bar, count, row colour), the Model step badge, the Revit wall colours (compliance 3D view, the All / active-view colouring, the Compliance Mode heatmap "Information") and the Compliance Mode pane legend / counts.
- Note: the 3D view's "no rule" grey is #9A9FAE, very close to the new CANNOT VERIFY grey.
- Line endings: Git Bash `sed -i` had turned 4 CRLF files into LF; restored to CRLF (Stages, QueryModelCheckEventHandler, ApplyComplianceHeatmapCommand, ComplianceModePane). OnePane, Project, QueryModelCheckPanel, SpecSynthWorkflowPane.cs and View3D are LF now (original ending not known; consistent, no `\r\r\n`). Build 0 errors; not installed (Revit open).
- Later (user: "use the colour JPMA J19-70C for CANNOT VERIFY"): CANNOT VERIFY is now **#B8A898** (beige; ≈ Munsell 10YR 7/2), badge background #23201C, border #4D463D; light theme #7A6D5E / #F1EDE7 / #CBBFAF. Source: JPMA gives no official RGB; #B8A898 is MyPerfectColor's value for "Japan A19-70C" (same colour code 19-70C, earlier edition letter): https://www.myperfectcolor.com/paint/82643-japan-a19-70c — CANNOT VERIFY against a physical JPMA chip. Replaced with PowerShell (line endings kept). The "no rule" grey #9A9FAE is now distinguishable (cool grey vs warm beige). Build 0 errors; not installed (Revit open).

## 2026-12-11 · "All" shows the whole model in 'SpecSynth - Compliance 3D'

User: "this model should be shown in the 'SpecSynth - compliance 3D', under All."

- Picking **All** (or Check compliance with All) now opens SpecSynth's own view 'SpecSynth - Compliance 3D', like Exterior / Interior / Selected, but **nothing is isolated**: floors, roofs, windows etc. stay visible and every wall gets its PASS / FAIL / CANNOT VERIFY colour.
- Code: `QueryModelCheckEventHandler.RequestShow3D(map, done, wholeModel)` (new overload; the old 2-argument call = `wholeModel: false`, unchanged). `SpecSynthWorkflowPane.Show3D` passes `wholeModel: _group == GroupAll`.
- All no longer goes to Revit's {3D} view. `ColourAllInActiveView` and `RequestColourInDefault3D` are kept but not called.
- Show all still ends the colours in that view, and because this route does not use the Compliance Mode heatmap, a second click on All no longer gives "A heatmap is already shown".
- Build: 0 errors. Not tested in Revit.
## 2026-12-11 · "Fix first" and "Wall types · why · fix" moved to 2 · Fix a wall

User (screenshot of the two folds in 1 · Project): "move attached items to '2. Fix a wall'".

- 1 · Project no longer shows the folds **FIX FIRST · FACING DIRECTION AND HEAT LOSS** and **WALL TYPES · WHY · FIX (n)**. The See in the model box and CARBON · FACING · CLIMATE are unchanged.
- 2 · Fix a wall shows both folds at the end (above MORE TOOLS) in every state: no wall chosen yet (under "Pick a wall in Revit" and the FAILING WALL TYPES chips, which stay), the four steps, "Show all on one page", and the "Fix window is open" pointer. New `FixWallLists` in Stages.cs. It uses the same cards (`FixFirstCard`, `StageTypeRow`), the same ranking and rules, the same fold keys (open/closed is remembered as before), and the group chosen in 1 · Project. When the group isn't All, a note says which group is shown.
- If the walls aren't read yet, the fold says so and offers "Read my project ›" (same `ReadProject`). After a read, stage 2 now refreshes (`ReadProject` → `RefreshStage(Stage.Fix)`, which does nothing when another stage is shown).
- "Show in model" in both lists now reports in stage 2 too (new `FixListSaid`, which also still sets the stage 1 message). "Show all n / top 5 only" refreshes the stage that is on screen (was always stage 1).
- "Fix this wall ›" is unchanged (`FixType`: reads the wall and opens its four steps).
- Build: 0 errors. Line endings kept (Stages.cs CRLF; Groups, Project, FixDialog LF; no `\r\r`). Installed. Not tested in Revit.

## 2026-12-11 · Requirements box above the 1 · 2 · 3 tabs

User: "move [Building code CTE · zone C2 · Change] to above 1 · Project, 2 · Fix a wall, 3 · Results, so it will appear always. We do not need it under every tab."

- The rules box (summary + Change ▾ / Close ▴) now sits once, above the tab strip, and stays the same on every tab. The pages no longer add their own copy.
- Open, the full requirements card scrolls inside the box (max 460 px high), so the tabs and the page stay on screen.
- Code (`SpecSynthWorkflowPane.OnePane.cs`): new `RulesBox()` builds the box; `PaintRulesLine()` puts it in `_rulesLine`; `AddRulesCard()` does nothing while `RulesAboveTabs` is true (set it to false for the earlier per-page layout). `SpecSynthWorkflowPane.Stages.cs` `BuildStageChrome` docks `_rulesLine` before `_stageBar`. The classic view is unchanged (the box is hidden there, as before).
- Build: 0 errors. Not tested in Revit.
## 2026-12-11 · Rules box title "Project requirement/Building code"

User: "Change the title to be 'Project requirement/Building code'".

- The box above the tabs now has the fixed title **Project requirement/Building code**. The rules in use (for example "Building code CTE · zone C2") are a small grey second line under it (amber when something is missing), so the choice stays visible.
- Code: `RulesBox()` in `SpecSynthWorkflowPane.OnePane.cs`. Build: 0 errors. Not tested in Revit.
## 2026-12-11 · No repeated "Project requirements" line

User: "Project requirement is repeated twice. remove the smaller one, and keep the bold text one".

- The small grey line under **Project requirement/Building code** is left out when it only says "Project requirements". It still shows for a building code choice (e.g. "Building code CTE · zone C2") and, in amber, when rules are missing.
- Code: `RulesBox()` in `SpecSynthWorkflowPane.OnePane.cs`. Build: 0 errors. Not tested in Revit.
## 2026-12-11 · Bold tab labels

User: "change to bold text" (screenshot of the 1 · Project / 2 · Fix a wall / 3 · Results strip).

- All three tab labels are now bold, picked or not (before: the picked one SemiBold, the others normal). Colours unchanged.
- Code: `StageTabs()` in `SpecSynthWorkflowPane.Stages.cs`. Build: 0 errors. Not tested in Revit.- Later (user, screenshot of stage 2 showing only "Click a wall in the model (Esc cancels)." and MORE TOOLS: "i do not see them. move them above MORE TOOLS"): the "picking a wall / reading the wall" state of stage 2 returned early without the lists. `FixWallLists` now runs there too, so both lists are above MORE TOOLS in every stage 2 state. Build 0 errors. Not tested in Revit.

## 2026-12-12 · Only "Project requirement/Building code" in the rules box

User: "just keep 'Project requirement/Building code' only. no other text underneath it".

- The small second line is now off in every case (also for a building code choice or a missing-rules warning). Missing rules still show as the box's amber border; hovering the title shows the rules in use as a tooltip.
- Code: `RulesBox()` and the new switch `ShowRulesSubLine = false` in `SpecSynthWorkflowPane.OnePane.cs` (true brings the line back). Build: 0 errors. Not tested in Revit.
## 2026-12-12 · No "Your project" heading; folder-style tabs

User: "Remove 'Your project: Villa62'. Make the tab design similar to the attached" (picture of folder tabs "All · Mentions · System").

- 1 · Project no longer shows the "Your project: <name>" heading (switch `ShowProjectHeading = false` in `SpecSynthWorkflowPane.Stages.cs`). The amber note "The walls below are from … Check compliance reads …" still shows when the read model and the active model differ.
- The 1 · 2 · 3 tab strip (`StageTabs()`): grey strip (`Raised`) with rounded top corners and a white base line; the picked tab is a white tab (`PanelFlat`) with rounded top corners and a short dark line under its bold label; the other tabs sit on the strip (slightly faded) and light up on hover. Before: a blue pill on a bordered strip. Click behaviour (switch on mouse-down) unchanged.
- Build: 0 errors. Not tested in Revit; the dark theme look is not checked.
## 2026-12-12 · No "Fix a wall" heading in stage 2

User (screenshot of the heading "Fix a *wall*"): "remove this".

- The heading is gone from the pane's 2 · Fix a wall (`RenderFixStage` in Stages.cs, and the "Fix window is open" pointer in FixDialog.cs). The tab button "2 · Fix a wall" names the stage. The separate Fix window keeps its own heading (it has no tab strip).
- Build 0 errors. Line endings kept. Not tested in Revit.
- Later (user, screenshot of "Fix a *wall*" with "WF_Int_IPPL-001_30" under it: "actually remove these"): the wall-name row (with its PASS / FAIL pill) at the top of the pane's four steps is gone too: `FixHeader(inPane: true)` returns only the "Chosen: …" line; `RenderFixSteps` (OnePane.cs) uses it. The separate Fix window still calls `FixHeader()` and keeps the row. Build 0 errors. Not tested in Revit.

## 2026-12-12 · Step ① renamed "Your wall"; "Pick another" lists the PASS wall types

User: "change 'why' tab to 'your wall'" and "'pick another' takes me to the attached page [Click a wall in the model]. 'pick another' should show walls that have 'pass' values."

- The fix step bar (pane and Fix window) reads **① Your wall · ② Options · ③ Fine-tune · ④ Create** (`FixStepBar`, FixDialog.cs). The card title "Why" inside the step is unchanged.
- **Pick another** (wall card, `WallCard` in Optimise.cs), in the 3-stage view (pane and Fix window): it now opens a list under the wall name, **WALL TYPES THAT PASS** (`PassWallsList`, Stages.cs). It lists the model's wall types (all groups) that PASS every rule for their Function (same `CheckType` as the other lists), except the wall now open, with the same Function first, then by area. Each row has "Open this wall ›" (`FixType`) and "Show in model". The link becomes "Close the list" while open. It says so when no rules are chosen, the walls aren't read ("Read my project ›") or nothing passes.
- Old route kept: "Or click a wall in Revit ›" at the end of the list starts `PickWall` as before. In the classic 6-step view, "Pick another" still picks in Revit directly (unchanged).
- Build 0 errors. Line endings kept (Stages CRLF; FixDialog LF; Optimise LF + BOM). Not tested in Revit.

## 2026-12-12 · "‹ Back" on the "Click a wall in the model" screen

User: "to go back to the previous page, i have to press close 'X' button of Revit. … back button should be inside the same pane so we will know intuitively."

- While stage 2 (pane or Fix window) waits for a wall pick, a **‹ Back** button sits under "Click a wall in the model (Esc cancels)." (`BackFromPickButton` / `CancelPick`, Stages.cs; FixDialog.cs uses the same button).
- It ends Revit's pick the way Esc does: it brings Revit's main window to the front and posts Esc (WM_KEYDOWN / WM_KEYUP, user32 `PostMessage`). The pick then reports "cancelled" through the existing `UseWall` path, so the page that was open comes back (a wall that was open stays open).
- Fallback: if the pick hasn't ended after 1.5 s, the pane goes back anyway and says "If Revit still asks for a wall, press Esc in the view."
- Nothing else changed: Esc in Revit still works, and the classic view is unchanged.
- Build 0 errors. Line endings kept. **Not tested in Revit**, so whether the posted Esc ends the pick still has to be checked there.

## 2026-12-12 · Wall drawing in stage 2: bigger layer numbers, no "◂ layer 1 / layer N ▸"

User (screenshot of "◂ layer 1   layer 3 ▸"): "remove these. make the numbers on the wall image more visible. too small and light that it is hard to see now".

- `LayerVisuals.Section` has a new optional `readable` (default false). With it on, each layer number is 12 px bold white text in a dark round badge (#0A0A0B, mostly opaque), centred in the band, so it reads on every material colour in both themes, and the "◂ layer 1 / layer N ▸" line is gone.
- On in stage 2 only: the wall card (`WallCard`, `readable: !_classicMode`) and the two drawings in Personalise / ③ Fine-tune (Stages.cs). Every other drawing (Compare, the classic steps, the Assembly page in SpecSynthWorkflowPane.cs) is unchanged.
- Very thin layers (membranes) are narrower than the badge, so their number can be cut off. Hover still shows "n. material – mm".
- Build 0 errors. Line endings kept (LayerVisuals LF, Optimise LF + BOM, Stages CRLF). Not tested in Revit.

## 2026-12-12 · Layer list right under the wall drawing (stage 2)

User (screenshot of LAYER TO IMPROVE · TAP TO CHANGE with its rows): "move these below the wall image. it is easier to navigate what they are if they are listed below the image".

- `WallCard` (Optimise.cs): in the 3-stage view (pane and Fix window), the order is now the wall name, the drawing, then **LAYER TO IMPROVE** (rows plus "+ Add a new insulation layer" / "Remove the new layer"), then the U-VALUE NOW / THICKNESS tiles, the "where" card and the notes. The rows themselves (`LayerRow`) are unchanged.
- Classic 6-step view: same order as before (the list after the tiles and the "where" card).
- Build 0 errors. Line endings kept (LF + BOM). Not tested in Revit.

## 2026-12-12 · No "‹ Project / Next: …" buttons in the pane's stage 2

User (screenshot of "‹ Project" and "Next: see the options ›"): "remove the attached".

- `RenderFixSteps` (OnePane.cs) no longer adds `FixNav` under the step cards. The pane moves between steps with the ① Your wall · ② Options · ③ Fine-tune · ④ Create tabs, and between stages with 1 · 2 · 3 (so "See the results" = tab 3).
- `FixNav` itself is unchanged and still used by the separate Fix window (its Close / Back / Next).
- Build 0 errors. Line endings kept (LF). Not tested in Revit.

## 2026-12-12 · Group tabs: no "Opening the 3D view…", box stays still

User (screen recording): "whenever i click 'all', 'exterior', etc tab, it shows 'opening 3D view' and moves the box. do not show 'opening 3D view' and stabilise it."

- `Show3D` (`SpecSynthWorkflowPane.Groups.cs`) no longer writes "Opening the 3D view…" or redraws the page before the request; after it, the page is redrawn only if a message actually changes (success stays quiet via `QuietIfDone`; problems still show).
- `PickGroup` clears an old message first, so a leftover line cannot vanish later and shift the box.
- Selected in Revit from the tab: no "Reading the walls selected in Revit…" / "N selected wall(s) are now the group." lines; problems (e.g. nothing selected) still show. Other callers of `ReadSelectionIntoGroup` keep their messages.
- Build: 0 errors. Not tested in Revit.
## 2026-12-12 · Stage 2: list title by group, no "Pick a wall in Revit" button

- `Stages.cs` `FixFirstTitle()`: the "Fix first" fold in 2 · Fix a wall is titled "FIX EXTERIOR WALLS" when the group (1 · Project) is Exterior, "FIX INTERIOR WALLS" when Interior; All and Selected keep "FIX FIRST · FACING DIRECTION AND HEAT LOSS". Same fold key, same card.
- `Stages.cs` `RenderFixStage` (no wall chosen): the big "Pick a wall in Revit ›" button is removed (user: redundant); the note now says "Choose a wall type below (Fix this wall)." The classic Optimise step and the separate Fix window keep their pick buttons; `PickWall()` is unchanged.
- Not tested in Revit.
## 2026-12-12 · Stage 2: "Failing wall types" follow the shown group

- `Stages.cs` `RenderFixStage` (no wall chosen): the FAILING WALL TYPES chips now use `GroupData(_insightsData)`, so they list only failing types of the group chosen in 1 · Project (the walls shown in the 3D view), not the whole model. With a group other than All the label reads "FAILING WALL TYPES · EXTERIOR WALLS" etc. No failing types in the group: the section is not shown (as before). `FixType` unchanged.
- Not tested in Revit.
## 2026-12-12 · Stage 2: the wall lists drawn as boxes like "See in the model"

- `OnePane.cs` new `BoxFold(body, key, title, content)`: the same open / closed memory as `Fold` (same `_closedFolds` key) but drawn with `TitledBox` (blue border, title on the left, "Close ▴" / "Open ▾" on the right), the look of stage 1's "See in the model".
- `Stages.cs` `FixWallLists`: "Fix exterior walls" / "Fix interior walls" / "Fix first · facing direction and heat loss" and "Wall types · why · fix (n)" use `BoxFold`; titles in sentence case like "See in the model". `Fold` is unchanged and still used by MORE TOOLS and CARBON · FACING · CLIMATE.
- Not tested in Revit.
## 2026-12-12 · Stage 2: filled "Show in model" / "Fix this wall" buttons, Back on ① Your wall

- `Stages.cs` new `RowButton(text, act)`: `CreatePillButton(filled: true)` with bold white text, small padding. Used in the wall rows of "Fix exterior walls" (`Groups.cs` `FixFirstRowView`), "Wall types · why · fix" (`StageTypeRow`) and the "Pick another" PASS list: "Show in model" first, then "Fix this wall" ("Improve this wall" for a PASS type, "Open this wall" in the PASS list). Same actions as the old links (`RequestShow` → `FixListSaid`, `FixType`).
- `Stages.cs` new `BackToWallListButton()` ("‹ Back", `CreateSecondaryButton`), at the top of the four-step view (`OnePane.cs` `RenderFixSteps`): clears the chosen wall (`_optWall`, `_optPick`), step 1, and shows stage 2's wall lists again. Nothing in the model changes. The Fix window and the one-page layout are unchanged.
- Not tested in Revit.
## 2026-12-12 · Stage 2: row buttons in the status colour, no "Choose a wall type below" line

- `Stages.cs` `RowButton(text, act, status)`: the fill follows the row's status: teal PASS, red FAIL, `SpecSynthTheme.CannotVerify` (#B8A898) CANNOT VERIFY, blue when there is no status (no rule). Used by `FixFirstRowView` (`r.Status`), `StageTypeRow` (`r?.Overall`) and the "Pick another" PASS list (PASS).
- `Stages.cs` `RenderFixStage` (no wall chosen): the line "Choose a wall type below (Fix this wall)." is removed.
- Also moved the `BackFromPickButton` doc comment back above its method (an earlier insert had split it).
- Not tested in Revit.
## 2026-12-12 · Stage 2: shorter "Fix first" note, "Show all / top 5" as a button

- `Groups.cs` `FixFirstCard`: the note under the list keeps only "Ranked by the extra heat lost above the limit: (U − limit) × area, in W/K." (user: omit the rest: split by facing, weather file / kWh formula, "Simplified estimate, not an energy simulation").
- `Groups.cs` `FixFirstCard`: "Show all n ▾" / "Show the top 5 only ▴" is an outline pill button (`CreatePillButton(filled: false)`), was a grey link. Same toggle (`_fixFirstAll`).
- Not tested in Revit.
## 2026-12-12 · Stage 2: "Wall types · why · fix" box removed (for now)

- `Stages.cs` `FixWallLists`: the "Wall types · why · fix (n)" box is no longer added (user: confusing next to "Fix exterior walls"; may come back later). `StageTypeRow` and the `FoldTypes` key stay in the code, with a comment on how to re-add the box.
- Not tested in Revit.
## 2026-12-12 · Group tabs bold, status boxes regular (1 · Project)

- Group tabs (All / Exterior / Interior / Selected in Revit): 12.5 pt bold on every tab (was 11, semibold only when picked). Done through a new optional `strong` parameter on `PressTabs` (Groups.cs). The Fix dialog's tabs don't pass it, so they look the same as before.
- PASS / FAIL / CANNOT VERIFY area boxes (`StageStatusBar`): regular text instead of bold, so they sit lower in the hierarchy than the tabs. Size, colours and click behaviour are unchanged.
- Build: 0 errors. Groups.cs is still LF. Not checked in Revit.

## 2026-12-12 · Stage 2: "Show in model" shows only that row's walls, in colour

- `Groups.cs` new `ShowRowWalls(ids, status)`: a wall row's "Show in model" (Fix exterior / interior walls rows, the "Pick another" PASS list, `StageTypeRow`) now calls `RequestShow3D` with only that row's walls, in the row's status colour (red FAIL, teal PASS, beige CANNOT VERIFY), isolated in 'SpecSynth - Compliance 3D' and zoomed to fit (user: "can you just show red walls? … I cannot tell which wall is shown"). Was `RequestShow` (select + zoom in the active view). The success line is replaced by "Showing only these n wall(s) … Show all (1 · Project) brings the rest back."; problems are shown as before.
- Unchanged: stage 1 Check compliance / Show all, the classic Model step's `RequestShow`, the "Select the walls" link after Create, `RunShow3D` itself.
- Not tested in Revit.
## 2026-12-12 · Stage 2: no group line, no "Failing wall types" chips

- `Stages.cs` `FixWallLists`: the line "Showing … walls (the group chosen in 1 · Project)." and the "Selected n wall(s) …" / "Showing only these …" success line are removed; `ShowRowWalls` passes only problems (`QuietIfDone`).
- `Stages.cs` `RenderFixStage` (no wall chosen): the FAILING WALL TYPES chips are removed (user: redundant with the Fix exterior / interior walls box).
- Not tested in Revit.
## 2026-12-12 · Stage 2: "exterior" / "interior" in blue, no separate-window / one-page links

- `OnePane.cs` `BoxFold(..., highlight)`: optional word of the title drawn in bold brand blue. `Stages.cs` `FixFirstWord()` gives "exterior" / "interior" for those groups (none for All / Selected), so the box reads "Fix **exterior** walls".
- `OnePane.cs` `RenderFixSteps`: the links "Open in a separate window ↗" and "Show all on one page" under the four steps are removed (user: "remove attached"). `OpenFixWindow` and the one-page layout stay in the code, no longer reachable from the pane.
- Not tested in Revit.
## 2026-12-12 · Stage 2: "Show in model" keeps the whole group, highlights the row's walls and the row

- `Events\QueryModelCheckEventHandler.View3D.cs` new `RequestShow3DFocus(groupWalls, focus, done, wholeModel)`: same `RunShow3D`, but only the `focus` walls get their status colour; the other walls of the map get light see-through grey (halftone, 70 % transparent, the `ShowOtherWallsGrey` look). `RequestShow3D` callers are unchanged (`_show3dFocus` is reset to null there).
- `Groups.cs` `ShowRowWalls(ids, status, rowKey)`: sends every wall of the group chosen in 1 · Project plus the row's walls (focus). Exterior / Interior / Selected: the group is isolated as with Check compliance; All: whole model visible. (user: "it extracts the wall and i cannot see the whole building … show exterior walls and highlight the wall instead").
- `Groups.cs` `_shownRow` + `MarkShownRow`: the row whose walls are shown gets a thick blue border, a light blue background and "● Shown in colour in the model" (user: "highlight the box on the right"). Used by the Fix exterior / interior rows, `StageTypeRow` and the "Pick another" PASS list. Cleared by Check compliance (`Show3D`) and Show all (`Clear3D`).
- Not tested in Revit.
## 2026-12-12 · Stage 2: no "Pick another" / PASS list on ① Your wall

- `Optimise.cs` `WallCard`: in the 3-stage view the "Pick another" link and the "WALL TYPES THAT PASS … Or click a wall in Revit ›" list are gone (user: "omit 'pick another', and attached"); ‹ Back returns to the wall lists. Classic view keeps "Pick another" → `PickWall()`. `PassWallsList` / `_pickPassOpen` stay in the code, unused.
- Not tested in Revit.
## 2026-12-12 · Stage 2: layer rows are plain selectable boxes

- `Optimise.cs` `LayerRow`: in the 3-stage view the "← improve this" text is gone; the chosen layer is shown by its box (2 px blue edge, light blue fill, name semibold). Rows react on press (`OnPress`, like the other stage buttons; mouse-up did not always reach the Revit dock), same action as before (choose the layer, rerun the options). Classic view unchanged (text + mouse-up).
- Not tested in Revit.
## 2026-12-12 · Stage 2 ① Your wall: Why under the U-value, "Where this wall is" folds

- `FixDialog.cs` `AddFixStepCards` step 1: `WallCard(withWhy: true)` instead of `WallCard()` + `WhyCard()`.
- `Optimise.cs` `WallCard(withWhy)`: after the U-VALUE NOW / THICKNESS tiles comes `WhyBody(inWallCard: true)`, then "Where this wall is · read from Revit" as a `TitledBox` (Open ▾ / Close ▴, closed at first, `_whereOpen`). Without `withWhy` (classic step, one-page layout) unchanged.
- `Stages.cs` `WhyCard()` now = `Panel(WhyBody(false))` (same as before). `WhyBody(true)`: blue "?" circle with white "?" (`StepTitle(..., filled: true)`), "Against <rules>" in a light-blue highlighted box, and the max-U line left out (`IsUItem`: model value in W/m²K or "no U-value"), because the U-VALUE NOW tile already says PASS / FAIL against your max. Other lines (thickness, fire, sound …) and "Where the insulation is" stay.
- `Compare.cs` `WhereCard(geo, inBox)`: no own title / frame inside the box; default unchanged.
- Not tested in Revit.
## 2026-12-12 · Stage 2 ① Your wall shows the wall as it is

- `FixDialog.cs` `FixStepBar`: tabs "Your wall · Options · Fine-tune · Create" (no ① ② ③ ④).
- `Stages.cs` `RenderFixStage`: the Fix exterior / interior walls box is not shown while a wall is open (four steps and one-page layout); ‹ Back returns to it.
- `Optimise.cs` `WallCard(withWhy: true)` (① only):
  - title "Your wall" with the wall's status pill (`CurrentWallCheck().Overall`) on the right, no ✓ circle;
  - `AgainstLine` under the wall name: "Against <rules>" in a box framed / tinted in the status colour (#B8A898 CANNOT VERIFY, red FAIL, teal PASS);
  - drawing and "YOUR WALL COMPOSITION" list without SpecSynth's added insulation layer; rows not selectable (`LayerRow(l, selectable: false)`); no add / remove layer link. The layer the options change is still chosen automatically (`MaybeAddInsulationLayer` / suggestion, unchanged). One-page layout and classic step keep "LAYER TO IMPROVE · TAP TO CHANGE".
  - U-VALUE NOW tile in the CANNOT VERIFY colour when there is no U (`Tile`: new branch for `SpecSynthTheme.CannotVerify`, light #B8A898 fill + edge, dark text; no earlier caller passed that brush).
- `Stages.cs` `WhyInCard()`: Why shows only checks not already on the page (no status, no rules line, no max-U line, no "Where the insulation is" bars); hidden when nothing is left. `WhyCard()` (one-page layout) unchanged.
- Not tested in Revit.
## 2026-12-12 · Options › Similar walls: manufacturer document for the clicked wall

User: "when we click the list, can you provide product information? … information should be pdf or similar from manufactures".
`SpecSynthWorkflowPane.FixDialog.cs`: `AddSimilar` adds, under the selected similar-wall row only, `ManufacturerDocBox`:
document title + issuer + catalogue status from `/api/assemblies/{id}` (`source_url`, `document_title`, `source_name`), and a
button "Open manufacturer PDF ↗" (URL ends .pdf) or "Open manufacturer document ↗" that opens the URL in the browser.
Coverage checked 2026-12-12 for all 131 real walls: Master Panel catalogue PDF (31), Yoshino catalogue on catalabo.org (46),
Pladur Systems Guide (47); 7 rule-template walls have no document → CANNOT VERIFY. Computed walls → CANNOT VERIFY (not a product).
Backend off → CANNOT VERIFY + "Try again". Row click, selection and the rest of the tab are unchanged; tab wording kept as is (user).
Same day: the two list headings ("SIMILAR REAL WALLS THAT PASS", "SIMILAR COMPUTED WALLS THAT PASS · PRELIMINARY") use a
local `BigSection` (mono 12.5 pt bold, Ink) instead of `Section` (9.5 pt muted); `Section` itself is unchanged for its other callers.

## 2026-12-12 · Create step: "Change the wall" (updated copy of the model)

User: "add a button 'Change the wall' … the 'cannot verify' walls should be 'pass' walls" + "keep the original one but create
model that has updated walls so that we can compare the original and updated model". New rule in `..\CLAUDE.md` (Exception 2).
- `FixDialog.cs` `ChangeWallCard` (Create step, under "Use it in the model", shown once the new type exists): button
  "Change the wall ›", result note, then "Open the original model too, to compare ›". The Type Selector steps 1–3 are kept.
- `QueryModelCheckEventHandler.Stages.cs` `RunUpdatedCopy` (Mode.UpdatedCopy): checks (saved local file, not workshared/cloud,
  both types exist, walls > 0) → TaskDialog confirm → `doc.SaveAs(<name>_SpecSynth_updated.rvt)` (numbered if it exists) →
  one transaction `Wall.ChangeTypeId` for every placed wall of the old type → `doc.Save()`. Original file untouched.
  `RunOpenModel` (Mode.OpenModel): `OpenAndActivateDocument(original)`, falls back to "File › Open" text if Revit refuses.
- The walls become PASS only if the new type passes: the user re-runs Check compliance in the copy. Not tested in Revit.
Tested in Revit 2027 (2026-12-12, Villa62, by Claude via screen control): Similar walls headings bigger/bold ✓; document box for
Master-F panel ("MASTERPANEL general catalogue (EN)", Open manufacturer PDF) ✓ (PDF button itself not clicked); Create wall type
(whole catalogue wall) ✓; Change the wall → confirm → Villa62_SpecSynth_updated.rvt saved, Revit "Can't keep elements joined"
→ Unjoin Elements → "32 of 32 wall(s) now use …" ✓; Villa62.rvt LastWriteTime unchanged ✓; Open the original ✓.
Fix after the test: a rolled-back transaction (Cancel on the join error) is now reported as such (was reported as success).
Not re-run: Check compliance in the copy (PASS not confirmed in Revit).
Found, NOT fixed (pre-existing, Create step "+ insulation layer" route): WF_Int_IPPL-001_30 + 140 mm URSA TERRA on the exterior →
"No wall type was created: CompoundStructure is not valid" (InsertShellLayers / SetCompoundStructure).

## 2026-12-12 · Create: "+ insulation layer" — "CompoundStructure is not valid" fix

`QueryModelCheckEventHandler.Stages.cs` `InsertWithFallback` (used only when `spec.InsertLayers` is set): A = the old shell-layer
insert (unchanged result when Revit accepts it), checked with `CompoundStructure.IsValid`; else B = new layer as first/last core
layer (shell counts kept, note shown); else C = `CreateSimpleCompoundStructure` of all layers in order (note: core boundaries /
vertical regions not copied). All failing → message with Revit's per-layer errors + full layout in the pane log.
Replace-layer and whole-wall routes untouched. To verify in Revit with Villa62 WF_Int_IPPL-001_30 + 140 mm URSA TERRA.
Tested in Revit 2027 after install (2026-12-12, Villa62, WF_Ext_IPNT-001_30 = same 30 mm WF family as WF_Int_IPPL-001_30,
layers IPNT-001 10 mm + Unassigned 20 mm, + 140 mm URSA TERRA on the exterior): try A was refused by Revit, try B (first core
layer) accepted → type created, note shown, "Change the wall" box shown (48 walls). Try C and the all-fail message not exercised.
The Cancel-rollback message of "Change the wall" was installed but not exercised. Villa62 left open, NOT saved.

## 2026-12-13 · Options › Similar walls graph: your wall in red, where "max 350" comes from, enlarge + click a dot

User: "Identify where the selected wall in revit sits in the graph. It could be red and say your wall. Where does max 350 come from? Create a button to enlarge the graph, so user can select a wall inside the graph as well."

- `UI/Workflow/OptimiseChart.cs` (shared by the three trade-off charts):
  - The wall picked in Revit is now a red ◆ labelled "your wall". It used to be a hollow ◇ labelled "now".
  - When the wall has no U-value, it is drawn as a red dashed line at its thickness, labelled "your wall · U unknown". Before, it wasn't drawn at all, which was the case in the user's screenshot.
  - The limit labels are drawn over the dots on a dark backing, so dots no longer hide "your max U".
  - New `XLimitLabel` property, and a `SetData(..., nowXOnly)` parameter that is optional. Callers that don't pass them behave as before.
- Where "max 350" comes from: `ParseMaxWall()` uses the max wall thickness from the project rules. With no such rule it falls back to 350 mm (`Optimise.cs`, `Stages.cs`), or uses the number the user typed in the "max wall" box. The dashed line now says which: "max N mm · your rule / default / typed by you". The Similar walls tab also has a note explaining it.
- `FixDialog.cs` › Similar walls:
  - New "⤢ Enlarge graph" link. It opens the graph in its own 1000×720 window, with a legend and the max-wall note.
  - Clicking a dot (in the tab or in the big window) selects that catalogue wall. This uses the same `FixChoice` as clicking its row (`SimilarChoice`, now shared by `SimilarRow`). The window closes after a pick.
  - If the picked wall isn't in the lists below, it appears under "SELECTED ON THE GRAPH" with its manufacturer document box.
- Backend `AiBackend_ver2/similar_walls_ver2.py`: each point now also carries `[id, name, manufacturer, kind, status, passes]` after `[t, U, group]`. Older add-ins still read only [0..2]. With an older running backend the dots just aren't clickable, and a note says to restart it. `Services/SimilarWallsClient.cs` reads them into `PointWalls`.
- Checked: build 0 errors. Line endings kept (OptimiseChart CRLF+BOM; FixDialog, SimilarWallsClient and similar_walls_ver2.py LF; Optimise.cs LF+BOM). The backend function was run offline on clustering_v3_1: 682 points, each with its wall.
- Not tested in Revit: the red marker, the enlarge window, picking a dot, and the restarted backend.

## 2026-12-13 · Graph labels: dark backing removed

User: "Remove black hatch." `OptimiseChart.Label` no longer draws a dark box behind the limit labels and the "your wall" label. The labels are still drawn after the dots, so they stay on top. Build: 0 errors. Line endings: OptimiseChart.cs is still CRLF+BOM. Not tested in Revit.

## 2026-12-13 · Graph: red mark only, no text label for your wall

User: "show only red mark in the graph, and remove the text in the graph; it is good that there is a legend under the graph."
- `OptimiseChart`: the "your wall" and "your wall · U unknown" labels are removed, leaving only the red ◆ or the red dashed line. The labels of the max-limit lines stay.
- `FixDialog.SimilarLegend(r, wallHasU)`: the legend shows "◆ your wall", or "┆ your wall (U unknown: line at its thickness)" when the wall has no U-value. The note under the graph matches.
- Build: 0 errors. Line endings kept. Not tested in Revit.

## 2026-12-13 · Project requirements: wall thickness and embodied carbon

User: "under Project requirement, add sections where wall thickness, and embodied carbon can be entered by users".
- `UI/RequirementsDialog.cs`: new sections **03 WALL THICKNESS** (exterior and interior, minimum and maximum, mm) and **04 EMBODIED CARBON** (maximum kg CO2e/m² of wall, EPD GWP-total A1–A3, exterior and interior). These are cards in the same style, with two boxes side by side. An empty box means no limit. Values must be positive, and the minimum must not be larger than the maximum. Reset Defaults empties them. Sections 01 and 02 are unchanged.
- Storage: the same `%LOCALAPPDATA%\SpecSynthAI\project_requirements.json`, with new rows `REQ-WALL-001..004` and `REQ-CARBON-001/002` (`Requirements/OptionalRequirement.cs`). A row that isn't there means the value is not set. New `ProjectRequirementsStore.LoadOptional` / `SaveOptional`. The file-writing code was moved into `Write()`, which does the same as before. The Team9 / ver1 add-in reads the same file and looks rows up by name, so it ignores the new rows.
- `RequirementBuilder.Build` (Project source only): it adds `min_thickness_mm` / `max_thickness_mm` limits for each Function. `QueryCheckRules`, `CheckType`, the Fix window's "Why", the groups, Compare and `OptimiserHandOff` already handled these fields. So the wall-type PASS / FAIL now includes thickness, and the Fix options use the max wall from the project ("your rule"). The U-value-by-area bars still use U only. The Building code limits are unchanged.
- Carbon is **not** a model-check limit, because the model check can't read carbon. New `RequirementBuilder.ProjectCarbonLimit(choice, function)` and the pane's `CarbonCheck` / `CarbonCheckLine` (`SpecSynthWorkflowPane.Requirements.cs`) compare the whole-wall EPD value (backend `carbon_ver2.py`, only when every layer has an EPD; otherwise CANNOT VERIFY) and show it in:
  - stage 1 › Carbon: a summary line with PASS / FAIL / CANNOT VERIFY counts (types, m²);
  - the Fix window › Your wall › Why;
  - Compare › Embodied carbon (a PASS / FAIL pill for each side, plus a "Project requirement:" line);
  - the classic Project type rows.
  When a limit applies, the EPD values are loaded even if the carbon section is closed, and the Fix window re-renders after loading. Carbon doesn't change the wall's overall PASS / FAIL badge. Fix options show the carbon of the changed layer only, so they aren't compared to the wall limit.
- Pane card (Project requirement): it lists the thickness and carbon limits under the U-values (exterior first), or "Wall thickness and embodied carbon: no limit set."
- Checked: build 0 errors. An offline harness (scratchpad, Revit not needed) checked save/load, not-set = old behaviour, exterior/interior split, 200 / 300 / 450 mm against min 250 / max 400 (FAIL / PASS / FAIL), handoff max wall 400, Building code unchanged, and that negative values are rejected. It also rendered the window. The user's requirement files were backed up and restored byte for byte. Line endings were kept, with no `\r\r\n`.
- Not tested in Revit: the pane card, the stage 1 carbon line, the Fix window carbon line and the Compare pill with live EPD values.

## 2026-12-13 · Embodied carbon box (Your wall, Fine-tune / Create, 1 · Project)

User: "Show embodied carbon box under your wall, fine-tune, create tabs and under project as well."
- New file `UI\Workflow\SpecSynthWorkflowPane.CarbonTiles.cs`: one full-width box, EMBODIED CARBON · A1–A3 (EPD GWP-total, kg CO2e/m² of wall).
  - ① Your wall (3-stage view only): the picked wall type's EPD carbon (same `_typeCarbon` values as stage 1's carbon section).
  - ③ Fine-tune / ④ Create (`PersonaliseCard`, 3-stage view only): a catalogue wall uses `/api/carbon/assembly/<id>`; your wall with one layer changed or added = the other layers' EPD + the new layer's EPD (kg/m³ × mm). The layers are matched by position only when the counts agree; otherwise CANNOT VERIFY.
  - 1 · Project: under the four headline boxes, the total t CO2e of the group's wall types that have an EPD for every layer, and how much area that covers.
- A value only when every layer has an EPD; otherwise CANNOT VERIFY with how many layers have one. PASS / FAIL only when a project carbon limit is set (`ProjectCarbonLimit`). Nothing is estimated.
- The classic view is unchanged. Build: 0 errors. Line endings: Stages CRLF, Optimise and CarbonTiles LF, no `\r\r\n`. Not checked in Revit.

## 2026-12-13 · Requirements card: one text size, a box for exterior and one for interior

User: "Change the text size to be consistent. Use the text size for the thickness, carbon" and "make a box to organize information for exterior and interior".
- `SpecSynthWorkflowPane.Requirements.cs`: new `FunctionBoxes(rows, url)` (workflow pane only). It draws one outlined box per wall Function, labelled "EXTERIOR WALLS" / "INTERIOR WALLS". Inside, U, thickness and carbon all use the thickness/carbon size (12, value in mono). The "Exterior walls" text is no longer repeated in front of each row (`LimitRow(..., showFunction: false)`). The file path stays out of the source line and is still in the tooltip.
- Used for both Project requirement and Building code, so the two views look the same. The classic 6-step view keeps its old rows.
- Build: 0 errors. The boxes were rendered offline and look right. Line endings kept (LF+BOM). Not checked in Revit, and not installed yet (Revit was open).

## 2026-12-13 · 1 · Project headline boxes: one colour (the embodied-carbon box colour)

User: "color of the box should be consistent. use embodied carbon box color."
- `SpecSynthWorkflowPane.Stages.cs`: new `HeadlineBox(Border)`. It gives a box the carbon box's light #B8A898 fill and #B8A898 edge, the same look as `Tile(..., SpecSynthTheme.CannotVerify)`. It is applied to WALLS, WALL AREA, MEAN U, LAYERS WITH λ and EMBODIED CARBON in stage 1. The carbon box keeps this colour even if a carbon PASS / FAIL would otherwise tint it; the status is still written in its text. Text colours (for example the amber λ %) are unchanged.
- `SpecSynthWorkflowPane.cs`: `UniformGrid2.Recolour(f)` restyles the tiles already added. `Tile()` itself is unchanged, so its other users (classic view, Fix window, Compare) look the same as before.
- Build: 0 errors. Line endings kept (Stages CRLF, SpecSynthWorkflowPane.cs LF+BOM). Not checked in Revit.

## 2026-12-13 · Graph: limit labels moved clear of the dots

User: "remove 'your rule', and keep max 350mm only. Move the text to the right … move 'your max U 0.3' to the right above the dashed line."
- `MaxWallLabel` now returns just "max N mm". Where the number comes from is still in the note under the Similar walls graph (`MaxWallWhy`).
- `OptimiseChart`: the max-thickness label sits to the right of its dashed line, or to the left only if there's no room. The "your max U" label sits at the right end, just above its dashed line.
- Build: 0 errors. Line endings kept. Not tested in Revit.

## 2026-12-13 · Similar walls tab: explanation folds, graph note removed

User: "omit the explanation of the 'Red dashed line…' because there is a legend below the graph already. For the explanation of the graph 'where your wall sits…', make it to be able to open/close. Intention: pane simple and clean."
- `FixDialog.SimilarTab`: the intro text is now behind a "▸ About this graph" toggle (`_similarAboutOpen`, closed by default). It also holds the "solid / faint, click a dot" line and the max-wall-source note (`MaxWallWhy`).
- The note under the graph is removed. Only "Restart the AI backend to make the dots clickable." remains, and only when the backend is too old to send the walls.
- The enlarged window is unchanged: it still has its own short note and max-wall note.
- Build: 0 errors. Line endings: FixDialog is still LF, no BOM. Not tested in Revit.

## 2026-12-13 · Similar walls tab: group lines into "About this graph"

User: "include the attached under 'about this graph' so that it will not show permanently in pane." The "Real walls: closest to R…" and "Computed: closest to W…" lines, and the amber "Your wall has no U-value…" note, now show only when "▸ About this graph" is open. They used to show all the time. Build: 0 errors. Line endings: FixDialog is still LF, no BOM. Not tested in Revit.

## 2026-12-13 · Optimised tab: explanation folds, enlarge graph, lists like Similar walls with the product PDF

User: "similarly, give this explanation close/open option; give the graph to be enlarge option, as the same as the other graph in the similar walls; for the list of 'Best options', make the UI similar to 'similar walls'. For the list, when clicking, show the pdf catalogue information."
- `FixDialog.OptimisedTab`:
  - The intro, the Pareto-chart note and the max-wall source now sit behind "▸ About these options" (`_optAboutOpen`, closed by default).
  - New "⤢ Enlarge graph" link and a legend under the graph: real / generic / your wall.
  - The chart is built by `OptimisedChart(...)`, which both the tab and the big window use. It has the same keys and makes the same choice as before.
  - When the wall has no U-value, the chart now also draws the red line at its thickness.
  - "BEST OPTIONS" is now two lists with the bold Similar-walls headings: "REAL CATALOGUE PRODUCTS · PASSING FIRST" (first 4) and "GENERIC MATERIALS · PRELIMINARY" (first 3). "Show all N" still works.
  - The clicked row gets a "MANUFACTURER DOCUMENT" box under it (`ProductDocBox`): the product's documents with an "Open manufacturer PDF ↗" button. Generic options say CANNOT VERIFY (no manufacturer document).
- The big window is now one shared `OpenBigChart(...)`. `OpenSimilarMap` calls it and behaves the same as before.
- Product id: `Option` gets `ProductId` (optional last parameter; other callers are unchanged). It comes from `CatalogueParetoSolution.ProductId` (`product_id` in the catalogue engine's result). `FixChoice.ProductId` is set for "cat:" rows only.
- Backend:
  - New `AiBackend_ver2/product_source_ver2.py`, read-only, plus the route `GET /api/product-source/{product_id}` in `AiBackend_ver2/api.py`. It returns the product's sources from the production catalogue: sources → property_source_links → technical_properties of the product or its variants, most-cited first.
  - Checked offline: all 20 products in thermal_candidates.json have a source. Example: AMORIM_ICB → Amorim TDS PDF.
  - Client: `Services/ProductSourceClient.cs`.
- Build: 0 errors. Line endings kept: FixDialog LF; Stages CRLF; Optimise LF+BOM; the new files LF.
- Not tested in Revit: the fold, the enlarge window, the two lists, the PDF box. Needs the AI backend restarted after install.

## 2026-12-13 · Pick on the graph → its document right under the graph; the "could not load" cause

User: "we want to select a data from the graph directly and get the pdf information. List does not connect to the catalogue."
- Cause of "could not be loaded": the AI backend running (since 11:53) is the one from before the install. `/api/product-source/…` gives 404 there. The catalogue does link the product: URSA_TERRA_MANTA_PAPEL_MRK40_EPD_SP09442 → EPD S-P-09442 (environdec), checked offline with product_source_ver2.py. The message now tells the user to restart the backend.
- New `_pickedOnGraph`, set by clicks on a graph dot (both tabs) and cleared by a list-row click (`FixRow` in Stages.cs).
  - Picked on the graph: a "SELECTED ON THE GRAPH" card shows right under the graph and legend, with the manufacturer-document box. This works in both Similar walls and Optimised, and after a pick in the enlarged window.
  - Picked in a list: the box shows under the row, as before.
  - The box shows once: `AddSimilar`/`AddOptimised(…, underGraph)`.
- Build: 0 errors. Line endings kept (FixDialog LF, Stages CRLF). Not tested in Revit.

## 2026-12-13 · Graphs: soft green "pass zone" hatch

User: "For the graphs for similar walls, and optimised, hatch with green color to show 'pass' zone. Green color could be nice and soft so that it will not disturb other elements visually."
- `OptimiseChart`: new `ShowPassZone`, on by default. The area inside every limit (left of max wall thickness, below max U) gets a faint green fill (#5AC77A at alpha 0x16) and a thin diagonal hatch (alpha 0x55). It is drawn under the grid lines' labels, the dots and the marks. With only one limit it is the half on the passing side; with no limits there is no zone.
- `PassZoneSwatch()`: a "pass zone" entry in the Similar walls and Optimised legends.
- Because the chart class is shared, the classic Improve-a-wall Options chart (`Optimise.cs`) also shows the zone. It has no legend entry there.
- Build: 0 errors. Line endings kept (OptimiseChart CRLF+BOM, FixDialog LF). Not tested in Revit.

## 2026-12-13 · Fix: /api/product-source was never served

The route was appended after `if __name__ == "__main__": … uvicorn.run(app)` in `AiBackend_ver2/api.py`, so it was registered only after the server stopped. As a result every backend, new ones included, answered 404 and the PDF box said "could not be loaded". The block now sits above the `__main__` guard. `api.py` was copied to the installed backend, the same copy step `install.ps1` does, and the running backend (pid 8720) was stopped so the next one loads it.

## 2026-12-13 · Fix a wall › Options: Catalogue search out, Compare tab in, the big graph keeps the picked item

User: "Remove 'Catalogue search' from '2. Fix a wall', because we want to integrate this feature in the 'Material Importer'. In the graph, when we select, let us be able to select 'Click to open' because the information box disappear. Add a button 'Compare' and show the information of the selected wall in another pane next to 'optimised' tab."
- Tabs are now Similar walls · Optimised · Compare (`FixDialog.OptionsStep`).
  - `SearchTab()` is kept in the code but unused here, so it can move to the Material Importer later.
  - The catalogue search still runs in the background (`StartFixRun`), because the one-page view (`AskCard`) and other options use it.
  - The user agreed to remove the route from Fix a wall.
- What moved out of Catalogue search:
  - The "max wall" box is now `MaxWallRow()`, above the Optimised graph. Enter runs the optimisers again, as before.
  - The "Start AI backend" button is now the existing `OfflineCard()`, shown with the Similar walls error.
  - The texts that pointed to Catalogue search were updated.
- Enlarged graph (`OpenBigChart`):
  - A click no longer closes the window. The chart highlights the dot (`chart.Select`).
  - A panel on the right shows the picked item: its row, manufacturer document, and "Compare with your wall ›".
  - `RenderOptimise` refreshes that panel (`_bigChartRefresh`), so the document appears there when it loads.
  - The hover text now says "Click the dot to select it" (was "Click to open").
- Compare:
  - The "Compare with your wall ›" button sits under the selected item's document box, in the lists, under the graph and in the big window. It opens the Compare tab.
  - `CompareTab()` for a whole catalogue wall (Similar walls) uses the existing `CompareBody`: thickness, U, TLD, fire and carbon, with PASS / FAIL / CANNOT VERIFY, plus its manufacturer document.
  - For a layer option (Optimised), it shows your wall now next to your wall with this layer:
    - both sections drawn to the same scale (`NowDetail`, `AfterDetail`);
    - thickness and U rows checked against the same limits;
    - the manufacturer document.
  - Read-only.
- `CompareRow` gets an optional `otherWord` (default "catalogue", so the Assembly step's compare is unchanged).
- `FixDialog.cs` now has `using …MultiObjective.Integration` for `BaselineAssemblyLayer`.
- Build: 0 errors. Line endings kept: FixDialog LF; Compare CRLF; OptimiseChart CRLF+BOM; Optimise LF+BOM.
- Not tested in Revit: the tabs, the max-wall box in its new place, the side panel of the big window, the Compare tab for both kinds.

## 2026-12-13 · Shortlist on the graphs, tick + Compare; Compare tab with several options and a side-by-side window

User: "let users select a couple of them in the graph and list them up on the right side. Let users select ones that are listed, and then click a button 'Compare', instead of immediately sending the information to compare tab. Under the compare tab, allow to list couple of them, also give enlarge option, so that it could be compared horizontally as well."
- Shortlist (`FixDialog`: `ShortItem`, `_shortlist`, `AddToShort`, `ShortlistPanel`):
  - Clicking a dot on either graph (tab or enlarged window) adds it to one shared shortlist and makes it the current choice, so Fine-tune and Create use it as before.
  - Shortlisted dots get a blue ring (`OptimiseChart.Marked`).
  - The shortlist shows under each graph, and in the enlarged window's right panel instead of the single "SELECTED" card. Each item has a tick box (ticked by default) and ×, and there is a Clear link. The focused item shows its manufacturer document.
  - "Compare (n) ›" sends the ticked items to the Compare tab. It replaces the earlier per-item "Compare with your wall" button.
- Lists: a selected row that isn't in the shortlist shows its document plus "+ Add to compare list".
- `_pickedOnGraph` is removed (FixDialog, and FixRow in Stages.cs).
- Compare tab (`CompareTab`, `CompareColumns`, `CmpCol`, `ValueCell`):
  - One card for your wall (red border) and one per compared option.
  - Each card has a section drawn to the same scale, thickness and U with PASS / FAIL / CANNOT VERIFY against your limits (`QueryCheckRules`), what changes, and the manufacturer document. × removes an option from the comparison.
  - "⤢ Enlarge: side by side" (`OpenCompareWindow`) shows the same rows lined up across, one 280-px column per wall, with a horizontal scroll. It is refreshed by `RenderOptimise` (`_cmpWinRefresh`).
  - The earlier single compare, which used `CompareBody` for Similar walls, is replaced in this tab by the columns (thickness and U only). `CompareBody` itself is unchanged and still serves the Assembly step.
- `StartFixRun` (Stages.cs) calls `DropOptimiserItems()`, because a rerun renumbers the optimiser options. Similar-wall items stay.
- Build: 0 errors. Line endings kept.
- Not tested in Revit: multi-pick, tick and Compare, the Compare cards, the side-by-side window.

## 2026-12-13 · Fix a wall graphs: rings only on shortlisted dots, bigger shortlist hint

User: "in the graph, when the dot is selected, it stays in the graph. keep circles for selected ones only." + "enlarge 'Click dots on the graph to add them here'".

- `OptimiseChart.IsMarked` (new, optional `Func<int,bool>`): asked at every redraw. When set, a dot is ringed blue only while it is on the shortlist, and the dark focus ring is shown only on a shortlisted dot. Unset (classic Optimise.cs chart) = old `Marked` behaviour.
- `SimilarChart` / `OptimisedChart` use `IsMarked` (no more `Marked.Add` on click, which left rings behind after × / Clear). The enlarged window redraws its graph on every refresh, so rings follow the shortlist there too.
- Empty-shortlist hint is now a 14 pt muted text instead of the small eyebrow note.

## 2026-12-13 · Compare: recommended option + Fine-tune buttons

User: "highlight recommendation of material, include why its recommend and other important information in short" + "under each box, add 'Fine-tune' button. when clicking it, the selected info will be shown in 'Fine-tune' pane."

- `Recommended(cols)` (FixDialog.cs): among the compared options that fail no limit and have a U-value, prefers both checks PASS, then a real catalogue product, then the thinner wall, then the lower U. A ranking, not a check; the cells keep PASS / FAIL / CANNOT VERIFY. None qualifies → "No recommendation" note.
- The recommended card/column gets "★ RECOMMENDED", a teal border + soft teal fill, and a "WHY WE RECOMMEND IT" box (`RecommendWhy`): limits passed (with numbers), real vs generic (PRELIMINARY), thinnest passing / how much the wall grows, % lower heat loss vs your wall, embodied carbon when the option's line carries one (EPD, A1–A3).
- `FineTuneButton(it)` under every compared option (Compare tab and side-by-side window): sets the chosen option (same as picking it), closes the side-by-side window and opens ③ Fine-tune (`GoStep(3)`).

## 2026-12-13 · Material Importer: catalogue layout + SynthIA assistant

User (reference image of a product catalogue page with an assistant panel): "use this image as reference for our material importer" · "rename specsynth ai assistant to SynthIA" · "use the color scheme, properties, information and style of our existing tool".

- Layout (`UI/MaterialImporterWindow.cs` `BuildUi`): top bar (SpecSynth.AI brand bar, wide search + Search, Open catalogue, Export quality report, Export SKU readiness, "✦ SynthIA" show/hide), breadcrumb row (Material Importer / Product catalogue / category or product) with product count and the existing sort + direction, then three columns: filters | product cards or product detail | SynthIA. Theme colours and fonts only (SpecSynthTheme); follows the saved light/dark choice like the rest of the tool.
- Filters (`MaterialImporterWindow.Catalogue.cs`): folding sections with icon, title, "(n categories)" or the chosen option, counts per option: Categories, Manufacturers, Data status, Variant readiness, Markets, Technical properties (tick boxes + Match ALL / ANY), Standards (EN / ISO / JIS … read from the category and EPD standard), Evidence type (source_type of the linked sources). Category, data status, readiness, properties, ALL/ANY and sort are the same filter state as before; manufacturer, market, standard and evidence type are new. "Clear all filters" link. The dataset card (dataset, path, Products / Variants / Manufacturers / Import eligible / Incomplete, status line) is under the filters.
- Cards: drawn material block (isometric, layer colours/hatching from `LayerVisuals`; no photos), status (Import eligible · n/m variants / Incomplete / Blocked / No catalogue variants), name, manufacturer, one published value (λ range, else density, else variant count), "View product". The cards fill the width.
- "View product" opens the existing detail unchanged (Overview, Properties & evidence, Variants, Compare, Data quality, RAW JSON + Revit import eligibility + Import into Revit), with "‹ Back to catalogue". Import path, checks and `RequestImport` are unchanged. Overview tiles now 2 per row (was 3) and tile labels wrap, because the detail column is narrower next to SynthIA.
- Removed: the old left list (ListBox of product cards) and the "Filter properties ▾" popup; their filters live on in the left sections.
- SynthIA (`MaterialImporterWindow.SynthIA.cs`, was "SpecSynth AI Assistant" in the reference): chat panel with minimise (slim strip) and close (reopen with "✦ SynthIA"). Answers come from the loaded catalogue only: question words → products (phrase, material word such as glass = glazing products, then words), optional market (Sweden, UK …) and "import-ready"; a property word ranks on the published value (λ lowest, R highest, carbon GWP A1-A3 lowest in the most common declared unit, density, compressive strength, thickness). Every value shows its evidence ID; products without the value are left out and counted as CANNOT VERIFY. Chips: Compare options (top 5 with evidence), Show specs (opens PROPERTIES & EVIDENCE + lists declared values), Check compliance (the catalogue's Revit import check worded PASS / FAIL / CANNOT VERIFY: eligible = PASS, incomplete = CANNOT VERIFY, blocked = FAIL; not a project-rule check), Show all in the catalogue (SynthIA filter chip in the breadcrumb row, ✕ removes it), Ask the AI backend (the existing `AiBackendClient.QueryAsync` RAG search, v3.0 catalogue; offers Start AI backend when offline). This is where the catalogue search removed from "2 · Fix a wall" now lives; the old `SearchTab` / `AskCard` code in the Workflow pane is untouched.
- Checked: build 0 errors; offline render harness (scratchpad, real master-1.0 catalogue, no Revit) for the catalogue, filter click, SynthIA answers (insulation λ, concrete carbon, glass import-ready, XPS strength, compliance) and the product detail. Line endings CRLF kept, no `\r\r`. **Not tested in Revit** (window inside Revit, Import into Revit, AI backend answers).
- Installed with install.ps1 (2026-12-13 15:36, Revit closed, 0 errors). Still to be tested in Revit.

## 2026-12-13 · Published to GitHub (PR #14)

User: "I want to share the updates of our app with my team. please send pull request to github".
- Fresh clone of the fork (scratchpad), branch `ver2-update-2026-12-13` from team/main 9834acc, commit 7e9d94c: 51 files, only inside SpecSynthAI.ver2/.
- Left out: 614 local optimisation run logs; 374 line-ending-only differences; 5 files whose only change was a local path; README kept as on GitHub (has the "After every git pull" and Troubleshooting sections that exist only there).
- Build from the clone: 0 errors. Scan for user name / e-mail / keys: 0 hits.
- Pull request https://github.com/iaac-maai/research_studio_team_9/pull/14 into main; an admin merges it.

## 2026-12-14 · Check compliance: core wall + finish walls checked as one wall

User: "When you run the 'check compliance', pick up the basic wall as well. In case of the attached image, 'Basic Wall, WS_Ext_con_150' is an major wall. we cannot miss this element for wall. Right now only finish materials are picked up and colored as 'cannot verify'." Asked: Function of WS_Ext_Con_150 = Exterior; the problem = "Combine core + finishes" (the real wall is the concrete core plus finish walls modelled as separate Revit walls).

- New `Services\LayeredWallFinder.cs` (`LayeredWallIndex`, read-only): two basic walls touch when a side face of one lies on a side face of the other (same plane with opposite normals within 15 mm, or the same cylinder for curved walls), overlapping ≥ 300 mm along the wall (or half the shorter wall) and in height. Each thinner wall hangs on the thickest wall it touches; a finish on a finish follows it to the same core. Side (exterior / interior) from the distance to the core's exterior / interior face.
- `QueryModelCheckEventHandler.cs`:
  - `RunInsights` / `RunCheck`: finish walls attached to a core are no longer wall types of their own; the core type's representative is a wall with the most common set of finish walls (`Representative`). `ReadFacts(…, layered)` computes U and thickness from the whole wall (`CombinedAssembly`: exterior finish walls outermost first, core layers, interior finish walls; a finish wall facing the other way has its layers turned round; each finish layer is named "… · finish wall <type>"). New facts `CombinedWith`, `CoreThicknessMm`. `InsightWall.AttachedIds` = the finish walls on each core wall.
  - `FillAssistantExtras` (wall pick + Fix-a-wall read): a picked finish wall stands for its core wall; a core wall's `Assembly` is the whole wall, with `CoreFirstLayer` / `CoreLayerCount` / `AttachedNote` on `PerformanceWallSelectionResult`.
  - If the finder fails, everything works as before (each wall alone).
- Pane: 3D colouring (`Show3D`, `ShowRowWalls`) gives the finish walls their core's colour; "Selected" picks a core wall when its finish wall is selected; wall-type rows say "+ finish walls: … · whole wall N mm (this type M mm)"; ① Your wall notes the finish walls. The finish walls' layers are shown and counted in U, but are never the layer the options change (`IsAttachedLayer`, `OwnLayers`; `RecommendLayer` and add-insulation use the core's own layers), and "Create wall type" maps the changed layer back to the core type's own index (`RevitLayerIndex`).
- Not changed: the classic Performance pane (its own wall pick), the heatmap commands, the updated-copy swap, catalogue-wall "whole build-up" options (they replace the core type's layers; finish walls stay as they are).
- The WALLS count in 1 · Project drops by the number of finish walls (they are now part of their core wall).

## 2026-12-14 · Core + finish walls: one finish per side and depth (fix "so many layers")

User (Villa62, screenshot of WS_Ext_Con_260 with 25 layers): "red wall composition should be: Basic wall WF_Int_IPPL_001_30 / Basic wall WS_Ext_con_260 / Basic wall WF_Int_IPPL_001_30 but your shows so many layers. please check".

- Cause: finish walls placed end to end along a long core (one per room) were all stacked as layers.
- `LayeredWallIndex.Build` now works side by side, band by band: band 1 = finish walls touching the core on that side, band 2 = finish walls touching band 1 further out, … (up to 4). In each band only the wall that overlaps the one below it the most becomes a layer. Every wall of every band is still part of the core wall (`AllAttached`: 3D colour, "Selected" group). `Touch` now returns the overlap length.
- A finish wall = a wall touching a thicker wall (it belongs to the thickest one); cores = the other walls.
- `InsightWall.BuildUp` (finish types "exterior|interior") and `Representative` (the wall the type's U / thickness came from). 2 · Fix a wall opens that representative wall, so ① Your wall shows the same build-up as the check.

## 2026-12-14 · Added insulation sits on the core's face, inside the finish walls

User (screenshot: 120 mm URSA PUREONE drawn as layer 6 outside the finish layers 1–2): "insulation should be between 2: finish layer and 3: concrete".

- `AddInsulationLayer` (AddLayer.cs): the new layer is inserted before the core's first own layer (exterior side) or after its last own layer (room side), i.e. inside the finish walls' layers, where "Create wall type" inserts it into the core type. Walls without finish walls: same as before (first / last position). U-values are unchanged (1-D sum); only the order in drawings, sections and Compare changes.

## 2026-12-14 · Fix a wall respects wall function (exterior / interior)

User (Villa62, a red exterior wall, 220 mm, no λ): "★ RECOMMENDED Tiger Dreamy 65" is an interior partition system
(Yoshino Fire and Sound Insulation System). Exterior walls must get exterior products only, and the reverse.

- New `Services\WallUseRule.cs`: the wall's use = exterior when the type's Function is Exterior or its name starts
  WS_Ext_ / WF_Ext_ / CW_; interior when Function is Interior / CoreShaft or the name starts WS_Int_ / WF_Int_; otherwise
  not known, and then nothing is filtered (as before). The use of a catalogue wall comes from the backend, or the same rule
  in C# (Yoshino partitions and rule templates = interior, computed envelope walls = exterior, Magon Master-F exterior,
  Master-Frigo interior, Master-Modul / Master-Basic both).
- Backend `similar_walls_ver2.py` (+ `api.py` passes `wall_use`): every catalogue wall has a `use`; with `wall_use` the
  walls for the other use are left out of the lists and the graph, and the answer has a `function` block (rule, how many
  were left out, and the Tiger EX exterior systems that have no thickness / U). Without `wall_use` the answer is the same
  as before (checked on 4 cases: identical apart from the added fields).
- Pane: Similar walls sends the wall's use and says which walls were compared; "None of the real catalogue walls for
  exterior walls pass your limits" when none do, plus a CANNOT VERIFY card naming the Tiger EX systems with certificate and
  page. Catalogue answers leave out whole walls for the other use (with a note). ★ RECOMMENDED never picks an option for
  the other use; such a compared option gets "Not for this wall … Not recommended". DefaultAsk uses the same wall use.
- `install.ps1` copies `data\Yoshino\yoshino_partition_systems.json` into the backend's `clustering_v3_1\`.
- Dataset: Yoshino v1.1 adds the Tiger EX Progre / Hyper exterior catalogue (see `data\Yoshino\README.md`).
- Checked outside Revit: build 0 errors (no new warnings); console check (scratch) 21 PASS / 0 FAIL: the four Villa62
  exterior types read as exterior, an exterior 220 mm wall (max U 0.3, max 350 mm) gets Master-F / Master-Basic panels and
  computed envelope walls, never Tiger Dreamy, and 132 Tiger EX systems as CANNOT VERIFY; an interior wall still gets
  Tiger Dreamy 65; an unknown wall gets the same walls as before.
- **Not installed and not tested in Revit** (Revit was open). The running AI backend is the old one until it is restarted;
  until then the pane says "Restart the AI backend …" and the ★ guard still works from the C# rule.

### Fix a wall: Fine-tune, tabs, light title bar (2026-12-14)

User list (look and flow only; no change to calculations, rules or model writing):
- The blue "Chosen: …" line is removed (pane and Fix window); the Fine-tune card names the layer and product.
- Your wall · Options · Fine-tune · Create are folder tabs with bold text. The picked tab runs into the box holding that
  step's cards (`FolderTabs` / `FixTabBox`, FixDialog.cs). In the pane, ‹ Back and the tabs stay above the scrolling page
  (`_fixSticky`, Stages.cs), with their right edge following the scroll bar. `PressTabs` is unchanged for its other uses.
- ‹ Back (to the wall lists, and the one shown while picking a wall) has the size of one half of the Light / Dark switch
  (`SmallBackButton`, Stages.cs).
- Light look: the Assistant title bar is white with dark text (`CreateBrandHeader`). The dark look keeps the black bar.
  The black strips of the other windows (Brandbar, Header) are unchanged.
- "Explore live …" and "Climate …" are hidden everywhere (Fine-tune, the one-page layout, classic Optimise):
  `ShowWhatIfCards = false` (FixDialog.cs). The code and data stay; set it to true to bring them back.
- Fine-tune / Your new wall: every numbered layer of the drawing is listed (number, material, thickness, λ) with the
  changed layer in bold blue. Thickness is a slider (10–400 mm in 5 mm steps, same limits as the old −10 / +10) plus the
  mm box. The U-value updates when the slider is let go.
- Under the Fine-tune card: "‹ Back" (to Options) and "Create ›" (opens Create).
- Checked outside Revit: build 0 errors (no new warnings). Offline render (scratch harness, light and dark): pane Your wall,
  Options, Fine-tune (also scrolled: the tabs stay), Create, title bar. The Fix window was not re-rendered.
- Installed 2026-12-14 with `install.ps1` (0 errors) after the user closed Revit; the installed DLL has the new
  Fine-tune text. **Not yet tested in Revit.**

### Your wall / fonts / title bar (2026-12-14, later)

- ① Your wall: "Why" is hidden (`ShowWhyInWallCard = false`, FixDialog.cs; WhyInCard code kept). The blue "Checked as
  one wall with the finish walls …" note is hidden in the 3-stage view (classic view keeps it). The finish walls still count.
- Tiles: a missing value reads "CANNOT VERIFY" instead of "?", and the foot gives only the reason (no second
  "CANNOT VERIFY"), via `Tile` for every caller (U-value now, embodied carbon, …).
- Layer lists: the coloured squares are replaced by the layer number in a circle, the same style as the drawing
  (`LayerVisuals.NumberBadge`; `Swatch` now draws it, so every list that used the square changes). In the dark look the
  circle is mid grey so it shows on dark rows. Fine-tune and Your new wall list their layers as the same rows.
- One font in the whole add-in (user: "be consistent throughout the app", the materials' font): `Display`, `Mono` and
  `Serif` in SpecSynthTheme now all point to Segoe UI Variable Text (`Sans`), and the heading accent word is no longer italic.
  Spaced upper-case labels keep their spacing. Brand rule in `261122\CLAUDE.md` updated.
- Light look: the Assistant title bar has no fill and no line, so the grey ground and blue glow run under it.
- "Against …" line: always the CANNOT VERIFY beige palette; the result stays in the pill next to "Your wall".
- Checked outside Revit: build 0 errors; offline render (light and dark) of Your wall and Fine-tune.
  **Not installed yet and not tested in Revit** (Revit was open). Other windows (Material Importer, Inspection, Requirements)
  were not re-rendered after the font change.
- Installed 2026-12-14 with `install.ps1` (0 errors) after the user closed Revit. Not yet tested in Revit.

### Project / Fix look, and the FAIL-in-3D vs 0 % FAIL mismatch (2026-12-14, evening)

- **Mismatch found and fixed:** 1 · Project's status bar ("U-VALUE CHECK BY AREA") used only the max-U rule, but Check
  compliance colours walls by `CheckType(...).Overall` (all rules for the Function: U, thickness, fire, …). Villa62's
  exterior walls have no λ (0 % layers with λ), so U was CANNOT VERIFY (100 %) while the walls were red in 3D (they fail
  another rule). The bar now uses the same `CheckType(...).Overall` and is titled "CHECK BY AREA · ALL RULES", so the
  percentages and the 3D colours agree. Its PASS / FAIL / CANNOT VERIFY boxes still choose which walls Show in 3D shows.
- Hidden (code kept): "CARBON · FACING · CLIMATE" and "MORE TOOLS" folds (`ShowFoldedExtras`), "Where this wall is · read
  from Revit" (`ShowWhereBox`). The ribbon still has the tools.
- Tiles: a "–" value whose foot starts with CANNOT VERIFY (e.g. MEAN U) now reads CANNOT VERIFY too, without a unit.
- "Against …": filled like the bar's CANNOT VERIFY box (solid #B8A898, white bold), "Against" in the same style.
- Light title bar: the ASSISTANT badge has no fill or edge; the "live" badge is brand blue (was green).
- ‹ Back is inside each step's box (① → wall lists, ② ③ ④ → the step before). Only the step tabs stay fixed.
- 1 · Project / 2 · Fix a wall / 3 · Results tabs are lower (smaller padding and margins).
- Checked outside Revit: build 0 errors; offline render of 1 · Project and Your wall (light). Not yet tested in Revit;
  the mismatch fix is not yet checked against Villa62 in Revit.
- Installed 2026-12-14 21:20 with `install.ps1` (0 errors) after the user closed Revit. Not yet tested in Revit.

## 2026-12-15 · 261215 change list (PDF) + PASS / FAIL / CANNOT VERIFY colours

Source: `Desktop\261215_changes\261215_SpecSynth changes.pdf` (3 pages) and the chat answers of 2026-12-15.

Colours (one look per status everywhere)
- New `SpecSynthTheme.StatusLook(kind)` / `StatusLookFor(colour)` (TeamPanes.cs): text, fill and edge of a status, the same as
  the status badge (`CreateStatusPill` now uses it). `Tile` (pane): a PASS / FAIL / CANNOT VERIFY tile takes the badge's text,
  fill and edge (was: CANNOT VERIFY = see-through beige fill, dark text). Neutral tiles unchanged.
- "Against Project requirements" line: the CANNOT VERIFY badge colours (was solid beige, white text).
- 1 · Project headline boxes: CANNOT VERIFY badge fill / edge for neutral boxes; PASS / FAIL boxes keep their own status colours.
- Compare: "Your wall" box edge and fill follow the wall's own result (was always red).

Fix a wall
- Finish walls: a wall counts as a finish wall only if it is at most 100 mm and at most half as thick as the wall it sits on
  (LayeredWallFinder `FinishOf`). Villa62: WS_Ext_Con_150 is no longer "layer 6" of WS_Ext_Con_260.
- Graphs: the red "your wall" line (wall without U) now says "your wall 220 mm" (the line was right; it had no number).
- Optimised: only options that PASS are listed ("… THAT PASS"); the graph still shows every dot.
- Compare (tab and side-by-side window, shared `CardCells`):
  - a Similar wall is compared as YOUR wall + that catalogue wall's thickest insulation layer, in the optimiser's place
    (exterior side, between the finish wall and the core; or in place of your insulation layer). U = EN ISO 6946 only when
    every layer has λ, else CANNOT VERIFY. Fine-tune takes that layer (`simins:` choice); with no insulation layer found the
    whole catalogue wall is used as before.
  - drawing with numbers in circles (no "◂ layer 1 / layer N ▸", no thickness above it), numbered layer list as in ① Your wall
    (1..n, exterior first, the new layer highlighted).
  - checks as one line: [PASS] 340 mm  < max 350; "CATALOGUE TOTAL THICKNESS" for a whole catalogue wall; no source lines.
  - "WHY WE RECOMMEND IT" folds (closed by default). Generic options: one line "This is a generic material …".
- Tabs: every tab 11 pt bold, lower; step tabs and stage tabs have blue lines and run into a blue box; ‹ › round icons at the
  top of every tab (① ‹ = wall lists; ④ › = 3 · Results; 1 · Project and 3 · Results too).
- Header: "Material Importer" pill + SynthIA icon (opens the importer with SynthIA's chat ready, `MaterialImporterWindow.OpenWithSynthIA`)
  left of Background Light / Dark; the live badge says LIVE / OFFLINE / CHECKING… in the Light / Dark pill shape.
- ④ Create (new `CreateStep`; the old one is `CreateStepBefore1215`, used by the classic view / `NewCreateStep = false`):
  final check only (no thickness slider, no "Create wall type in Revit"); two selectable options "Change the walls in the model"
  / "Or: change the walls in an updated copy" with fold-out details; "Change the wall" below them. One Revit confirmation, then
  `RunChangeWalls` (Events/…Stages.cs): new type + swap of the placed walls of the fixed type in ONE transaction (model: Ctrl+Z
  undoes; copy: Save As first, then the same in the copy, Save). Then the project is read again, the 3D view recoloured, and
  3 · Results opens. `RunCreateType` shares `UniqueTypeName` / `LayerSummary` / `BuildNewType` (same result as before).
  CLAUDE.md: exception 3 added (user decision).
- 3 · Results: BEFORE | NOW in two columns of boxes; no "Now = / Before =" notes, no "Read the project again", no "Predicted U"
  note; new wall types drawn (section + numbered layers); one "Schedule" button (Thermal schedule and JSON stay on the ribbon).
- Schedule (new `…Schedule.cs` in Events and UI/Workflow): read-only Revit read of every placed wall type → Excel in
  `Documents\SpecSynth\Wall schedules\<model>_Wall_Schedule_<date>.xlsx`, one table per function like the reference
  (TYPE, TYPE IMAGE = section picture, ASSEMBLY DESCRIPTION exterior→interior, U-VALUE, CHECK in status colours, FIRE RATING,
  ASSEMBLY DEPTH, COMMENTS), then opened.
- Ribbon: "SpecSynth.AI Assistant" first (was "AI Spec Assistant" in the AI panel); Compliance Mode and Performance Dashboard
  moved into Developer Tools (pane links now use `Developer%DeveloperTools`, id format not verified in Revit). Light look: icons
  on a light-blue gradient tile, blue lines.
- Checked: build 0 errors; line endings unchanged per file. NOT tested in Revit (Change the wall in model / copy, Schedule
  Excel and pictures, ribbon ids, finish-wall rule on Villa62, light ribbon icons).
- Installed 2026-12-15 15:22 with `install.ps1` (0 errors). Not yet tested in Revit.

## 2026-12-15 (later) · Light title bars, CANNOT VERIFY tiles, fixed option tabs

- Light look: `SpecSynthTheme.Brandbar` no longer draws the black strip; dark text + light accent, like the assistant header.
  Applies to every window using it (Material Importer, Requirements, Compliance mode, Inspection, Thermal performance,
  Optimisation). Old strip: `BlackBrandbarInLight = true`. Dark look unchanged.
- `Tile`: a box whose value reads CANNOT VERIFY uses the CANNOT VERIFY badge look (text, fill, edge) even when the caller gave
  no colour (Mean U · exterior, Embodied carbon were dark text).
- ② Options in the pane: Similar walls · Optimised · Compare tabs sit in the fixed strip under the step tabs, so they stay
  visible while scrolling (`OptionTabs`, `_optTabsSticky`). The separate Fix window keeps them in the page.
- Checked: build 0 errors; line endings unchanged. Not tested in Revit.
- Compare: when a Similar wall is compared as your wall + its insulation and that U cannot be calculated (a layer of your wall
  has no λ), the card shows the catalogue wall's own U (the value on its dot) as "U-VALUE · CATALOGUE WALL ITSELF", checked
  against the limit, with one line saying your wall + its insulation is CANNOT VERIFY. Before: CANNOT VERIFY only.
- Installed 2026-12-15 16:07 with `install.ps1` (0 errors). Not yet tested in Revit.
- Change the wall: Revit stopped with "Can't keep elements joined" (46 errors, Villa62, walls 220 → 320 mm). The transaction now
  has a failures preprocessor (`SwapFailures`, Events/…Stages.cs): warnings hidden; errors with a resolution get Revit's own
  default resolution (Unjoin Elements) unless it would delete elements; other errors still show Revit's dialog. The done message
  says how many joins were unjoined. Still one transaction (Ctrl+Z undoes all). Build 0 errors. Not tested in Revit.
- Installed 2026-12-15 16:14 with `install.ps1` (0 errors). Not yet tested in Revit.

## 2026-12-16 · Safe-side U in the project check, values in 3 · Results

User: "I selected the wall from optimized wall with passing u-value. But the model still shows 'CANNOT VERIFY' wall color.
Change it to green as selected wall is now changed with passing walls. In the results, it should show values for before and now."

Cause: ② Fix a wall shows a safe-side U (layers without λ counted as R = 0, `OptimiseBaseline.ConservativeUValue`), while the
project check (`ReadFacts`) gave no U at all when any layer had no λ (here the finish-wall layers IPNT-001 and "Unassigned
Material"). So the new wall passed in ② but showed CANNOT VERIFY in the model, and the Results tiles had no numbers.

- `ModelWallFacts.UValueUpperBound` (new): filled in `ReadFacts` only when the exact U can't be calculated and at least one
  layer has a λ. Rsi 0.13 + Σ d/λ (layers with λ only) + Rse 0.04, rounded UP to 0.001. The exact U is unchanged.
- `QueryCheckRules.Check`, max U: exact U as before. Without it, safe-side U ≤ limit → PASS (the real U is the same or lower);
  safe-side U above the limit → CANNOT VERIFY (as before). Model value "≤ x W/m²K", evidence says how it was calculated.
  This is shared by the 3D colours, 1 · Project's check-by-area bar, ② and the Schedule, so they all agree.
- 3 · Results: Before / Now "Mean U" use `ProjectInsightsCalc.AreaWeightedUSafeSide` (new; `AreaWeightedU` unchanged for its
  other callers) and show "≤ x" with "safe side" in the foot when a safe-side U was used.
- 1 · Project type cards and the Schedule's U column show "≤ x (safe side)" instead of CANNOT VERIFY when only the safe-side U exists.
- Checked: build 0 errors; line endings and BOMs unchanged (no `\r\r`). No test project. Not tested in Revit.
- Installed 2026-12-16 00:48 with `install.ps1` (0 errors). Not yet tested in Revit.

## 2026-12-16 · ④ Create: change only the walls selected in Revit

User (green walls = all 63 walls of WS_Ext_Con_150, not only the walls they meant): "Yes, add that option".

- ④ Create › Change the walls: new "WHICH WALLS" switch: "All walls of this type" (default, unchanged behaviour) or
  "Only walls selected in Revit" (`_changeWhich`, FixDialog.cs). Works with both "in the model" and "in an updated copy".
- Revit side (`RunChangeWalls`, Events/…Stages.cs): the selection is read before Save As (ids stay the same in the copy). Only
  selected walls of the fixed type change; a selected finish wall counts for its core wall (`LayeredWallIndex.CoreOf`); walls of
  other types are left out and counted. No selection / nothing matching → message, nothing changed. The confirm dialog and the
  done message say how many of the type's walls change and that the others keep their type.
- `RequestChangeWalls(spec, inCopy, done)` kept (= all walls); new overload with `onlySelected`.
- CLAUDE.md exception 3 got a line for this.
- Checked: build 0 errors; line endings unchanged. Not tested in Revit.
- Installed 2026-12-16 01:08 with `install.ps1` (0 errors). Not yet tested in Revit.
- Fix (user: "change button does not work", message "No wall is selected in Revit"): with "Only walls selected in Revit" the
  pane now has a step button "Use the walls selected in Revit" (reads Revit's selection with `RequestReadSelection`, shows the
  count). Change the wall stays disabled until walls were taken, and sends those ids (`RequestChangeWalls(…, ids, …)`); the
  handler still keeps only walls of the fixed type (finish walls → their core). Build 0 errors. Not tested in Revit.
- Installed 2026-12-16 01:16 with `install.ps1` (0 errors). Not yet tested in Revit.
- Changed again (user: "under fix a wall, we have already selected walls that needs to be changed … the selecting 'which walls'
  item is not necessary"): the WHICH WALLS switch and "Use the walls selected in Revit" button are removed. "Fix this wall" on a
  Fix-first row (type + facing, e.g. "faces W · 19 walls") passes that row's wall ids (`FixType(t, ids, label)` →
  `_pendingFixIds` → `UseWall` sets `_fixWallIds`). ④ Create's option texts say how many walls change and that the other walls
  of the type keep their type; Change the wall sends those ids (handler unchanged: keeps only walls of the fixed type). A wall
  opened from the whole-type list or picked in a view = all walls of the type, as before. Build 0 errors. Not tested in Revit.
- Installed 2026-12-16 01:26 with `install.ps1` (0 errors). Not yet tested in Revit.

## 2026-12-16 · 3 · Results: Before / Now cards

User: "it is difficult to compare Before and Now. enlarge the text, and divide each one so that visually it is more clear which
row is before and which row is for now"; "omit BEFORE->NOW"; "Remove 'IF YOU SWAP PASSES U' and 'IF YOU SWAP MEAN U'";
"write U-value, not only 'U'".

- `RenderResultsStage`: the two-column tile stack is replaced by one card per measure (`CompareCard`, Stages.cs): title
  ("AREA THAT PASSES THE U-VALUE RULE", "MEAN U-VALUE · EXTERIOR WALLS"), then a BEFORE box ← → NOW box, value 28 px, labels
  12.5 px, foot 11 px. A missing value reads CANNOT VERIFY in the badge look; NOW gets the PASS look when it is better.
- Removed: the "BEFORE → NOW" heading and the two "IF YOU SWAP" tiles (`Projected` is kept, now unused).
- Build 0 errors; line endings unchanged. Not tested in Revit.
- Installed 2026-12-16 01:41 with `install.ps1` (0 errors). Not yet tested in Revit.

## 2026-12-16 · Finish walls stay with their wall after "Change the wall"

User (Villa62 copy, changed walls only partly teal, rest beige): "revit model still have issue of the color. change the whole
composition of walls shown in 'your new wall'".

Cause: the new type is thicker, so the core wall grows into the thin finish walls on its faces (the finish walls are not moved:
SpecSynth only changes the type). `LayeredWallIndex.Touch` needed the faces on the same plane (±15 mm), so these finish walls
were no longer part of the core wall: read and coloured as walls of their own (CANNOT VERIFY, beige), hiding the teal core.

- `LayeredWallIndex.Overlapping` (new, Services/LayeredWallFinder.cs): two parallel walls (or two on the same circle) whose
  thicknesses overlap by more than 15 mm, and that overlap along the wall as in `Touch`, count as touching. Only used when
  `Touch` finds nothing; the finish-wall rules (≤ 100 mm, ≤ half the core) are unchanged. So the whole composition (finish walls +
  new core) is read, checked and coloured as one wall again, as drawn in "Your new wall".
- Not changed: the finish walls still overlap the thicker core in the Revit geometry (moving walls is a model edit SpecSynth
  does not make). Build 0 errors. Not tested in Revit.
- 3 · Results, mean U-value card (user: "for the result for the u-value, can you show less than the requirement of 0.3?"): the
  title adds "REQUIREMENT ≤ 0.3 W/m²K" (the exterior max-U limit of the chosen rules; all walls: only when exterior and interior
  limits are the same), and each box's foot starts with "below / above the requirement of 0.3 W/m²K" (safe side above: "may be
  lower"). NOW is teal when it is at or below the requirement. Build 0 errors. Not tested in Revit.

## 2026-12-16 · "0.247 < 0.3" instead of "PASS · max 0.3"; Results text size

User: "Text is bit too large. keep the same text size as shown in Fine-tune, create tab." and "Fine-tune, create tab, show
U-value New 0.247 is less than symbol 0.3 instead of saying 'PASS max 0.3', same for other tabs. Wall should be listed
similarly; 340mm less than symbol 350mm."

- `VsLimit(value, limit, fmt)` (new, SpecSynthWorkflowPane.cs): "0.247 < 0.3", "340 < 350", "0.3 = 0.3" (sign from the value
  as shown). The box colour (teal / red / beige) still gives PASS / FAIL / CANNOT VERIFY.
- Used in: ③ Fine-tune / ④ Create tiles "U-VALUE NEW" ("0.247 < 0.3 W/m²K · now …") and "WALL" ("340 < 350 mm · now 220");
  ① Your wall "U-VALUE NOW" and "THICKNESS" (was "PASS/FAIL · your max …"); embodied carbon tiles (was "PASS/FAIL · max 510";
  CANNOT VERIFY unchanged); catalogue-wall detail tiles `LimitText` (was "PASS · limit ≤ x"); 3 · Results mean U-value foot
  (was "below the requirement of 0.3 W/m²K").
- 3 · Results `CompareCard`: Tile's text sizes (label Tiny, value 20 px, unit 11, foot 9.5, title 11), was 12.5 / 28 / 13 / 11 / 13.
- Build 0 errors; line endings unchanged. Not tested in Revit.
- Installed 2026-12-16 01:54 with `install.ps1` (0 errors): finish-wall overlap, requirement on the U-value card, "0.247 < 0.3" texts, Results text size. Not yet tested in Revit.

## 2026-12-16 · 3D colours follow the U-value rule (after "Change the wall")

User (Villa62 copy after "Change the walls in an updated copy"): changed walls (U ≤ 0.248 < 0.3, Results NOW 15 % passes) stayed
beige in the 3D view; then "i intentionally selected failing wall but it does not show red" (U ≤ 0.449).

Cause (two parts, both reading as designed, not a failed swap):
- The 3D colours used ALL chosen rules per wall type (`CheckType(...).Overall`: U-value, thickness, fire, sound/TLD, mass). Revit
  gives no fire / sound / mass values for these walls, so any such rule is CANNOT VERIFY and the whole wall turned beige, even when
  its U-value passes. 3 · Results and the 1 · Project U bar count only the U-value rule, so the two disagreed.
- U ≤ 0.449: only the URSA layer has a λ; the other layers count as R = 0, so 0.449 is the worst case. The real U may be below
  0.3, so the honest result is CANNOT VERIFY (beige), not FAIL. User: "Keep CANNOT VERIFY". Unchanged.

Change (user: "Yes, U-value only"):
- `ColourStatus(facts, req)` (new, SpecSynthWorkflowPane.Groups.cs): where a max-U rule applies to the type's Function, the status
  of that rule alone (same `QueryCheckRules.Check` with the U limits as 3 · Results `Snapshot`); where none applies (e.g. interior
  walls), all rules as before.
- Used for: Show3D colours (Groups.cs), "Show in model" on Fix-first rows and wall-type rows (colour of the shown walls), and the
  1 · Project "CHECK BY AREA" bar that chooses the 3D walls (title now "CHECK BY AREA · U-VALUE RULE"; was "· ALL RULES", 2026-12-14),
  so the bar's areas and the coloured walls still agree.
- Not changed: the per-type rule list (✓ / ✕ / ? per rule), row badges, which rows 2 · Fix a wall lists (still all rules), and the
  safe-side U rule. Build 0 errors; line endings kept (Groups.cs LF, Stages.cs CRLF). Not tested in Revit.
- Installed 2026-12-16 with `install.ps1` (0 errors). Not yet tested in Revit.

## 2026-12-16 · Safe-side U above the limit = FAIL (red)

User (Villa62 copy, wall changed on purpose to URSA PUREONE 40 mm, U ≤ 0.743): "i change the wall with failing value to check if the
wall changes to red. but it does not change to red color. please fix". (This reverses the earlier answer "Keep CANNOT VERIFY" in
the section above.)

- `QueryCheckRules.UpperBound` (Services/QueryModelCheck.cs): safe-side U (layers without λ counted as R = 0) above the max-U limit
  → FAIL (was CANNOT VERIFY): the wall is not shown to meet the limit. Evidence adds: "FAIL on the safe side … The real U may be
  lower; give every layer a λ for the exact check." ≤ limit → PASS as before; no λ at all → CANNOT VERIFY as before.
- Effects: such walls are red in the 3D view and in every list that uses the check (wall-type rows, Fix-first rows, schedule).
  Fix-first row text for them: "U ≤ 0.743 > 0.3 W/m²K (safe side: …; the real value may be lower)" (was "FAIL on a rule other
  than U"). They rank after rows with an exact U (no W/K excess is computed from a safe-side U).
- 3 · Results mean U-value card: NOW above the requirement gets the FAIL (red) look (was neutral).
- Build 0 errors; line endings / BOM kept (QueryModelCheck.cs LF + BOM, Groups.cs LF, Stages.cs CRLF). Not tested in Revit.
- Installed 2026-12-16 with `install.ps1` (0 errors). Not yet tested in Revit.

- 2026-12-16: the "N MORE CATALOGUE SYSTEMS · CANNOT VERIFY" card (Tiger EX) is hidden in Fix a wall (user request). Switch: `ShowUnplacedCatalogueCard` in `SpecSynthWorkflowPane.FixDialog.cs`. The data in `data\Yoshino` and the backend `function.unplaced` block are unchanged.
