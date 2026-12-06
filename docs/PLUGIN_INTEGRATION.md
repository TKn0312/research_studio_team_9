# Adding a plugin to the team repository

Use this guide when you have built a Revit add-in, a Grasshopper plugin, a Python tool or any other component on your own and want to put it into `research_studio_team_9`. The goal: a teammate clones the repo, follows your README and it runs. Nothing else in the repo breaks.

## Where plugins go

New plugins go in `plugins/<type>/<PluginName>/`:

```text
plugins/
├── _template/            ← copy this to start
├── revit/<PluginName>/
├── grasshopper/<PluginName>/
└── python/<PluginName>/
```

Use a unique `<PluginName>` without spaces, for example `SpecSynthDaylight`.

Existing components stay where they are for now: `SpecSynthAI/` (team add-in), `SpecSynthAI.ver2/` (ver2 add-in), `SpecSynthAI_Backend/` (AI backend), `06_AI_Performance_Engine/` (thermal engine). Their install scripts use those paths. Moving them is a separate, agreed step (see `README.md` → "Repository structure").

## What every plugin folder must contain

Start by copying the template:

```powershell
robocopy .\plugins\_template .\plugins\revit\MyPlugin /E
```

| # | Item | File |
|---|---|---|
| 1 | Unique folder | `plugins/<type>/<PluginName>/` |
| 2 | Source code | `src/` (or the project files at the top) |
| 3 | Description, install, configure, test, limits | `README.md` (fill every section of the template) |
| 4 | Dependencies | `requirements.txt` / `environment.yml` (Python), the `.csproj` `PackageReference`s (.NET), a list in README (Grasshopper) |
| 5 | Facts the validator reads | `plugin.json` (name, type, version, owner, entry point, host versions) |
| 6 | Settings example | `config.example.json` (real settings file is ignored by git: `*.local.json`) |
| 7 | A way to check it works | `tests/` or a "How to verify" section with expected output |
| 8 | Version history | `CHANGELOG.md`, or a "Version" section in README |

Never commit: `bin/`, `obj/`, `.venv/`, `__pycache__/`, `*.pdb`, API keys, your own absolute paths.

## Rules that keep plugins from breaking each other

1. **Only touch your own folder.** If you need to change shared code (backend, thermal engine, datasets), make a separate PR and tell the owner.
2. **No absolute paths.** Find files relative to the plugin (C#: `Path.GetDirectoryName(typeof(App).Assembly.Location)`; Python: `Path(__file__).resolve().parent`). For machine-specific things (Python path, data folder), read an environment variable or a `*.local.json` file and fall back to `%USERPROFILE%`. If it is missing, report CANNOT VERIFY. Never guess a default.
3. **Own names.** Each Revit add-in has its own `AddInId` GUID, ribbon tab name and dockable-pane GUIDs. Each Python service uses its own port (document it in `plugin.json`).
4. **Own environment.** Python plugins use their own `.venv` (or Conda env) made from `requirements.txt`. Don't install packages into a teammate's environment.
5. **Data by reference.** Read shared datasets from where they are listed in `docs/DATASETS.md`. Don't copy them into your plugin folder.
6. **No nested repositories.** Copy without `.git` (see `docs/GIT_WORKFLOW.md` §3). If your plugin must keep its own repo, ask the team about a submodule. Never commit a folder that contains `.git`.

## Extra README sections by plugin type

### Revit add-in

- Revit version(s) (e.g. 2027) and .NET target (`net10.0-windows`).
- Revit API references: `RevitAPI.dll`, `RevitAPIUI.dll` from `C:\Program Files\Autodesk\Revit 2027\` with `Private=false` (never commit these DLLs).
- `.addin` manifest: file name, `AddInId` GUID, `FullClassName`, `Assembly` path. Put a template manifest in the folder. The install script writes the real one to `%AppData%\Autodesk\Revit\Addins\2027\`.
- Build: `dotnet build -c Release`.
- Install / uninstall: a script (`install.ps1` / `uninstall.ps1`) that copies the build and the manifest. Revit must be closed.
- Other DLLs the add-in needs (NuGet packages are restored by the build; any other DLL must be listed and explained).
- Backend or Python services it calls: URL, port, how to start them.
- Where its settings live (e.g. `%AppData%\SpecSynthAI\...`).

### Grasshopper plugin

- Rhino version (7 / 8) and Grasshopper version.
- Type: `.gha` (C# component library), `.ghuser` / cluster, or a `.gh` definition with Python 3 / C# script components.
- Plugins it depends on (Ladybug, Human, Elefront …) and their versions.
- Python packages (Rhino 8 Python 3: `# r: package` lines at the top of the script) or .NET packages.
- Install: copy to `%AppData%\Grasshopper\Libraries\<PluginName>\`, or use the Rhino Package Manager. Unblock downloaded `.gha` files (right-click → Properties → Unblock).
- Component category / tab name, and a sample `.gh` file in `samples/`.

### Python plugin / service

- Python version (e.g. 3.11).
- Environment: `python -m venv .venv`, `.\.venv\Scripts\Activate.ps1`, `pip install -r requirements.txt` (or `conda env create -f environment.yml`).
- Entry point: `python -m <package>` or `python main.py`, and its command-line options.
- Datasets it reads (link to `docs/DATASETS.md`) and config files.
- API endpoints if it is a server: port, routes, a `curl` / `Invoke-RestMethod` example.
- Secrets: read from environment variables (e.g. `GEMINI_API_KEY`) or a `.env` file that is ignored by git. Provide `.env.example`.

## Integration checklist (copy into your PR description)

```text
- [ ] Plugin is in plugins/<type>/<PluginName>/ and touches no other folder
      (or the other changes are listed and agreed with their owners)
- [ ] README.md: all template sections filled
- [ ] plugin.json filled (version, owner, entry point, host versions)
- [ ] Dependencies listed (requirements.txt / environment.yml / csproj / README)
- [ ] No .git folder inside the plugin; no bin/obj/.venv/__pycache__ committed
- [ ] No absolute paths (C:\Users\..., D:\...) and no keys in the code
- [ ] .\tools\validate_repo.ps1 shows no FAIL
- [ ] Tested from a fresh clone: build + install + run once (say in which host and version)
- [ ] Other plugins still build (dotnet build .\SpecSynthAI\SpecSynthAI.csproj -c Release) and were not changed
- [ ] What was NOT tested is written here
```

## Steps

1. Branch: `git switch -c feature/add-<pluginname>` (see `docs/GIT_WORKFLOW.md` §2).
2. Copy the template, then copy your code in with Robocopy (`/XD .git bin obj .venv __pycache__`).
3. Fill `README.md` and `plugin.json`. Replace absolute paths.
4. `git status --short`, `git diff --staged --stat`, `.\tools\validate_repo.ps1`.
5. Commit, push to your fork, open a PR with the checklist above.
6. After merge: clone fresh, follow your own README and run it once.
