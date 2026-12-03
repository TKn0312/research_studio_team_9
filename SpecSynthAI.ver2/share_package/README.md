# SpecSynth AI.ver2 for Revit 2027

This is a cleaned-up, easier-to-use version of the Team 9 SpecSynth AI plug-in. It installs **next to** the original plug-in, with its own ribbon tab called **"SpecSynth AI.ver2"**, so you can keep both.

## Install (about 1 minute)

1. **Unzip** the whole folder somewhere, such as Desktop. Don't run it from inside the zip.
2. **Close Revit.**
3. Double-click **`Install.cmd`**.
   - If Windows SmartScreen says "Windows protected your PC", click **More info → Run anyway**.
     The plug-in isn't code-signed. That's normal for a student project.
4. Start Revit 2027 and open the **SpecSynth AI.ver2** tab.
   If Revit asks about an unsigned add-in, choose **Always Load**.
5. **Optional, once: AI Spec Assistant + Companion website.** Double-click **`Setup-AI-Assistant.cmd`**.
   It downloads the AI's Python packages (about 2–4 GB, 10–20 minutes, needs internet). Revit can stay open.
   Everything else in the tab works without this step.

## What's in the tab

| Button | What it does |
|---|---|
| **AI → AI Spec Assistant** | Ask for a wall in plain words → matching catalogue walls → details → check your model → optimise a wall. Click **Start AI Backend** in the pane first. |
| **AI → Companion** | Opens the team's Technical Companion website in your browser (cluster map UMAP / t-SNE / PCA, Pareto, database). The **▾** arrow shows it inside Revit instead. |
| Check, Project, Export | Wall performance, compliance colours, requirements, Material Importer, schedules (as before) |

In steps 4–5 of the Assistant, **Requirements from** can be *My question*, *Project* or *Building code* (Spanish CTE DB-HE:
choose province + altitude → climate zone → wall U-limits, each with its table, page and PDF link).

## What you need

- **Revit 2027.**
- **Python 3.8 or newer**, but only for **Optimisation**. The engine uses only the
  standard library, so you don't need to `pip install` anything. The installer finds Python by itself.
  If it says "No Python found", install Python from python.org and run `Install.cmd` again.
  You can also point it to a specific Python:
  `powershell -ExecutionPolicy Bypass -File .\Install-SpecSynthAI-ver2.ps1 -Python "C:\path\to\python.exe"`
- **For the AI Assistant + Companion only:** Python **3.12** (or the `uv` tool, which fetches it by itself).
  Get it from python.org and tick "Add python.exe to PATH". Newer Pythons (3.14+) don't work with all AI packages yet.
  PDF datasheet extraction also needs a Gemini API key (typed into the Assistant pane).

## What's included

| Folder | Contents |
|---|---|
| `addin\` | The built plug-in (`SpecSynthAI.ver2.dll`) and its libraries, with the **master-1.0 product catalogue** in `ProductCatalogue\master-1.0` |
| `Optimisation\` | The Python optimisation engine (`05_Research_Experiments\04_Integration\run_optimisation.py` and the catalogue engines) |
| `AI_Backend\` | The team's AI backend: v3.0 catalogue (4,984 walls, 255 products), clusters, PDF staging, and the **Companion** website (`companion_app.py`) |
| `data\CTE_Dataset\` | The three CTE tables the add-in reads (U-limits, climate zones, document sources) |

The installer copies everything to `%APPDATA%\Autodesk\Revit\Addins\2027\SpecSynthAI_ver2\`.
It also writes `specsynth_settings.json` there, with the paths for your computer.
The AI backend goes to `...\SpecSynthAI_ver2\SpecSynthAI_Backend\`. Everything runs on your computer only (127.0.0.1).

## Update or uninstall

- **Update:** unzip the new version and run `Install.cmd` again with Revit closed. The AI setup is kept (no need to run it again).
- **Uninstall:**
  `powershell -ExecutionPolicy Bypass -File .\Install-SpecSynthAI-ver2.ps1 -Uninstall`

## Troubleshooting

| Problem | Fix |
|---|---|
| The tab doesn't appear | Make sure you closed Revit before installing. Check that `SpecSynthAI_ver2.addin` exists in `%APPDATA%\Autodesk\Revit\Addins\2027\`. |
| "Could not load file or assembly" / blocked DLL | Run `Install.cmd` again. It unblocks the downloaded files. |
| Optimisation says "PythonExecutable is not set" | Install Python 3.8+ and run `Install.cmd` again. |
| Assistant says the backend is offline | Run `Setup-AI-Assistant.cmd` once, then click **Start AI Backend** in the pane. The first start builds the search index (about a minute). |
| Companion says "did not answer in time" | Same as above: the Companion needs the AI setup. |
| "CTE dataset not found" | Run `Install.cmd` again (it installs the CTE tables and sets `CteDatasetPath`). |
| The Material Importer shows a different catalogue | Leave `ProductDatasetPath` in `specsynth_settings.json` empty to use the bundled master-1.0. |
