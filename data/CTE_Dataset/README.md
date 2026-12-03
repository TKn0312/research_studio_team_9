# CTE Dataset: Código Técnico de la Edificación (Spain)

A machine-readable dataset of Spain's building code (CTE), built from the official consolidated PDFs published at
[codigotecnico.org](https://www.codigotecnico.org/DocumentosCTE/DocumentosCTE.html). It includes Eurocode
cross-references. It is intended for architecture tools such as SpecSynth, RAG/LLM retrieval, and compliance checks.

Built 2026-11-30. All data is regenerated from `source_pdf/` by one script.

## Contents (`data/`)

| File | Rows | What it is |
|---|---:|---|
| `cte.sqlite` | — | All tables below in one SQLite database, plus a full-text index (`paragraphs_fts`, accent-insensitive) |
| `documents.csv` | 12 | Parte I + 11 Documentos Básicos: version, source URL, SHA-256 of the PDF |
| `clauses.csv` / `.jsonl` | 1,883 | Every numbered clause: section, number, title, parent clause, pages, full text |
| `paragraphs.jsonl` | 4,482 | Every numbered paragraph (RAG-sized chunks) with clause context and page |
| `captions.csv` | 621 | Table and figure captions with their clause and page |
| `parameters.csv` | 568 | **Curated numeric requirements**: limits, dimensions, coefficients (see below) |
| `climate_zones.csv` | 157 | DB-HE Anejo B: climate zone by province × altitude band (52 provinces/cities) |
| `eurocode_xref.csv` | 68 | CTE ↔ Eurocode scope map (26) and every EN 199x citation in the CTE text (42) |
| `validation_report.md` | — | Automated checks from the last build |

### Documents and versions

| doc_id | Title | Version (cover) | Pages |
|---|---|---|---:|
| CTE-P1 | Parte I – disposiciones generales y exigencias básicas | 14 Jun 2022 | 27 |
| DB-SE | Seguridad estructural (bases) | 20 Dec 2019 | 45 |
| DB-SE-AE | Acciones en la edificación | Apr 2009 | 46 |
| DB-SE-C | Cimientos | 20 Dec 2019 | 165 |
| DB-SE-A | Acero | RD 1371/2007 + corr. 2008 | 168 |
| DB-SE-F | Fábrica | 20 Dec 2019 | 70 |
| DB-SE-M | Madera | 20 Dec 2019 | 132 |
| DB-SI | Seguridad en caso de incendio | 4 Mar 2025 | 92 |
| DB-SUA | Seguridad de utilización y accesibilidad | 14 Jun 2022 | 47 |
| DB-HE | Ahorro de energía | 14 Jun 2022 | 56 |
| DB-HR | Protección frente al ruido | 20 Dec 2019 | 80 |
| DB-HS | Salubridad | 14 Jun 2022 | 184 |

The CTE does not cover concrete structures. They are governed by the *Código Estructural* (RD 470/2021), which is not
included in this dataset.

## Key fields

**clauses**: `clause_id` = `DOC|SECTION|NUMBER` (e.g. `DB-SUA|SUA 1|4.2.1`), `parent_id`, `depth`, `page_start/end`, `text`.
Inside `text`, paragraph numbers appear as `(1)`, `(2)` and table/figure captions as `[Tabla 4.1 …]`.

**parameters**: one row per requirement and condition.

| column | example |
|---|---|
| `doc_id`, `section`, `clause`, `source_table`, `page` | DB-HE, HE 1, 3.1.1, Tabla 3.1.1.a-HE1, 16 |
| `topic`, `element` | envolvente térmica, cubierta |
| `parameter`, `symbol` | Transmitancia térmica límite, Ulim (UC) |
| `condition` | Cubiertas en contacto con el aire exterior; zona climática de invierno C |
| `operator` | `≤` `≥` `<` `>` `=` `rango` (value…value_max) `fórmula` `+` |
| `value`, `value_max`, `unit` | 0.40, —, W/m²K |
| `note` | footnotes and multipliers |

In SQLite, `value_num` / `value_max_num` hold the numeric form. They are empty for text values such as `EI 60`, `1/500` or `55 + 8·CFI`.

Coverage of `parameters.csv`:

- **HE (158):** Cep limits, U and K limits, solar control, Q100 / n50 airtightness, partition U-values, lighting VEEI and power.
- **SI (135):** sector sizes, EI/R fire resistance, Tabla 4.1 reaction-to-fire classes (Euroclass), occupancy densities, evacuation lengths and sizing formulas, stair protection.
- **SUA (123):** floor slip classes, guard heights, stair and ramp geometry, handrails, accessibility dimensions (WC, grab bars, counters, reserved places).
- **HR (35):** airborne and impact sound insulation, D2m,nT,Atr by noise level, reverberation times.
- **HS (19):** ventilation flow rates.
- **SE / SE-AE (98):** γ and ψ coefficients, deflection and drift limits, floor frequencies, imposed loads, guard-rail forces, wind and snow basics.

**eurocode_xref**: `kind` is `scope_map` or `citation`. `relation` takes one of these values:

| relation | meaning |
|---|---|
| `same_scope` | The CTE document covers the same topic as that Eurocode part. It is a national code, not a transposition. |
| `alternative_method` | SI 6 refers to the Eurocode fire parts. |
| `outside_cte` | The topic is governed by another regulation: NCSE-02 for seismic, Código Estructural for concrete. |
| `not_covered` | The CTE has no document for this topic. |
| `no_eurocode` | Energy, acoustics, health and accessibility have no Eurocode equivalent. |

Only Eurocode numbers and part titles are used, because Eurocode texts are copyrighted (CEN). No Eurocode wording is included.

## Example queries

```sql
-- Climate zone of a site (Barcelona, 12 m)
SELECT climate_zone FROM climate_zones
WHERE province='Barcelona' AND 12 BETWEEN altitude_min_m AND COALESCE(altitude_max_m, 99999);   -- C2

-- All U-value limits for winter zone C
SELECT symbol, condition, value, unit FROM parameters
WHERE doc_id='DB-HE' AND condition LIKE '%invierno C' AND symbol LIKE 'Ulim%';

-- Full-text search (accents ignored) with clause context
SELECT v.doc_id, v.section, v.clause_number, v.page, v.text
FROM paragraphs_fts f JOIN v_paragraphs v ON v.para_id = f.para_id
WHERE paragraphs_fts MATCH 'pasamanos AND rampa';
```

```python
import pandas as pd
p = pd.read_csv("data/parameters.csv")
p[(p.topic == "escaleras") & p.condition.str.contains("uso general")]
```

## Rebuild

Requires Python 3 and `pip install pymupdf`. Run from this folder:

```powershell
python -I scripts/build_all.py
```

The pipeline runs these scripts in order:

1. `extract_cte.py`: clauses, paragraphs and captions from the font and layout of the PDFs.
2. `curated_parameters.py`: the hand-transcribed requirements table.
3. `extract_climate_zones.py`: reads the HE climate table using its drawn cell borders.
4. `build_eurocode_xref.py`: builds the Eurocode cross-references.
5. SQLite and CSV export, then validation.

After a rebuild, `python -I scripts/embed_in_ver4.py` refreshes the copy of the requirements inside SpecSynth.AI.ver4 (`../../SpecSynthAI.ver4/SpecSynthAI_ver4.html`, between the `/*CTE-START*/` markers). Keep this folder in `studio\261122\data\CTE_Dataset` so that the relative path resolves.

To update to a new CTE version, replace the PDFs in `source_pdf/`, review `curated_parameters.py` against the new text, and rebuild.

## Validation (last build: PASS)

- Clause text covers 84–95% of each PDF's characters. The remainder is running headers, page numbers and the table of contents.
- Every number in `parameters.csv` appears on the PDF page it cites. This check found 6 wrong page references, which were fixed.
- Climate bands are contiguous from 0 m to ∞ for all 52 provinces/cities.
- No duplicate IDs and no orphan paragraphs.

## Limitations

- **Not legal advice and not a substitute for the official text.** Always check `page` against the PDF in `source_pdf/` before using a value in a project.
- The page check confirms that each number is *present* on the page, not that it sits in the correct table cell. Cell mapping was checked by hand against the page text during transcription.
- The CTE also has regional and municipal overlays (e.g. Catalan accessibility code, municipal ordinances) and other regulations that are not included: RITE, REBT, NCSE-02, Código Estructural.
- The `parameters` table covers the most-used requirements. It is not every number in the CTE.
- About 95 sub-clauses have no `parent_id`. These are annex numbering such as `C.1` with no `C` clause; their text is still complete.
- Formulas and table cells in the body text (`clauses.text`) are flattened. Use `parameters.csv` or the PDF for tabular values.
- The DB-HE climate table header prints "111–200 m". It is the 151–200 m band and is treated as such.
- DB-SE-AE Tabla 3.8 (snow by capital) is not in `parameters`, because its PDF layout is scrambled.

## Legal basis for reuse

The Documentos Básicos are part of the CTE approved by Real Decreto 314/2006 and its amendments, all published in the BOE.
Under Spanish copyright law (RDL 1/1996, art. 13), legal and regulatory provisions are not subject to intellectual property.
The PDFs are the consolidated versions published free of charge by the Ministry and IETcc-CSIC.

This dataset adds structure, IDs and curated tables on top of that text. Cite the source as:
*Código Técnico de la Edificación, Ministerio de Vivienda y Agenda Urbana – codigotecnico.org (versions listed above).*

The site's legal notice (`source_pdf/avisoLegalCTE.pdf`) covers portal use and liability. It disclaims accuracy and completeness of the content.
