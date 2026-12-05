# <PluginName>

> Template. Copy this folder to `plugins/<revit|grasshopper|python>/<PluginName>/`, fill every section, and delete the sections for other plugin types. Guide: `docs/PLUGIN_INTEGRATION.md`.

## 1. What it does

One paragraph: what problem it solves, for whom, and what it outputs.
Compliance results use only PASS / FAIL / CANNOT VERIFY (see `AGENTS.md`).

## 2. Version and owner

- Version: 0.1.0 (also in `plugin.json`; history in `CHANGELOG.md`)
- Owner: <name, GitHub user>
- Status: prototype / tested in host / stable

## 3. Requirements

| Software | Version | Notes |
|---|---|---|
| e.g. Revit / Rhino + Grasshopper / Python | 2027 / 8 / 3.11 | |
| .NET SDK | 10 | Revit add-ins only |

External dependencies (other plugins, services, datasets from `docs/DATASETS.md`):

- ...

## 4. Install

```powershell
# exact commands, relative to the repository root
```

## 5. Configure

Copy `config.example.json` to `config.local.json` (ignored by git) and set:

| Key | Meaning | Default if missing |
|---|---|---|
| `python_exe` | Python to run scripts | `%USERPROFILE%\...` or CANNOT VERIFY |

API keys: environment variables only (e.g. `GEMINI_API_KEY`). Never in files that are committed.

## 6. Run (entry point)

- Revit: ribbon tab "<Tab>" → panel → button
- Grasshopper: tab "<Tab>" → component "<Name>"
- Python: `python -m <package> --help`

## 7. How to verify it works

Steps plus the expected result, e.g. "open `samples/test.rvt`, click X, expect 3 PASS / 1 FAIL". Automated tests: `tests/`.

## 8. Uninstall

```powershell
# exact commands
```

## 9. Known limitations

- ...

## 10. Not tested

- ...

---

### Revit add-in details (delete if not Revit)

- Revit version: 2027. Target framework: `net10.0-windows`.
- Revit API references: `RevitAPI.dll`, `RevitAPIUI.dll` (`Private=false`, never committed).
- Manifest: `<PluginName>.addin`, AddInId `<new GUID>`, FullClassName `<Namespace.App>`.
- Build: `dotnet build -c Release`.
- Install path: `%AppData%\Autodesk\Revit\Addins\2027\`.
- Other DLLs: ...
- Backend services called: URL / port / how to start them.
- Settings location: ...

### Grasshopper details (delete if not Grasshopper)

- Rhino / Grasshopper version: ...
- Type: `.gha` / `.ghuser` / `.gh` with script components.
- Required plugins: ... (with versions)
- Install: copy to `%AppData%\Grasshopper\Libraries\<PluginName>\` and unblock.
- Component tab / category: ...
- Sample file: `samples/<PluginName>_demo.gh`

### Python details (delete if not Python)

- Python version: ...
- Environment: `python -m venv .venv`, `.\.venv\Scripts\Activate.ps1`, `pip install -r requirements.txt`
- Entry point: ...
- Datasets read: ...
- API (if a server): port ..., routes ..., example call ...
