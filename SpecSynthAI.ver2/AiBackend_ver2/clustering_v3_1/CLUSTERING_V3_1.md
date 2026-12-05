# Wall clustering v3.1 (ver2 side)

Catalogue: `SpecSynth_Production_Catalogue_v3.0.sqlite` · seed 42 · k = 10 · silhouette 0.384 (team clustering: 0.42, different features)

- Walls: 4984; clustered 4928; **56 without U-value = CANNOT VERIFY** (not imputed)
- Distinct stacks fitted: 4866 (62 duplicate walls take their twin's cluster)
- Walls with an insulation layer: 4884 (team script: almost none, because it searched words)
- Two U rules: 1303 walls differ by more than 1 % (max 10.8 %). Both values are stored.
- Thickness of layers ≠ total: 45 walls (flagged)

| Cluster | Label | Walls | Median mm | Median U | Insulation share | Manufacturer % |
|---|---|---|---|---|---|---|
| C-1 | CANNOT VERIFY - no U-value | 56 | 125.0 | None | 0.0 | 87.5 |
| C0 | Low-Energy External Envelopes | 1021 | 402.5 | 0.159 | 0.373 | 0.0 |
| C1 | Ultra-Low U-Value Thick Envelopes | 785 | 492.5 | 0.1171 | 0.487 | 0.0 |
| C2 | Standard Insulated Walls | 586 | 292.5 | 0.3584 | 0.151 | 0.3 |
| C3 | High-Performance Compact Envelopes | 379 | 247.5 | 0.237 | 0.458 | 0.0 |
| C4 | High-Performance Compact Envelopes (338 mm / U=0.24) | 923 | 337.5 | 0.2387 | 0.256 | 0.0 |
| C5 | Standard Insulated Walls (188 mm / U=0.38) | 360 | 187.5 | 0.3776 | 0.27 | 0.0 |
| C6 | Low-Energy External Envelopes (350 mm / U=0.15) | 332 | 350.0 | 0.1499 | 0.519 | 0.0 |
| C7 | Standard Insulated Walls (60 mm / U=0.34) | 62 | 60.0 | 0.3413 | 1.0 | 50.0 |
| C8 | Lightly Insulated Partitions | 153 | 140.0 | 0.5808 | 0.082 | 27.5 |
| C9 | Low-Energy External Envelopes (352 mm / U=0.14) | 327 | 352.5 | 0.1439 | 0.615 | 0.0 |

Features: log_thickness, log_u_value, log_insulation_thk, insulation_share, layer_count, has_framing. No has-data flags, no mass, no provenance flag.
Files: `assembly_clusters_v3_1.sqlite` (same tables as the team file + extra columns), `clustering_v3_1_report.json`.
