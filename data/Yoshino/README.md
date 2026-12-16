# Yoshino Gypsum partition systems: SpecSynth dataset v1.0

A structured dataset of Yoshino Gypsum's 1-hour fire-resistive partition systems, with English names. It lives in the shared `data` folder for all SpecSynth versions, and SpecSynth.AI.ver4 embeds it. (It was first made for the v3 concept, now removed.)

## Contents

| File | What it is |
|---|---|
| `yoshino_partition_systems.json` | Main dataset: source, boards, 46 systems with layers, ratings and certificates |
| `yoshino_partition_systems.csv` | Same 46 systems, one row each (UTF-8 with BOM, so Excel opens Japanese text correctly) |
| `yoshino_boards.csv` | 6 board types, 11 sizes, with JIS class, weight and non-combustible certificate number |
| `build_yoshino_dataset.py` | The transcribed source data, the builder and the checks. Edit this file, not the outputs |
| `embed_in_ver4.py` | Copies the systems into the SpecSynth.AI.ver4 page |

## Source

Yoshino Gypsum, *Yoshino Fire & Sound Partition Systems* (吉野耐火遮音システム), on Catalabo, catalogue 434550000. Yoshino announced the revision on 14 Apr 2026.

- p.3: sound systems lineup, 34 systems (fire + sound)
- p.4: fire systems lineup, 12 systems (fire only)
- p.5: board codes and board make-up per series

Cross-checked against the *Tiger Board* catalogue (Catalabo 434540000), pp.31–32. Those pages give the layer drawings and the insulation spec.

The values were typed in by hand from the catalogue page images on 28 Nov 2026. This is **not** an official Yoshino data feed. Each row keeps its catalogue page, so it can be checked against the source.

## What each system has

- Board layers on each side: face and base, with thickness, JIS class, weight and NM-/QM- certificate
- Cavity insulation and stud layout: staggered (千鳥) or shared (共通)
- Options: Sound Cut damping sheet (-S), reveal joint (目透かし), batten board (敷目板)
- TLD (lab sound rating) and an estimated field D (TLD − 10)
- Equivalent concrete thickness, from the catalogue's table
- Minimum wall thickness, approximate weight, and the implied cavity (thickness minus boards)
- Fire certificate (FP060NP-…) and sound certificate (SOI-…)
- Listed uses in Japanese and English

## Checks the builder runs

- Every board and thickness exists in the p.5 board table
- TLD values fall between 40 and 80, and every sound system has a sound certificate (Tiger Dreamy has none listed)
- Weight check: the catalogue weight minus the board weight leaves 2–12 kg/m² for studs and insulation
- Thickness check: the catalogue thickness minus the boards leaves a cavity of 40–140 mm

v1.0 result: 46 systems, 0 errors, 0 warnings.

## Known gaps

- Tiger Dreamy's inner layers (2–4 stud rows) are not transcribed. Only the face and base boards are recorded.
- The Tiger Board catalogue (p.31) gives Hyper Wall Z-WI sound certificate SOI-0170-1. The newer Systems catalogue gives SOI-0260. This dataset uses the Systems catalogue.
- Wall-height limits, stud gauges and the certificate PDFs are not included yet.
- Use permission: this is a research prototype. Product use, or showing Yoshino's own drawings, needs Yoshino's agreement. The supplier-hub concept has suppliers upload and license this data themselves.

## Rebuild

```powershell
$env:PYTHONIOENCODING="utf-8"; %USERPROFILE%/anaconda/python.exe -I build_yoshino_dataset.py; %USERPROFILE%/anaconda/python.exe -I embed_in_ver4.py
```

## Section drawings (added 2026-12-05)

`make_section_drawings.py` draws a horizontal section for each of the 46 systems into `section_drawings\` (`<id>.svg`, `index.json`, and `index.html` to browse them all). These are SpecSynth's own drawings, made from `yoshino_partition_systems.json`. They are **not** copies of Yoshino's catalogue drawings, because the catalogue PDF does not allow copying content.

- To scale across the wall: board layers, cavity (minimum thickness minus boards), stated insulation thickness, overall minimum thickness.
- Schematic (not in the dataset, so not invented): stud size and spacing, wall length, and the symbols for batten board, reveal joint and damping sheet.
- Check: boards + cavity = minimum wall thickness, 46 PASS / 0 FAIL. Tiger Dreamy inner layers are marked "not transcribed".
- Each drawing names its catalogue page to check against.

```powershell
$env:PYTHONIOENCODING="utf-8"; %USERPROFILE%/anaconda/python.exe -I make_section_drawings.py
```

## v1.1 (2026-12-14): exterior catalogue Tiger EX Progre / Tiger EX Hyper

Added because ver2's Fix a wall recommended an interior partition (Tiger Dreamy 65) for an exterior wall in Villa62.

Source: Yoshino Gypsum, 快適空間ガイド 外壁下地用耐力面材 タイガーEXプログレ・タイガーEXハイパー, edition 2026-07 (118-page PDF,
copy in `..\..\..\dataset\`). SpecSynth ID `YG-TIGER-EX-2026-07`. Pages are printed page numbers (PDF page = printed + 1).
The transcribed data is in `tiger_ex_exterior.py` (edit that file); the builder imports it.

| Output | What was added |
|---|---|
| `yoshino_partition_systems.json` | Schema 1.1. New keys `exterior_source`, `exterior_boards` (2), `bearing_walls` (7), `exterior_wall_systems` (132). Each of the 46 partition systems gets `application` = "interior partition" and `use` = "interior". Nothing else changed (checked: boards, source and systems identical apart from the two new fields). |
| `yoshino_boards.csv` | 2 rows (TEXP, TEXH) and 7 columns at the end: use, λ, R, weight per sheet, fire-material certificate, source, page. The 11 old rows keep their values. |
| `yoshino_partition_systems.csv` | Column `application` at the end. |
| `yoshino_exterior_wall_systems.csv` | New: one row per certified exterior wall system, with certificates, cladding, insulation types, interior lining, page and the row's own Japanese text (`spec_ja`). |

Boards (p.9): Tiger EX Progre λ 0.20 W/(m·K), R 0.049 m²K/W, 9.5 mm, 910 × 3030 mm, 19.5 kg/sheet, fire material RM-0059, no JIS;
Tiger EX Hyper λ 0.21 W/(m·K), R 0.046 m²K/W, 9.5 mm, 21 kg/sheet, QM-0954-1, JIS A 6901 GB-R. Both: water absorption 5 %,
vapour resistance 0.58 / 0.65 × 10⁻³ m²·s·Pa/ng. Measured values, not guaranteed ones (catalogue note).
Bearing walls: wall multiplier 2.2–2.7, FRM-0678 … FRM-0734 (pp.9, 11–12, 52–54).
Wall systems: 52 with Progre (pp.13–18), 80 with Hyper (pp.55–62); 114 防火構造 (PC030BE) and 18 45-min 準耐火構造 (QF045BE),
cavity or cavity + external insulation, by cladding (fibre-cement siding, metal siding, steel sheet, mortar, timber, ALC, coating).

Not in the catalogue, so left empty (never guessed): **total wall thickness, U-value, insulation thickness, board density**.
The systems are fire certifications; their U depends on the insulation the designer picks, so SpecSynth shows them as
CANNOT VERIFY. The lineup rows were split by a script from the PDF text layer; 5 mis-split rows were fixed by hand
(EXP-22/23a, EXH-67/68a, EXH-70a, EXH-106/107a). Spot-check others against `spec_ja` and the page.

New checks in the builder: R = d/λ within 5 % (Progre 3.1 %, Hyper 1.7 %: PASS), λ in 0.1–0.4 W/(m·K), wall multiplier
1–5 with FRM- certificate, every system has a certificate whose prefix matches its rating, and its page lies in its board's
section. v1.1 result: 0 errors, 0 warnings.

Who uses it: ver2's `install.ps1` copies `yoshino_partition_systems.json` into the AI backend, and Similar walls names the
Tiger EX systems for exterior walls. The ver4 page is unchanged: `embed_in_ver4.py` still embeds only the 46 partition
systems and 6 boards (page checked byte-identical after the rebuild). The Tiger EX data is **not** in the Production
Catalogue v3.0 SQLite, so the AI search and the optimisers don't see it yet.
