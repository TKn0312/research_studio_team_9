<h1 align="center">
  <img src="docs/assets/specsynth_header_light.svg" alt="SpecSynth.AI: Build with absolute certainty. AI-Native Wall Specification &amp; Revit BIM Intelligence" width="100%">
</h1>

**Team 9:** Fawad Saleem · Soumyajyoti Datta · Kazuko Nakao<br>
MaAI01 · IAAC 2026/27<br>
Operable Futures: AI Systems for AEC · Research Studio: Smart Construction

<h2 align="center">AI-powered Construction Product Intelligence and Design Verification</h2>

From manufacturer product information to evidence-based building design decisions.

SpecSynth AI is being developed as part of the IAAC Master's programme, Research Studio: Smart Construction, exploring the application of AI, BIM and computational methods to improve decision-making in the Architecture, Engineering and Construction industry. The current add-in (SpecSynthAI.ver2, Revit 2027) reads a project's walls, checks them against project requirements or the Spanish building code (CTE), helps to find and compare products with an AI Assistant, and lets the designer optimise a failing wall and apply the result in Revit.

> **Prototype status:** This is a research prototype, not a certified
> compliance tool. Checks are written rules and plain physics and say only
> PASS, FAIL or CANNOT VERIFY. AI is used to find, read and compare product
> data, never to decide compliance. Review product data and its sources
> before using them for real project decisions.

**Stop non-compliant products reaching the spec.** SpecSynth AI extracts manufacturer data into material schedules, validates it against project requirements and links every value to its evidence.

<p align="center">
  <img src="docs/assets/companion_tour.gif" alt="Tour of the SpecSynth.AI Companion website: Home, Overview, Cluster Map, GA / Pareto optimisation, Database explorer, Embodied carbon" width="100%">
</p>

## Problem

Construction product information is fragmented across manufacturer catalogues, technical datasheets and BIM models. Architects must manually interpret product specifications, connect them to building elements, verify project requirements and evaluate their impact on building performance.

BIM models are geometrically precise but are often populated with unverified, disconnected product data. A Revit wall can carry "Generic Wall Insulation, U-value: undefined" while the manufacturer's PDF states a specific product with λ = 0.020 W/(m·K). Checking these values by hand against project requirements is slow and error-prone, and specification errors are a major driver of design rework.

- **User:** architects, specifiers and BIM coordinators checking product data before tender.
- **Moment in the project:** product selection and approval, before the specification is issued.

## How SpecSynth.AI assists

A designer has a Revit model and a wall in it that does not meet the building requirements. Fixing it should be simple. In practice the answer is scattered across product catalogues (PDFs), web searches over many sources, manual checks in Excel and the regulations themselves. Which products can I use? Is this wall compliant? Can I update it in Revit? Each existing tool solves one part, and none covers the whole way from product to BIM:

| Tool | What it solves | What it leaves open |
|---|---|---|
| BIM (Revit) | design, modelling, coordination | no product intelligence or performance check |
| Product databases (NBS, manufacturer sites) | product data, datasheets, EPDs | not linked to the model |
| Analysis tools (energy, carbon, Python) | thermal and carbon evaluation | outside BIM, manual data transfer |
| Regulations (CTE, national codes) | compliance limits (U-value, fire) | not connected to products or the model |

The result is a fragmented workflow: slow, repetitive, and exposed to missing or outdated data.

**SpecSynth AI** is the connecting layer. It sits inside Revit and links requirements, product catalogues, AI analysis and external information in one workflow:

1. **Analyse.** Read the model, check it against the requirements (project or CTE) and detect which walls fail.
2. **Discover.** Find and filter relevant products from the catalogues and the web. Ask in plain language, for example "find insulation products that meet the required U-value". Every product comes with verified specifications and evidence.
3. **Evaluate.** Calculate U-value, carbon and cost layer by layer, and cluster and compare alternatives (ML: PCA / UMAP / t-SNE).
4. **Optimise.** Run NSGA-II and explore the trade-offs between U-value, embodied carbon and cost. Move a slider, such as insulation thickness, and watch the U-value and the PASS / FAIL result change live.

The outcome is a wall that goes **from FAIL to PASS**: a compliant, optimised, evidence-backed assembly, ready to become a new wall type in Revit.
### The app inside Revit

The **AI Spec Assistant** is a dockable pane in Revit, in three steps: **1 · Project**, **2 · Fix a wall**, **3 · Results**.

The rules to check against (project requirements or the building code) are chosen once, at the top of the pane. A **Light / Dark** switch sets the background, and the **Material Importer** opens from the header.

**1 · Project.** Press **Check compliance** to read the model and colour the walls in the view (**Show all** clears the colours). Filter by **All**, **Exterior**, **Interior** or **Selected in Revit**. The pane shows the number of walls and wall types, the wall area, the area-weighted mean U-value and the share of layers that have a conductivity (λ). A bar shows PASS / FAIL / CANNOT VERIFY by area. Below it, each wall type is listed with the reason it fails and **Fix this wall**. Embodied carbon (EPD A1-A3) is reported only when a layer uses a material imported by SpecSynth; otherwise it says CANNOT VERIFY.

**2 · Fix a wall.** Four tabs:

- **Your wall:** the wall type with its PASS / FAIL / CANNOT VERIFY result, a section of its layers, and each layer with thickness and λ. A layer without λ in Revit makes the U-value CANNOT VERIFY. The wall thickness is checked against the maximum.
- **Options:** **Similar walls** (catalogue walls on a U-value / wall-thickness graph: real-wall groups R0-R2, computed clusters W0-W2, your limits and a pass zone), **Optimised** (options from the optimisers) and **Compare** (side by side). Ticked options go to **Your shortlist**, each with its manufacturer document.
- **Fine-tune:** change the insulation thickness and see the U-value and wall thickness PASS / FAIL at once.
- **Create:** **Create wall type** makes a new wall type with the chosen layers and their evidence, and changes no placed wall. **Change the wall** also swaps the walls of the chosen row to the new type, after one confirmation: in the open model (undo with Ctrl+Z) or in a Save As copy.

The advanced view keeps the classic 6-step flow (ask a question, cluster map, PDF cut sheet, model check), run history and run comparison.

**3 · Results.** **Before → Now**: the share of wall area that passes the U-value rule and the area-weighted mean U-value of the exterior walls against the requirement. The pane also lists the new wall types created in this session with their layers (the predicted U-value is SpecSynth's calculation; the project check then reads the new type from Revit) and the embodied carbon (EPD A1-A3). Export the wall schedule to Excel, or open the Companion website, or show it inside Revit.

The **Companion website** (shown above) lets the team explore the products, cluster maps and detailed results outside Revit.

<table align="center">
  <tr>
    <td align="center" valign="top"><img src="docs/assets/assistant_1_project_2026-12-16.png" alt="Assistant step 1, Project: Check compliance, exterior filter, walls, wall area, mean U, layers with λ, PASS / FAIL / CANNOT VERIFY by area" width="200"></td>
    <td align="center" valign="top"><img src="docs/assets/assistant_2_fix_a_wall_your_wall_2026-12-16.png" alt="Assistant step 2, Fix a wall, Your wall tab: FAIL, wall section and layers with thickness and λ, U-value CANNOT VERIFY, thickness 260 mm" width="200"></td>
    <td align="center" valign="top"><img src="docs/assets/assistant_fix_a_wall_options.png" alt="Assistant step 2, Fix a wall, Options tab: similar walls on a U-value / wall-thickness graph with your limits, and your shortlist" width="200"></td>
    <td align="center" valign="top"><img src="docs/assets/assistant_3_results_2026-12-16.png" alt="Assistant step 3, Results: wall area passing the U-value rule and mean U of exterior walls, before and now; new wall types" width="200"></td>
  </tr>
  <tr>
    <td align="center"><sub>1 · Project</sub></td>
    <td align="center"><sub>2 · Fix a wall: Your wall</sub></td>
    <td align="center"><sub>2 · Fix a wall: Options</sub></td>
    <td align="center"><sub>3 · Results</sub></td>
  </tr>
</table>

### Ribbon tools

Tab **SpecSynth AI.ver2** in Revit:

| Panel | Buttons |
|---|---|
| Check | Inspect Element · Wall Performance · Compliance Mode · Performance Dashboard |
| Project | Project Requirements · Material Importer |
| Export | Thermal Schedule · Project Walls |
| AI | AI Spec Assistant · Companion (website or inside Revit) |

## Result on the test model (final presentation, 16 Dec 2026)

Shown in the final 6-minute presentation: deck, narration, evidence and the demo clips are in
[`docs/presentation/final_2026-12-16/`](docs/presentation/final_2026-12-16/).

<p align="center">
  <img src="docs/presentation/final_2026-12-16/slides/03_check.png" alt="Villa62 test model after the check: failing walls in red; 74 % of wall area cannot verify, 213 m² fails, 0 walls pass" width="70%">
</p>

Revit 2027.4 + SpecSynth ver2 on the test model Villa62 (238 walls, 834 m² of wall area), project limit U ≤ 0.3 W/m²K:

| Step | Result |
|---|---|
| **Check** | PASS 0 m² · FAIL 213 m² (26 %) · CANNOT VERIFY 613 m² (74 %, a layer has no λ in Revit) |
| **Fix first** | WS_Ext_Con_150, west face, 22 walls, 172.9 m²: U ≤ 0.743 W/m²K → FAIL |
| **Optimise** | Recommended real product URSA PUREONE 34 glass wool (λ 0.034 W/(m·K), EPD S-P-08686); fine-tuned to 160 mm → U 0.205 W/m²K PASS, wall 380 mm ≤ 400 mm PASS. Embodied carbon CANNOT VERIFY (other layers have no EPD) |
| **Commit** | New wall type created; the 22 walls changed in an updated copy of the model (original `.rvt` unchanged) |
| **Read again** | Wall area that passes the U-value rule 0 % → 22 %; mean U of the exterior walls ≤ 0.743 → ≤ 0.206 W/m²K |

U-values are 1-D layer calculations (no thermal bridges, no moisture); layers without λ count as 0 resistance
("≤", safe side). These are results on our own test model, not a benchmark.

## How SpecSynth.AI works

```mermaid
flowchart LR
    SRC["Product catalogues<br/>specs, EPDs, datasheets"]
    WEB["External web<br/>manufacturer information"]
    REQ["Requirements<br/>project rules or CTE"]

    A["Designer<br/>BIM model in Revit"]
    B["1 Analyse<br/>read walls,<br/>check requirements"]
    C["2 Discover<br/>AI Assistant finds<br/>and filters products"]
    D["3 Evaluate<br/>U-value, carbon, cost,<br/>cluster and compare"]
    E["4 Optimise<br/>NSGA-II trade-offs:<br/>U / carbon / cost"]
    F["Designer<br/>picks the best option"]
    G["Revit<br/>new wall type applied"]
    R["PASS / FAIL /<br/>CANNOT VERIFY<br/>with evidence link"]

    A --> B --> C --> D --> E --> F --> G
    REQ --> B
    SRC --> C
    WEB --> C
    B --> R
    E --> R
    G -. "Read the project again" .-> B

    classDef people fill:#ffffff,stroke:#333,color:#111;
    classDef rules fill:#d9d9d9,stroke:#555,color:#111;
    classDef model fill:#111111,stroke:#111,color:#ffffff;
    class A,F,G people;
    class SRC,WEB,REQ,B,D,E,R rules;
    class C model;
```

White: people and Revit. Grey: data, written rules and plain calculation. Black: learned models (the AI Assistant; clustering is shown in the Companion).

- **Data comes in from three places.** Product catalogues (specifications, EPDs, verified data), the external web (manufacturer information and product leads), and the requirements (project rules or the building code).
- **The designer stays in control.** SpecSynth reads the Revit model, proposes and ranks options, and the designer picks one. The pick goes back into Revit as a new wall type.
- **Rules decide, models suggest.** The requirement check and the U-value are written rules and plain physics. Every value carries its source; if one is missing, the answer is CANNOT VERIFY.
- **A loop, not a one-off.** After the walls are swapped in Revit, the project is read again and the result is checked against the same requirements.

## Where AI is used

AI helps to find, read and compare product data. It never decides compliance: every check against the requirements is a written rule or plain physics, so the same wall always gets the same answer, and every answer names its rule and its source. Where a value is missing the answer is CANNOT VERIFY.

| Job | Done by | Compared with | Result so far |
|---|---|---|---|
| Understand the request ("find insulation that meets the requirement") | Gemini language model in the 3-stage AI Spec Assistant, over the v3 catalogue query | Fixed filters and manual search | Tested in Revit 2027, Assistant steps 1-5. No accuracy benchmark yet |
| Read manufacturer PDF datasheets | Gemini extraction into an isolated staging store | Copying values by hand | Extracted values wait in staging and are not added to the catalogue until checked |
| Find matching products in the data | Gemini embeddings and cosine search (vector store) | Keyword search | Used by the Assistant. No benchmark yet |
| Find products on the web | Gemini with web search, using the user's own `GEMINI_API_KEY` | Searching manufacturer sites by hand | Gives product leads only, not verified data |
| Group similar walls | K-Means (k = 3) on 6 wall features, scaled with RobustScaler; UMAP, t-SNE and PCA for the maps | Real manufacturer walls kept as an unclustered reference library (R0-R2) | Silhouette 0.423 for the computed walls, still PRELIMINARY. Products: k = 7, silhouette 0.613 on train and 0.414 on test products |
| Trade off U-value, carbon and cost | NSGA-II (evolutionary optimiser, not a learned model) | Trying options one by one | Tested in Revit 2027: optimise and Pareto chart |
| U-value of a wall | Layer-by-layer calculation (Rsi / Rse), no AI | Hand calculation | Tested in Revit 2027 |
| PASS / FAIL against requirements | Written rules (project requirements, CTE DB-HE), no AI | Reading the code by hand | Tested in Revit 2027. Interior-wall CTE limit not tested yet |
| Embodied carbon | EPD values (A1-A3) looked up per material, no AI | Looking up EPDs by hand | CANNOT VERIFY until a material with an EPD is imported |

Cluster maps show similarity for display only: map distances are not physical. These are results on our own catalogue and test model, not a benchmark against other tools. Details: `SpecSynthAI.ver2/CLEANUP_NOTES.md`.

## Technology stack

| Layer | Technology |
|---|---|
| Revit add-in | C# on .NET 10, Autodesk Revit 2027 API (wall types, compound-structure layers, materials), WPF panes and ribbon |
| Backend | Python 3.12: the AI API and the Streamlit Companion website |
| AI | Gemini (Assistant, datasheet extraction, embeddings, web search); K-Means with UMAP, t-SNE and PCA for clustering; NSGA-II for optimisation |
| Data | JSON catalogue, a vector store for embeddings, EPD carbon values and the CTE DB-HE tables |
| Thermal check | Layer-by-layer U-value engine (Rsi / Rse) in C#, written compliance rules |
| Exports | Thermal schedule and project walls to Excel (ClosedXML) |

## Setup and run

1.  Clone this repository and check it (details: [`docs/GIT_WORKFLOW.md`](docs/GIT_WORKFLOW.md)):
    `git clone https://github.com/iaac-maai/research_studio_team_9.git`, then
    `.\tools\validate_repo.ps1` inside the folder.
2.  Close Revit, then build and install the ver2 add-in (needs the .NET 10 SDK):

    ```powershell
    powershell -ExecutionPolicy Bypass -File .\SpecSynthAI.ver2\install.ps1
    ```

    It installs to `%APPDATA%\Autodesk\Revit\Addins7\SpecSynthAI_ver2\` and deploys the AI backend there.
3.  Set your own `GEMINI_API_KEY` as a user environment variable, never committed (needed only for web product search).
    You also need Revit 2027, Python 3.12 (or `uv`) and a test model with wall types and compound-structure layers.
4.  Open Revit 2027 and a test model, then use the tab **SpecSynth AI.ver2**. Click **Start AI Backend** in the
    Assistant pane (http://127.0.0.1:8000). **AI → Companion** opens the website (http://127.0.0.1:8501).
5.  After every `git pull`, close Revit and run `install.ps1` again.

No .NET 10 SDK? Build a teammate zip with `powershell -ExecutionPolicy Bypass -File .\SpecSynthAI.ver2\make_share_package.ps1`.
If Revit reports "no /api/web-product-search route", an old backend is still running on port 8000: stop that process,
then click **Start AI Backend** again. More: [`SpecSynthAI.ver2/README.md`](SpecSynthAI.ver2/README.md).

The add-in builds from `SpecSynthAI.ver2/SpecSynthAI.slnx`. The Revit API paths are machine-specific.

## Repository

One git repository, one root: no repository inside it, and no submodules.

| Folder | What is in it |
|---|---|
| [`SpecSynthAI.ver2/`](SpecSynthAI.ver2/) | the final Revit 2027 add-in (tab "SpecSynth AI.ver2"): the 3-stage AI Spec Assistant, Compare, Explore, cluster map, web product search, EPD carbon and the Climate card; own `install.ps1` |
| [`SpecSynthAI_Backend/`](SpecSynthAI_Backend/) | the Python AI backend: RAG API, v3 catalogue query, clustering and the Streamlit Companion website (deployed by `install.ps1`) |
| [`data/`](data/) | shared datasets read by ver2: `CTE_Dataset/` (Spanish building code) and `Yoshino/` (wall-section drawings) |
| [`tools/`](tools/) | `validate_repo.ps1`, a read-only PASS / WARNING / FAIL check to run before every PR |
| [`docs/`](docs/) | `GIT_WORKFLOW.md` (clone, branch, commit, PR), the images used in this README, and the presentations in `presentation/` (final 6-min deck: [`final_2026-12-16/`](docs/presentation/final_2026-12-16/)) |
| [`AGENTS.md`](AGENTS.md) | map of the repository and the rules for changing it |
| [`requirements.txt`](requirements.txt) | Python packages (points to `SpecSynthAI_Backend/requirements.txt`) |

Older add-in versions, the research pipelines (ML engine, dataset building, experiments), Revit test models and
backups were removed in the December 2026 cleanup. They are still in the git history.

## Data

| Source | Format | What it gives us | Gaps / limits |
|---|---|---|---|
| Manufacturer data sheets | PDF | Thermal conductivity (λ), fire rating, thickness | Layout varies; values may be missing |
| Master product catalogue (v3.1) | JSON in `SpecSynthAI.ver2/ProductCatalogue/`, database in `SpecSynthAI_Backend/` | 4,984 wall assemblies, 293 products, 105 manufacturers; each record with source URL and verification status | Some walls have no U-value |
| EPD carbon data | EPD A1-A3 values | Embodied carbon per material | Only for imported materials |
| Building code (CTE DB-HE) | Tables in `data/CTE_Dataset/` | U-limits and climate zones for "Requirements from: Building code" | Spanish code only |
| BIM model | Revit | Wall types, compound-structure layers, materials, thicknesses | Materials often generic |
| Project requirements | Entered in the Assistant (project rules) | Target limits for the check | Set per project |
| Web search | Gemini search with the user's own `GEMINI_API_KEY` | Product leads from manufacturer sites | Leads only, not verified |
## Important limitations

-   `PASS` means the checked value meets the chosen requirement; it is not a certification.
-   `CANNOT VERIFY` means a usable value or source is missing (for example no U-value, or no EPD for a material). It does
    not mean the wall is non-compliant.
-   Values from web search are product leads and need their datasheet. Extracted datasheet values stay in staging
    until checked.
-   The cluster map is for display only: map distances are not physical, and computed-wall clusters (W0-W2) are
    PRELIMINARY. 56 walls without a U-value have no position.
-   Embodied carbon (EPD A1-A3) appears only for materials imported with the Material Importer.
-   Not tested yet: the interior-wall CTE limit in Revit (the test model has no interior walls). The AI parts have no
    accuracy benchmark yet.
-   SpecSynth does not draw or change model geometry. "Create wall type" changes no placed wall. "Change the wall"
    swaps only the walls of the chosen wall type to the new type, after one confirmation: in the open model (undo
    with Ctrl+Z) or in a Save As copy, so the original `.rvt` stays unchanged. Not for workshared or cloud models.
-   Excel-to-Revit updates are not implemented.

## Roadmap

1.  Test the interior-wall CTE limit and more building types in Revit.
2.  Benchmark the AI steps (request understanding, datasheet extraction, product retrieval) against hand-made answers.
3.  Calibrate and validate the wall clusters, then drop the PRELIMINARY label.
4.  Grow the verified product and EPD data, with source and verification status for every value.
5.  Design a controlled Excel-to-Revit update workflow with validation, preview and user approval.
6.  Expand support for curtain-wall panels and other construction systems.

## Contributing

-   **Workflow:** never push to `main`. Use a branch, run `.\tools\validate_repo.ps1` and open a pull request
    ([`docs/GIT_WORKFLOW.md`](docs/GIT_WORKFLOW.md)).
-   **Never commit** API keys, `.env` files or personal paths (`C:\Users\<name>\…`); use `%USERPROFILE%` or a setting.
-   **More:** [`AGENTS.md`](AGENTS.md), [`SpecSynthAI.ver2/README.md`](SpecSynthAI.ver2/README.md).
-   **Problems:** open a GitHub issue with the output of `.\tools\validate_repo.ps1`.

## Safety and intended use

This repository is intended for research, prototyping, and
demonstration. Do not rely on its output as the sole basis for
procurement, construction, code compliance, or safety-critical
decisions. Product data and requirements must be checked against
current, authoritative manufacturer documentation and applicable project
requirements by a qualified professional.

## License

MIT License
