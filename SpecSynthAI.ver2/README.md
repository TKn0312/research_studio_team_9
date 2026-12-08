# SpecSynth AI.ver2 — Revit 2027 add-in

SpecSynth.AI links manufacturer product data (catalogues, datasheets) to Revit wall types: ask for a wall in plain language,
check the model against project or building-code (CTE) requirements, and optimise a wall's insulation. Every value carries
its source; checks say only **PASS / FAIL / CANNOT VERIFY**. SpecSynth does **not** draw or change model geometry.

ver2 is the cleaned IAAC Research Studio Team 9 plug-in (base `a18cf53`) plus the AI Spec Assistant and the companion app
from the team repo (`iaac-maai/research_studio_team_9`, last synced `aa7a1b4`, 2026-12-03). It installs **next to** the
team add-in, with its own ribbon tab **"SpecSynth AI.ver2"**.

---

## Repository structure

```text
SpecSynthAI.ver2/
├── README.md                     this file
├── CLEANUP_NOTES.md              change log: every change, why, and what was tested
├── install.ps1                   build + install into Revit 2027 (run with Revit closed)
├── make_share_package.ps1        builds the teammate zip  →  ..\share\SpecSynthAI_ver2_<date>.zip
├── share_package/                teammate installer + README that go into that zip
│                                 (Install.cmd, Setup-AI-Assistant.cmd, Install-SpecSynthAI-ver2.ps1)
├── SpecSynthAI.slnx              solution (the three C# projects below)
│
├── SpecSynthAI/                  the Revit add-in  →  SpecSynthAI.ver2.dll
│   ├── App.cs                    ribbon tab, buttons, dockable panes
│   ├── Commands/                 one class per ribbon button
│   ├── Providers/                dockable panes (Assistant, Companion)
│   ├── Events/                   Revit ExternalEvent handlers (check, colour, link, pick wall)
│   ├── Services/                 catalogue, requirements (project / CTE), model check, optimiser runner,
│   │                             backend + companion clients
│   ├── UI/                       windows and panes (Performance / Compliance, Material Importer, …)
│   │   └── Workflow/             AI Spec Assistant: Ask → Results → Assembly → Model → Optimise,
│   │                             cluster map (PCA / UMAP / t-SNE), optimise chart
│   ├── AssemblyOptimisation/     optimisation models, mappers, validators
│   ├── Models/  Requirements/    data models, requirement rules
│   └── *.json                    bundled seed data and default settings
│
├── 01_Thermal_Engine/            layer-by-layer U-value engine (with Rsi / Rse) →  ThermalEngine.ver2.dll
├── ThermalEngine.UI/             performance dashboard window            →  ThermalEngine.UI.ver2.dll
│
├── AiBackend_ver2/
│   └── api.py                    thin layer over the team backend (v3.0 catalogue query, /api/last-query,
│                                 /api/cluster-map with PCA / UMAP / t-SNE views)
│
├── Optimisation/                 Python optimisation engines (standard library only)
│   └── 05_Research_Experiments/
│       ├── 04_Integration/       run_optimisation.py: NSGA-II "generic insulation" engine
│       └── 05_Catalogue_Optimisation_Integration/   catalogue-product engine
│
├── ProductCatalogue/master-1.0/  master product catalogue (Material Importer default)
└── verification_2026-12-02/      evidence that the 2 Dec reorganisation changed no results
```

### What ver2 uses from outside this folder (one copy each, never duplicated)

| Path (next to this folder) | Used for |
|---|---|
| `..\SpecSynthAI.ver1\SpecSynthAI_Backend\` | Team backend source (read-only GitHub clone): v3.0 catalogue, clusters, **companion app** (`companion_app.py`, by the team). `install.ps1` deploys it next to the add-in. |
| `..\Team9_AI_Backend\.venv` | Python 3.12 environment for the backend and companion (linked, not copied) |
| `..\data\CTE_Dataset\` | Spanish building code (CTE DB-HE) U-limits and climate zones for "Requirements from: Building code" |

---

## Install / update

Close Revit, then:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

Needs the .NET 10 SDK. Installs to `%APPDATA%\Autodesk\Revit\Addins\2027\SpecSynthAI_ver2\` and deploys the AI backend there.
Machine paths (Python, optimisation folder, catalogue) are in `specsynth_settings.json` in that folder.

**After every `git pull`:** close Revit and run `install.ps1` again, from the repository root:

```powershell
powershell -ExecutionPolicy Bypass -File .\SpecSynthAI.ver2\install.ps1
```

Web product search (Assistant) uses your own `GEMINI_API_KEY`; set it as a user environment variable. Never commit it.

### Package for teammates (no .NET SDK needed on their side)

```powershell
powershell -ExecutionPolicy Bypass -File .\make_share_package.ps1
```

Teammates unzip, double-click `Install.cmd` (Revit closed), then once `Setup-AI-Assistant.cmd` for the
AI Assistant + Companion (downloads the Python packages, Python 3.12 or `uv` needed).

## Run

| What | How |
|---|---|
| Add-in | Revit 2027 → tab **SpecSynth AI.ver2** |
| AI backend (Assistant) | `..\Team9_AI_Backend\Start-AI-Backend.cmd` (http://127.0.0.1:8000), or "Start AI Backend" in the pane |
| Companion website | Ribbon **AI → Companion** opens it in the browser (starts it if needed); ▾ → **Companion in Revit** shows it in a panel. Or `..\Team9_AI_Backend\Start-Companion-App.cmd` (http://127.0.0.1:8501). Local only. |

## Troubleshooting

**"no /api/web-product-search route" (or another missing `/api/...` route).** An old Python backend is still
running on port 8000 and answers instead of the updated one. Stop it, then start the backend again:

```powershell
Get-NetTCPConnection -LocalPort 8000 -State Listen | ForEach-Object { Stop-Process -Id $_.OwningProcess -Force }
```

Then click **Start AI Backend** in the Assistant pane (or run `Start-AI-Backend.cmd`). If the route is still missing,
close Revit and re-run `install.ps1` (see "After every `git pull`").

## Ribbon

| Panel | Buttons |
|---|---|
| Check | Inspect Element · Wall Performance · Compliance Mode · Performance Dashboard |
| Project | Project Requirements · Material Importer |
| Export | Thermal Schedule · Project Walls |
| AI | AI Spec Assistant · Companion (website / in Revit) |
| Developer | test and research tools |

## Rules (from the team's `AGENTS.md` and the studio `CLAUDE.md`)

- Every value needs an evidence link; units are explicit; checks say only PASS / FAIL / CANNOT VERIFY.
- Threshold and product data are not changed without asking. No duplicate datasets.
- SpecSynth never draws Revit models.
- Never break existing features: extend, keep old routes, rebuild and re-test after each change (see `CLEANUP_NOTES.md`).
- Team files (`AiAssistantPane.cs`, `AiBackendClient.cs`, `OpenAiAssistantCommand.cs`, the team `api.py`,
  `companion_app.py`) are kept unchanged.

## Status (2026-12-03)

Built with 0 errors and tested in Revit 2027: Assistant steps 1–5, requirements from question / project / CTE,
optimise, cluster map PCA / UMAP / t-SNE, Companion (website and panel). Not tested in Revit: the interior-wall CTE
limit (test model has no interior walls). Details and earlier results: `CLEANUP_NOTES.md`.
