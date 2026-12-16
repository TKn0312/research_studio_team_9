# AGENTS map

How this repository is laid out, for people and for coding agents. Read this before changing anything.

## Folders

| Path | What it is | Notes |
|---|---|---|
| `SpecSynthAI.ver2/` | The Revit 2027 add-in (tab "SpecSynth AI.ver2"). C# solution `SpecSynthAI.slnx`, `install.ps1`, `make_share_package.ps1` | The app. Keep its folder name and position: `install.ps1` finds `..\SpecSynthAI_Backend` and `..\data` next to it |
| `SpecSynthAI.ver2/SpecSynthAI/` | Add-in project: commands, UI panes, services | |
| `SpecSynthAI.ver2/01_Thermal_Engine/`, `ThermalEngine.UI/` | U-value engine and its UI, referenced by the add-in | |
| `SpecSynthAI.ver2/AiBackend_ver2/` | ver2 layer over the team AI backend | |
| `SpecSynthAI.ver2/Optimisation/` | Python optimisation engine (`ResearchProjectRoot`) | |
| `SpecSynthAI.ver2/ProductCatalogue/` | JSON product catalogue built into the add-in | |
| `SpecSynthAI_Backend/` | Python AI backend (`api.py`, port 8000) and Streamlit Companion (`companion_app.py`, port 8501) | Copied to the install folder by `install.ps1` |
| `data/CTE_Dataset/` | Spanish building code (CTE DB-HE) tables | Read for "Requirements from: Building code" |
| `data/Yoshino/` | Yoshino wall data and `section_drawings/` | Drawings installed next to the add-in |
| `docs/` | `GIT_WORKFLOW.md`, the README images in `assets/`, presentations in `presentation/` (final deck: `final_2026-12-16/`) | Large files (`.pptx`, `.mp4`); don't edit, add a new dated folder |
| `tools/validate_repo.ps1` | Read-only PASS / WARNING / FAIL check | Run before every pull request |
| `requirements.txt` | Points to `SpecSynthAI_Backend/requirements.txt` | |

## Rules

- Never push to `main`: branch, run `.\tools\validate_repo.ps1`, open a pull request (`docs/GIT_WORKFLOW.md`).
- Do not move or rename `SpecSynthAI.ver2/`, `SpecSynthAI_Backend/` or `data/`: the install scripts use these relative paths.
- No API keys, `.env` files or personal paths (`C:\Users\<name>\...`) in commits.
- After a pull: close Revit, run `SpecSynthAI.ver2\install.ps1` again.
- Older versions, research pipelines and Revit models were removed in December 2026; they are in the git history.
