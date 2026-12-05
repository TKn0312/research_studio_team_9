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
