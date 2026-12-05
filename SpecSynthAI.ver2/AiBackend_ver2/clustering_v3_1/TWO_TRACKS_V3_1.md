# Two-track clustering v3.1 (ver2 side)

Real data and computed walls are kept apart. Catalogue opened read-only; seed 42.

## Track 1 - Products (real data, 88 core-complete products)

Features: λ, density, Euroclass. Fitted on 72 train products; 16 test products only assigned. k = 7, silhouette train 0.613, test 0.414. Mean share of the main family group per cluster: 0.593.

| Cluster | Label | Products (train/test) | Median λ | Median density | Family groups |
|---|---|---|---|---|---|
| P0 | Lightweight board / masonry, non-combustible (A1/A2) | 6 (5/1) | 0.081 | 440.0 | AAC 2, wood_wool 2, calcium_silicate_board 1, hemp_lime 1 |
| P1 | Insulation, combustible (D-F) | 29 (22/7) | 0.036 | 32.5 | XPS 7, EPS 5, wood_fibre 4, hemp_fibre 3, sheep_wool 3, PIR_PUR_board 2, cellular_glass 2, glass_wool 2, cork 1 |
| P2 | Insulation, non-combustible (A1/A2) | 8 (7/1) | 0.035 | 19.5 | glass_wool 8 |
| P3 | Insulation, non-combustible (A1/A2) | 5 (5/0) | 0.041 | 110.0 | cellular_glass 3, stone_wool 2 |
| P4 | Lightweight board / masonry, combustible (D-F) | 6 (5/1) | 0.12 | 462.0 | CLT 5, LVL 1 |
| P5 | Dense board / masonry, non-combustible (A1/A2) | 24 (20/4) | 0.2105 | 839.0 | gypsum_board 13, AAC 4, fired_clay_masonry 4, cement_board 2, calcium_silicate_board 1 |
| P6 | High-performance insulation, limited combustibility (B-C) | 10 (8/2) | 0.021 | 40.0 | sandwich_panel 6, aerogel 4 |

## Track 2 - Real walls (reference library, 131 walls, not clustered)

| Group | Walls |
|---|---|
| Internal partitions (fire / acoustic systems) | 93 |
| Panel products used as a wall | 31 |
| Other / rule templates | 7 |

With U: 75 · with fire rating: 99 · with sound value: 81.

## Track 3 - Computed walls (PRELIMINARY, 4853 walls)

Equal weight per template. k = 3, silhouette (equal sample per template) 0.423.

| Cluster | Label | Walls | Median U | Templates |
|---|---|---|---|---|
| W0 | Computed: U ≤ 0.15, ~405 mm (mostly internal lining) | 2716 | 0.1462 | T1_INTERNAL_LINING 813, T2_EXTERNAL_INSULATION_NO_FINISH 813, T3_MASONRY_EXTERNAL_INSULATION 667, T4_CLT_EXTERNAL_INSULATION_CEMENT_BOARD 326, T6_V16_CLT_EXTERNAL_INSULATION_CEMENT_BOARD 97 |
| W1 | Computed: U > 0.30, ~60 mm (mostly sandwich panel single layer) | 31 | 0.3311 | T5_SANDWICH_PANEL_SINGLE_LAYER 31 |
| W2 | Computed: U 0.20-0.30, ~293 mm (mostly masonry external insulation) | 2106 | 0.295 | T3_MASONRY_EXTERNAL_INSULATION 818, T1_INTERNAL_LINING 549, T2_EXTERNAL_INSULATION_NO_FINISH 549, T4_CLT_EXTERNAL_INSULATION_CEMENT_BOARD 187, T6_V16_CLT_EXTERNAL_INSULATION_CEMENT_BOARD 3 |

Silhouettes of the three tracks measure different things and are not comparable with each other or with the team's 0.42.
Images: product_media links are carried in `product_clusters.image_or_page_urls` for display; they are not a feature.
