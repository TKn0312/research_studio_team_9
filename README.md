# SpecSynth AI

**AI-powered Construction Product Intelligence and Design Verification**

From manufacturer product information to evidence-based building design decisions.

SpecSynth AI is being developed as part of the IAAC Master's programme, Research Studio — Smart Construction, exploring the application of AI, BIM and computational methods to improve decision-making in the Architecture, Engineering and Construction industry. The
current prototype connects Revit wall-layer information to a local JSON
product catalogue, applies an explicit material-to-product mapping,
checks a product property against a configured threshold, and exports a
thermal schedule to Excel.

> **Prototype status:** This is a research/demo prototype, not a
> certified compliance tool. The current workflow uses hardcoded
> mappings and deterministic rules; AI-assisted product matching is
> planned, not implemented.

Operable Futures: AI Systems for AEC · Research Studio: Smart Construction · MaAI01 · IAAC 2026/27 · **Team 9**

**Stop non-compliant products reaching the spec.** SpecSynth AI extracts manufacturer data into material schedules, validates it against project requirements and links every value to its evidence.

## Team

- Fawad Saleem
- Soumyajyoti Datta
- Kazuko Nakao

## AEC stage

**Procurement & Off-Site Manufacturing** (materials, suppliers, prefabrication, logistics)

## Problem brief

Construction product information is fragmented across manufacturer catalogues, technical datasheets and BIM models. Architects must manually interpret product specifications, connect them to building elements, verify project requirements and evaluate their impact on building performance.

BIM models are geometrically precise but are often populated with unverified, disconnected product data. A Revit wall can carry "Generic Wall Insulation, U-value: undefined" while the manufacturer's PDF states a specific product with λ = 0.020 W/(m·K). Checking these values by hand against project requirements is slow and error-prone, and specification errors are a major driver of design rework.

- **User:** architects, specifiers and BIM coordinators checking product data before tender.
- **Moment in the project:** product selection and approval, before the specification is issued.

## Data brief

| Source | Format | What it gives us | Gaps / limits |
|---|---|---|---|
| Manufacturer data sheets | PDF | Thermal conductivity (λ), fire rating, thickness | Layout varies by manufacturer; values may be missing or ambiguous |
| Product catalogue | JSON (`products.json`) | Structured product records with source URL and verification status | Currently small and hand-entered |
| BIM model | Revit | Wall types, compound-structure layers, materials, thicknesses | Materials often generic |
| Project requirements | Hardcoded threshold (0.022 W/(m·K)) | Target limit for the thermal check | Not yet configurable; TODO: name the code or project source |


## What it does

-   **Inspect Element** --- select a wall in Revit and inspect its
    insulation layer, mapped product information, and thermal-check
    result.
-   **Export Thermal Schedule** --- export insulation-layer information
    from wall types used by placed wall instances into an Excel
    workbook.
-   **Product catalogue** --- read product records from `products.json`.
-   **Rule-based thermal check** --- compare a mapped product's thermal
    conductivity with a configured maximum of `0.022 W/(m·K)`.
-   **Three demo outcomes** --- `PASS`, `FAIL`, and `CANNOT VERIFY`.

## Demo outcomes

  ---------------------------------------------------------------------------------------------------------
  Scenario      Revit material           Catalogue product                   Conductivity Result
  ------------- ------------------------ ------------------------------ ----------------- -----------------
  Within        `SSAI_PIR_Insulation`    `MAGON_MASTER_BASIC_PIR_100`     `0.020 W/(m·K)` `PASS`
  configured                             (Magon MASTER-BASIC)                             
  threshold                                                                               

  Above         `SSAI_Demo_Insulation`   `DEMO_INSULATION_BOARD_100`      `0.028 W/(m·K)` `FAIL`
  configured                             (illustrative demo product)                      
  threshold                                                                               

  No product    `Rigid insulation`       No match                                 Unknown `CANNOT VERIFY`
  mapping                                                                                 
  ---------------------------------------------------------------------------------------------------------

**Demo-data note:** `DEMO_INSULATION_BOARD_100` uses illustrative values
created for demonstration only. It is not a verified manufacturer
product or real manufacturer specification. Do not present its values as
factual product data.

## Current workflow

``` text
Revit wall and compound-structure layers
                 |
                 v
       Read material and thickness
                 |
                 v
      Explicit material-name mapping
                 |
                 v
       Local products.json catalogue
                 |
                 v
 Compare conductivity to configured limit
                 |
                 v
          PASS / FAIL / CANNOT VERIFY
                 |
                 v
          Export thermal schedule to Excel
```

## Technology stack

-   **C# / .NET** --- Revit add-in implementation
-   **Autodesk Revit API** --- read wall types, compound structures,
    layers, and materials
-   **JSON / System.Text.Json** --- local product catalogue
-   **ClosedXML** --- Excel workbook generation
-   **WPF imaging** --- Revit ribbon button icons

## Repository structure

One git repository, one root. There is no repository inside it, and no submodules.

What each folder holds today:

``` text
research_studio_team_9/
├── README.md  AGENTS.md          # this file; rules for AI agents (read before working)
├── SpecSynthAI.slnx              # Visual Studio solution: team add-in + thermal engine + tests
├── SpecSynthAI/                  # Team Revit 2027 add-in (tab "SpecSynth AI")
├── SpecSynthAI.ver2/             # ver2 Revit 2027 add-in (tab "SpecSynth AI.ver2"), own install.ps1
├── SpecSynthAI_Backend/          # Python AI backend (RAG API, clustering, Streamlit companion)
├── 06_AI_Performance_Engine/     # Thermal engine + UI used by the team add-in (ProjectReference)
├── 01_Thermal_Engine/ ThermalEngine.UI/ SpecSynthPerformance/   # older copies of the thermal engine
├── 02_ML_Engine/                 # ML notebooks and package (copy also in 06_…/02_ML_Engine)
├── 03_Product_Document_Extraction/  # PDF → evidence extraction experiments
├── 04_Product_Dataset/           # Product, EPD and master databases + pipeline (see DATA_GOVERNANCE.md)
├── 05_Research_Experiments/      # Optimisation / ML experiments
├── 07_Development_Tests/         # C# validation test projects
├── 01_Revit/                     # Revit test models
├── 02_RevitPlugin/               # Dated backup copies of the add-in (history is also in git)
├── data/                         # Shared datasets: CTE_Dataset/, Yoshino/
├── plugins/_template/            # Copy this to add a new plugin (see docs/PLUGIN_INTEGRATION.md)
├── spec/constitution/            # Mission, roadmap, tech stack (team approval needed to edit)
├── src/  tests/                  # Original Spec-Driven Development prototype layout
├── tools/validate_repo.ps1       # Read-only PASS / WARNING / FAIL check, run before every PR
└── docs/
    ├── GIT_WORKFLOW.md           # Clone, branch, commit, PR, update, recovery (PowerShell)
    ├── PLUGIN_INTEGRATION.md     # How to add a Revit / Grasshopper / Python plugin
    ├── DATASETS.md               # Which data is in git, LFS or downloaded; dataset list
    ├── BLOG_POST/  PITCH_DECK/  DEMO_OUTPUTS/
```

**New plugins** go in `plugins/revit/`, `plugins/grasshopper/` or `plugins/python/`, each in its own folder made from `plugins/_template/`.

**Planned clean-up** (only with the team's agreement, one component per pull request): one copy of the thermal engine and ML engine, existing add-ins moved under `plugins/`, backup folders replaced by git tags, and Revit models in Git LFS. The install scripts use today's paths, so nothing is moved until each one is updated and tested.

## SpecSynthAI.ver2 (final add-in, Revit 2027)

`SpecSynthAI.ver2/` is the final, cleaned version of the add-in, with its own ribbon tab **"SpecSynth AI.ver2"**.
It installs next to the team add-in above (own DLL name, tab and pane IDs), so both can be used.
It adds the step-by-step AI Spec Assistant (Ask → Results → Assembly → Model → Optimise), requirements from the
question, the project or the Spanish building code (CTE DB-HE, tables in `data/CTE_Dataset/`), the cluster map
(PCA / UMAP / t-SNE) and a **Companion** button that opens the team's Streamlit companion app
(`SpecSynthAI_Backend/companion_app.py`, unchanged). It reuses this repo's `SpecSynthAI_Backend/`.

- Build + install (needs the .NET 10 SDK, Revit closed): `powershell -ExecutionPolicy Bypass -File .\SpecSynthAI.ver2\install.ps1`
- Teammate zip (no SDK needed): `powershell -ExecutionPolicy Bypass -File .\SpecSynthAI.ver2\make_share_package.ps1`
- Details, folder structure and test status: [`SpecSynthAI.ver2/README.md`](SpecSynthAI.ver2/README.md); change log: `SpecSynthAI.ver2/CLEANUP_NOTES.md`.

## Requirements

-   Autodesk Revit 2027
-   Visual Studio with a compatible .NET SDK and Windows desktop/WPF
    targeting support
-   Revit 2027 API assemblies (`RevitAPI.dll` and `RevitAPIUI.dll`)
-   NuGet package: ClosedXML
-   A Revit model containing wall types and compound-structure layers
    for testing

The current project targets `net10.0-windows` with WPF enabled. Confirm
framework and API compatibility in the development environment before
building or deploying elsewhere.

## Setup and run

1.  Clone this repository and check it (details: [`docs/GIT_WORKFLOW.md`](docs/GIT_WORKFLOW.md)):
    `git clone https://github.com/iaac-maai/research_studio_team_9.git`, then
    `.\tools\validate_repo.ps1` inside the folder.
2.  Open `SpecSynthAI.slnx` (team add-in: `SpecSynthAI/SpecSynthAI.csproj`),
    or build from PowerShell: `dotnet build .\SpecSynthAI\SpecSynthAI.csproj -c Release`
    (the two `07_Development_Tests` projects in the solution don't build yet:
    the code they reference is not on GitHub).
3.  Confirm the project references the Revit 2027 API assemblies
    installed on your machine.
4.  Restore NuGet packages and build the project.
5.  Ensure `products.json`, `InspectElement.png`, and
    `ExportThermalSchedule.png` are copied to the same output directory
    as `SpecSynthAI.dll`.
6.  Configure the Revit add-in manifest to point to the built
    `SpecSynthAI.dll` and the correct application entry point,
    `SpecSynthAI.App`.
7.  Start or restart Revit 2027 and open a test model.
8.  Use **SpecSynth AI → Inspection → Inspect Element** to inspect a
    wall.
9.  Use **SpecSynth AI → Inspection → Export Thermal Schedule** to
    create an Excel workbook.

Paths to Revit API assemblies and the add-in manifest are
machine-specific and may need to be updated.

## Product catalogue

The catalogue is stored in `products.json`. Each product record
currently supports fields such as:

-   `product_id`
-   `manufacturer`
-   `product_name`
-   `category`
-   `thickness_mm`
-   `thermal_conductivity_W_mK`
-   `compressive_strength_kPa`
-   `compressive_strength_tolerance_kPa`
-   `reaction_to_fire`
-   `source_url`
-   `verification_status`

Example catalogue records include a Magon product and an explicitly
labelled illustrative demo product. Review all catalogue data and source
documentation before using it for real project decisions.

## Important limitations

-   Material-to-product mappings are hardcoded in the current C#
    commands; arbitrary materials are not matched automatically.
-   The maximum conductivity threshold (`0.022 W/(m·K)`) is hardcoded in
    the current command.
-   The current checker evaluates catalogue conductivity only. It does
    not verify installed product identity, independently validate
    manufacturer documentation, assess the full wall assembly, or
    establish regulatory compliance.
-   `CANNOT VERIFY` means the current system lacks a usable product
    mapping/value. It does not mean the material is non-compliant.
-   `PASS` means the stored conductivity value is at or below the
    configured threshold; it is not a certification.
-   The thermal exporter focuses on compound-structure layers classified
    as `Insulation`. Curtain-wall panels and other construction systems
    may require separate handling.
-   Excel-to-Revit updates are not implemented.
-   AI-assisted product matching and automated document verification are
    future work.

## Roadmap

1.  Replace hardcoded material-to-product mappings with data-driven
    configuration.
2.  Make project requirements configurable.
3.  Improve source traceability and evidence tracking for product
    properties.
4.  Distinguish missing catalogue values from actual zero values.
5.  Explore AI-assisted product candidate matching while keeping
    compliance rules explainable.
6.  Design a controlled Excel-to-Revit update workflow with validation,
    preview, and user approval.
7.  Expand support for curtain-wall panels and other construction
    systems.

## Contributing, updating and getting help

-   **Workflow:** never push to `main`. Make a feature branch, run
    `.\tools\validate_repo.ps1`, push (to your fork if you have
    read-only access) and open a pull request. Full commands and a
    recovery guide: [`docs/GIT_WORKFLOW.md`](docs/GIT_WORKFLOW.md).
-   **Update your copy:** `git switch main`, `git fetch team`,
    `git pull --ff-only team main`.
-   **New plugin:** [`docs/PLUGIN_INTEGRATION.md`](docs/PLUGIN_INTEGRATION.md)
    and `plugins/_template/`.
-   **Data and large files:** [`docs/DATASETS.md`](docs/DATASETS.md).
    Never commit API keys, `.env` files or personal paths
    (`C:\Users\<name>\…`); use `%USERPROFILE%` or a setting.
-   **AI agents:** follow [`AGENTS.md`](AGENTS.md).
-   **Problems:** open a GitHub issue in this repository, or ask in the
    team chat, with the output of `.\tools\validate_repo.ps1`.

## Safety and intended use

This repository is intended for research, prototyping, and
demonstration. Do not rely on its output as the sole basis for
procurement, construction, code compliance, or safety-critical
decisions. Product data and requirements must be checked against
current, authoritative manufacturer documentation and applicable project
requirements by a qualified professional.

## License

MIT License
