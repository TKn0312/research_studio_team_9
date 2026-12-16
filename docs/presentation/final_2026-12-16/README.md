# SpecSynth.AI: final presentation (6 min, 16 Dec 2026)

Team 9 · Fawad Saleem · Soumyajyoti Datta · Kazuko Nakao · IAAC MaAI, Research Studio: Operable Futures

- **Deck:** [`SpecSynth.AI_final_presentation.pptx`](SpecSynth.AI_final_presentation.pptx) (19 slides, 16:9, fade transitions,
  9 videos embedded that start by themselves, speaker notes = the narration below). Static slides are full-slide
  pictures, so their text cannot be edited in PowerPoint.
- **Clips you can watch on GitHub:** [`video/11_demo.mp4`](video/11_demo.mp4) (slide 11, the check in Revit) and
  [`video/13_optimise_and_create.mp4`](video/13_optimise_and_create.mp4) (slide 13, Pareto chart, then optimise,
  create the wall type and change the walls in an updated copy). The other clips are inside the `.pptx`.
- **Online version:** https://claude.ai/artifact/HjXRk3ygVXrWApJb1eHzik
- Earlier deck (9 Dec, 5-min class pitch): [`../ver2_review/`](../ver2_review/). Its Villa62 numbers (481 walls,
  98 % CANNOT VERIFY) are from an older model and an older version of the tool.

## Test model result shown in the deck

Revit 2027.4 + SpecSynth ver2 on the test model **Villa62_SpecSynth_updated (7)**, 16 Dec 2026, project U-value limit
0.3 W/m²K. Source: ver2 AI Spec Assistant, *1 · Project* tab and screen recordings (slides 3, 11 and 13).

| What | Value |
|---|---|
| Walls in the model | 238 walls, 834 m² of wall area |
| PASS | 0 m² (0 walls) |
| FAIL | 213 m² (26 %) |
| CANNOT VERIFY | 613 m² (74 %): a layer has no thermal conductivity (λ) in Revit |
| Fix-first wall | WS_Ext_Con_150 + URSA PUREONE Pure Floc KD 40 mm, faces west, 22 walls, 172.9 m², U ≤ 0.743 W/m²K > 0.3 → FAIL |
| Chosen option | URSA PUREONE 34 (SF 34 / HRF 34) glass wool, λ 0.034 W/(m·K), EPD S-P-08686 |
| Fine-tune of the insulation layer | 45 mm → U 0.670 FAIL · 85 mm → U 0.375 FAIL · 155 mm → U 0.211 PASS · **160 mm → U 0.205 W/m²K PASS, wall 380 mm < 400 mm PASS** |
| Embodied carbon of the new wall | CANNOT VERIFY (the other layers have no EPD) |
| After "Change the wall" (in an updated copy) | 22 walls changed; wall area that passes the U-value rule 0 % → 22 %; mean U of exterior walls ≤ 0.743 → ≤ 0.206 W/m²K (safe side). The original `.rvt` is not changed. |

U-values are 1-D layer calculations (Rsi 0.13 + Σ d/λ + Rse 0.04 m²K/W), no thermal bridges, no moisture. "Safe side"
means layers without λ are counted as 0 resistance.

Not checked: the Excel wall schedule gives the new type an assembly depth of 310 mm while the pane says 380 mm (the
schedule seems to leave out the finish layers).

## Slides

| # | Slide | Type | Time |
|---|---|---|---|
| 1 | Intro: catalogue walls gather into the logo | video 7.5 s, silent | 0:00 |
| 2 | Looks finished. | picture | 0:05 |
| 3 | Looks finished. But it isn't. | picture | 0:10 |
| 4 | The data never reaches the model. | picture | 0:33 |
| 5 | No tool links product evidence to live BIM. | picture | 0:45 |
| 6 | What SpecSynth does: Diagnose · Optimise · Commit | picture | 1:22 |
| 7 | A typical Revit wall: U, R, model and manufacturer empty | video 24 s | 0:52 |
| 8 | Material Importer: from datasheet to catalogue | video 39 s | 1:30 |
| 9 | Thickness changes U-value and the wall | video 18 s | 2:00 |
| 10 | Decide early: cost-of-change curve | video 10 s | 2:18 |
| 11 | Demo: the check on Villa62 | video 46 s | 2:28 |
| 12 | 4,866 catalogue walls, 3D UMAP clusters | video 25 s | 3:13 |
| 13 | Pareto chart, then optimise → create → change the walls | video 57.5 s | 3:38 |
| 14 | Three parts. One data layer. | picture | 4:06 |
| 15 | Why it matters. | picture | 4:31 |
| 16 | AI suggests. Physics checks. You decide. | picture | 4:49 |
| 17 | From walls to the whole building. | picture | 5:22 |
| 18 | Facts first. Then the decision. | picture | 5:32 |
| 19 | End loop for Q&A | video 24 s, silent | 5:37 |

The table follows the deck order. Slides 6 and 7 overlap in the time plan of the speaker notes (as written in the deck).

<table>
  <tr>
    <td><img src="slides/03_check.png" alt="Slide 3: Villa62 with failing walls in red; 74 % cannot verify, 213 m² fails, 0 walls pass" width="320"></td>
    <td><img src="slides/05_gap.png" alt="Slide 5: comparison with Solibri, One Click LCA and BIMobject" width="320"></td>
    <td><img src="slides/06_steps.png" alt="Slide 6: Diagnose, Optimise, Commit" width="320"></td>
  </tr>
  <tr>
    <td><img src="slides/14_stack.png" alt="Slide 14: Revit add-in, Python AI and optimisation, Streamlit companion, SQLite catalogue v3.1" width="320"></td>
    <td><img src="slides/16_limits.png" alt="Slide 16: PASS / FAIL / CANNOT VERIFY, no invented values, the architect approves" width="320"></td>
    <td><img src="slides/17_next.png" alt="Slide 17: roadmap from walls to the whole building" width="320"></td>
  </tr>
</table>

All static slides are in [`slides/`](slides/).

## Narration and evidence

**1 · Intro** (0:00–0:07.5). No narration; start speaking on slide 2. The video shows 3,600 catalogue wall build-ups
that gather into the logo, then the tagline, the team and the course.

**2 · Looks finished.** (0:05–0:10)
> The model looks finished and complete right?

Image: Villa62, rendered from the Revit 2027 OBJ export (13 Dec 2026).

**3 · But it isn't.** (0:10–0:33)
> But it isn't. Buildings are becoming increasingly precise through BIM. But there is a problem: a highly detailed
> model doesn't necessarily mean that the information behind it is correct. We built SpecSynth.AI to bridge that gap.
> It brings manufacturer product data, building performance and specification intelligence directly into Revit.

Evidence: see "Test model result" above. The image uses the Exterior filter: 134 walls, 560 m²; FAIL 173 m² (31 %),
CANNOT VERIFY 387 m² (69 %). Red = FAIL, beige = CANNOT VERIFY.

**4 · The data never reaches the model.** (0:33–0:45) Read the slide.
Sources: $177.5B and 48 % from FMI & PlanGrid, "Construction Disconnected", 2018
(https://www.autodesk.com/blogs/construction/construction-disconnected-fmi-report/); $1.85T from Autodesk & FMI,
"Harnessing the Data Advantage in Construction", 2021
(https://www.autodesk.com/blogs/construction/autodesk-fmi-study-global-construction-industry-data-strategies/).

**5 · No tool links product evidence to live BIM.** (0:45–0:52)
> No single tool exists that currently does this all together within revit

**6 · What SpecSynth does.** (1:22–1:30) Read the slide: Diagnose (every wall layer checked against the code),
Optimise (real products ranked on U-value, thickness, carbon), Commit (a new wall type with its evidence, after you
confirm).

**7 · A typical Revit wall** (0:52–1:22)
> Consider a typical revit model of an architectural project. The building model contains walls, materials and
> detailed assemblies. But when we inspect those assemblies, important information is often missing. We might find
> generic insulation instead of a verified manufacturer product, missing thermal conductivity values, or
> specifications that haven't been checked against project requirements. The geometry looks complete, but the
> specification behind it remains uncertain

Evidence: Revit 2027.4, Villa62.rvt, 15 Dec 2026, wall type BS_IQTB-001_100: Thermal Transmittance (U), Thermal
Resistance (R), Model and Manufacturer are empty.

**8 · Material Importer** (1:30–2:00)
> SpecSynth connects three things that are usually disconnected: manufacturer documentation, building-performance
> calculations and BIM. It extracts product information from technical documents, structures that information into a
> searchable catalogue, and connects it to actual Revit wall assemblies. Instead of manually searching through PDFs and
> transferring information, we create a connected specification workflow.

Evidence: Material Importer, search "URSA": URSA PUREONE Pure Floc KD, λ 0.034 W/(m·K), VERIFIED, EPD S-P-08681.
SynthIA chat: lowest λ = URSA PUREONE 31, 0.031 W/(m·K), source EPD S-P-04756.

**9 · Thickness** (2:00–2:18)
> But finding a product is only the beginning. Different materials and thicknesses produce different thermal
> performances and carbon impacts. For example, increasing insulation thickness can improve thermal performance, but
> it also changes the overall wall assembly.

Evidence: concrete 150 mm (λ 0.54) | URSA PUREONE Pure Floc KD d mm (λ 0.034) | gypsum board 30 mm (λ 0.25,
EN ISO 10456) | paint (not counted). U = 1 / (0.13 + 0.150/0.54 + d/0.034 + 0.030/0.25 + 0.04):
0 mm 1.76 FAIL · 60 mm 0.43 FAIL · 100 mm 0.29 PASS · 150 mm 0.20 PASS W/m²K, limit 0.3 W/m²K, wall ≤ 350 mm.

**10 · Decide early** (2:18–2:28)
> These decisions are much easier to evaluate during schematic design than after the specification has already been
> finalised.

The cost-of-change curve is a concept drawing, without values.

**11 · Demo: the check** (2:28–3:13), [`video/11_demo.mp4`](video/11_demo.mp4)
> Let's look at our actual test project, Villa62, running in Revit 2027. The project contains 238 walls, covering 834
> square metres of wall area. When we run the check, SpecSynth colours the failing walls red: 213 square metres, about
> a quarter of the wall area, fail, and 74 percent cannot be verified with the thermal information in the model. No
> wall can yet prove it passes. SpecSynth then tells us what to fix first: the west-facing concrete wall, 22 walls and
> 173 square metres, with a U-value of up to 0.743 against the project limit of 0.3 watts per square metre Kelvin. It
> fails, and SpecSynth shows us why, layer by layer.

**12 · Clusters** (3:13–3:38)
> Now comes the interesting part. Instead of simply reporting a failure, SpecSynth helps us explore alternatives. It
> compares available products and wall configurations using thermal performance, thickness and embodied carbon.
> Clustering identifies similarities between thousands of wall assemblies. Multi-objective optimization explores
> performance and carbon trade-offs.

Evidence: 3D UMAP (n_neighbors 50, min_dist 0.3, seed 42) of 4,866 catalogue build-ups with a U-value (56 without U
are not shown). Colours = 10 K-Means groups, labelled with each group's median U (0.12–0.58 W/m²K). Silhouette 0.37,
ARI 0.94 over 5 seeds (13 Dec 2026). Map distances are not physical.

**13 · Optimise and create** (3:38–4:06), [`video/13_optimise_and_create.mp4`](video/13_optimise_and_create.mp4)
> The Pareto analysis helps us understand trade-offs rather than choosing on a single parameter. Back in Revit, we
> check the whole model, filter to the exterior, and fix the first failing wall: the west-facing concrete wall, 22
> walls. SpecSynth shows similar real walls, then optimised options. We pick one real catalogue product and one generic
> option and compare them side by side. The recommended one is URSA PUREONE 34. We fine-tune the insulation thickness:
> too thin fails, at 160 millimetres both the U-value, 0.205, and the wall thickness, 380 millimetres, pass. We create
> the wall type and change the walls in an updated copy, so the original model stays untouched. The passing wall area
> goes from 0 to 22 percent, the walls turn green, and the schedule goes straight to Excel.

Evidence: the Revit part is in "Test model result" above. Options shortlist: REAL 160 mm URSA PUREONE 34, U 0.205,
wall 380 mm, 2.7 kgCO2e/m² (this layer); COMPUTED 110 mm phenolic archetype D (generic, PRELIMINARY, illustrative λ),
U 0.176, wall 330 mm. The chart (first 9 s) is the catalogue optimiser re-run on saved request
SSAI-CAT-20261213-135505-962: 53 URSA variants from 7 products with an EPD, 13 on the Pareto front; recommended
URSA PUREONE Pure Floc KD 60 mm, U 0.445 W/m²K (EPD-declared R 1.80 m²K/W), 1.58 kgCO2e/m² A1–A3, EPD S-P-08681.
That run used a 0.6 W/m²K limit, not the 0.3 of the demo. The video is sped up 1.8–4.5×; the ~40 s save wait is cut.
The video is 57.5 s, longer than its 28 s time slot.

**14 · Three parts. One data layer.** (4:06–4:31)
> The system is designed around three main components. Revit is the native authoring environment. A local Python
> engine handles thermal calculations and optimization. And a Streamlit companion provides additional data
> exploration and visual analytics. This separation allows us to connect AI-assisted discovery with deterministic
> engineering calculations while keeping the main BIM workflow inside Revit.

Evidence: Companion home page, catalogue v3.1: 4,984 walls, 293 products, 105 manufacturers.

**15 · Why it matters.** (4:31–4:49)
> The impact goes beyond automation. Productivity, it helps teams identify specification problems earlier and
> quicker. Environmentally, it makes material and carbon trade-offs more visible during design stage itself. And
> technically, it makes reliable specification intelligence more accessible to architectural teams.

CANNOT VERIFY: the "85 % faster spec audit" on the slide has no source and was not measured.

**16 · AI suggests. Physics checks. You decide.** (4:49–5:22)
> An important principle behind SpecSynth is that AI recommendations should never be confused with engineering
> verification. Our system distinguishes between PASS, FAIL and CANNOT VERIFY. If required information is missing, we
> do not invent values. Thermal calculations are evaluated using defined physical methods, while the architect remains
> responsible for approving changes to the Revit model. At this stage, our validation focuses on thermal performance
> and selected carbon information, not complete building-code compliance.

If asked: U-values are 1-D (no thermal bridges, no moisture); 97 % of catalogue walls are computed combinations
(PRELIMINARY); carbon is given only where every layer has an EPD; changing the walls works in the open model (undo with
Ctrl+Z) or in a Save As copy, not in workshared or cloud models.

**17 · From walls to the whole building.** (5:22–5:32)
> We are starting with wall assemblies, but the vision is much broader. From roofs and glazing to interiors,
> manufacturers and lifecycle information.

**18 · Facts first. Then the decision.** (5:32–5:37)
> SpecSynth.AI — building with certainty. Facts first. Then the decision.

**19 · End loop** (5:37 → Q&A). No narration; a 24 s silent loop. The all-green model at the end is an illustration
of the goal, not a check result.
