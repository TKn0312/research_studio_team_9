# SpecSynth.AI — Wall Assembly Clustering Methodology & Usage Guide

## 1. Objective
The v3.0 master database (`SpecSynth_Production_Catalogue_v3.0.sqlite`) contains **4,984** wall assemblies spanning manufacturer partition systems, single-layer insulation/lining boards, and computed multi-layer wall envelopes. Rather than relying on inconsistent marketing categories, we apply unsupervised machine learning (**PCA + K-Means**) to group all 4,984 assemblies into **mathematically derived performance archetypes** (`C0`–`C8`) that architects, BIM managers, and the Revit optimizer can filter and query naturally.

---

## 2. Feature Engineering & Preprocessing (`cluster_assemblies.py`)
All 4,984 assemblies are extracted read-only from `assemblies`, `assembly_layers`, `assembly_performance`, and `manufacturers` without modifying the authoritative v3.0 SQLite file.

### Features Used
1. **Geometric & Layer Structure:**
   - `log1p(total_thickness_mm)` — total wall thickness in mm (log-transformed to reduce right-skew from thick studio/passive walls).
   - `layer_count` — number of constituent material layers in `assembly_layers`.
   - `log1p(insulation_thickness_sum_mm)` & `has_insulation_layer` (binary) — total thickness and presence of cavity/board insulation layers.
   - `has_framing` (binary) — whether steel/timber stud framing metadata is present.
2. **Thermal & Mass Performance:**
   - `log1p(u_value_W_m2K)` — thermal transmittance in $\text{W}/(\text{m}^2\cdot\text{K})$.
   - `log1p(r_total_m2K_W)` — total thermal resistance in $\text{m}^2\cdot\text{K}/\text{W}$.
   - `log1p(mass_per_area)` + `has_mass_data` (binary missingness indicator, avoiding silent imputation bias).
3. **Provenance Archetype:**
   - `is_manufacturer_system` (binary) — distinguishes `ACTUAL_MANUFACTURER_SYSTEM` / `ACTUAL_MANUFACTURER_PRODUCT_AS_WALL` records from `COMPUTED_TEMPLATE_COMBINATION` templates.

### Imputation, Scaling & Dimensionality Reduction
1. **Median Imputation (`SimpleImputer(strategy="median")`)**: Handles missing `U_value` / `R_total` / `mass_per_area` (e.g., one-sided shaft walls) while preserving raw `NULL`s in the master database.
2. **Robust Scaling (`RobustScaler`)**: Centers on the median and scales by the interquartile range (IQR), preventing extreme outliers (e.g., 552 mm studio walls or high-U uninsulated partitions) from distorting cluster centroids.
3. **Principal Component Analysis (`PCA`)**:
   - **Clustering space:** `PCA(n_components=0.95)` reduces the 10 scaled features into **5 orthogonal principal components** capturing $\ge 95\%$ of total variance.
   - **2D visualization space:** `PCA(n_components=2)` projects every assembly to `(pca_1, pca_2)` for 2D cluster mapping (**63.48% + 14.81% = 78.29% variance explained**).

---

## 3. Mathematical Selection of $k$
We evaluated K-Means (`n_init=20`, `random_state=42`) across $k \in [4, 10]$ using **Silhouette Score** (cluster cohesion vs. separation, higher is better), **Calinski-Harabasz Index** (variance ratio, higher is better), and **Davies-Bouldin Index** (cluster overlap, lower is better):

| $k$ | Inertia | Silhouette Score | Calinski-Harabasz | Davies-Bouldin | Min Cluster Size |
| :---: | ---: | :---: | ---: | :---: | :---: |
| 4 | 5313.80 | 0.3930 | 3194.13 | 0.8859 | 81 |
| 5 | 4427.33 | 0.3776 | 3123.83 | 0.8290 | 64 |
| 6 | 3645.10 | 0.4117 | 3248.39 | 0.8115 | 64 |
| 7 | 3072.86 | 0.4103 | 3364.95 | 0.8691 | 63 |
| 8 | 2561.24 | 0.4028 | 3601.68 | 0.8071 | 63 |
| **9** | **2233.07** | **0.4167** | **3705.30** | **0.7927** | **63** |
| 10 | 2007.59 | 0.4076 | 3724.83 | 0.7779 | 63 |

**Result:** **$k = 9$** achieves the highest Silhouette Score (**0.4167**) alongside strong Calinski-Harabasz (**3705.30**) and low Davies-Bouldin (**0.7927**), with every cluster containing at least 63 assemblies.

---

## 4. Interpreted Cluster Profiles ($k = 9$)

| ID | Cluster Label | Count | Median Thickness | Median U-Value | Median $R_{\text{total}}$ | Median Layers | % Manufacturer |
| :---: | :--- | ---: | ---: | ---: | ---: | :---: | :---: |
| **C0** | Standard External Wall Assemblies | 672 | 307.0 mm | 0.3344 | 2.990 | 3.0 | 0.0% |
| **C1** | Single-Layer Insulation & Lining Boards | 63 | 60.0 mm | 0.3413 | 3.020 | 1.0 | 50.8% |
| **C2** | High-Performance Compact Envelopes | 653 | 270.0 mm | 0.2290 | 4.370 | 3.0 | 0.0% |
| **C3** | Ultra-Low U-Value Passive House Envelopes | 1,036 | 472.0 mm | 0.1250 | 7.990 | 3.0 | 0.0% |
| **C4** | Compact Mid-Thickness Wall Assemblies | 449 | 188.0 mm | 0.3860 | 2.590 | 3.0 | 0.0% |
| **C5** | Manufacturer Multi-Layer Fire & Acoustic Partitions | 81 | 134.0 mm | 0.5040 | — | 5.0 | 95.1% |
| **C6** | Slim Internal & Low-Insulation Partitions | 85 | 132.0 mm | 0.7050 | 1.470 | 3.0 | 16.5% |
| **C7** | Low-Energy / Near-Passive External Envelopes | 808 | 382.0 mm | 0.1420 | 7.030 | 3.0 | 0.0% |
| **C8** | High-Performance Thick External Walls | 1,137 | 368.0 mm | 0.1970 | 5.090 | 3.0 | 0.0% |

---

## 5. Output Files & How to Use the Clusters

### Generated Artifacts (`SpecSynthAI_Backend/`)
- **`assembly_clusters.csv`**: Full 4,984-row table with all extracted features + `cluster_id`, `cluster_label`, `cluster_description`, `pca_1`, `pca_2`, and `distance_to_centroid`.
- **`assembly_clusters.json`**: Machine-readable JSON containing `k_selection_metrics`, `cluster_profiles`, and per-`assembly_id` assignments.
- **`assembly_clusters.sqlite`**: Sidecar SQLite database (`assembly_clusters` and `cluster_profiles` tables) joined live by `v3_engine.py`, keeping `SpecSynth_Production_Catalogue_v3.0.sqlite` 100% unmodified.

### How Architects, BIM Managers, and Revit Use Them
1. **Natural-Language Category Drilling in Revit (`AI Spec Assistant`):**
   - Every assembly vector in ChromaDB is indexed with its `[C{id}] {cluster_label}` archetype.
   - An architect can ask *"Ultra-Low U-Value Passive House Envelopes"* or *"Manufacturer Multi-Layer Fire & Acoustic Partitions"* and immediately drill down into that category, with each result card displaying its `C{id} · {cluster_label}` badge.
2. **Coarse-to-Fine Optimization in Revit (C#):**
   - Query `GET /api/clusters` to inspect the 9 archetypes, select target clusters matching the project's thermal/thickness envelope (e.g., `C2` for compact high-performance walls, `C5` for interior fire/acoustic partitions), and restrict genetic algorithm search to that cluster's `assembly_id`s.
3. **Substitute / Closest-Alternative Lookup:**
   - Using `distance_to_centroid` and `(pca_1, pca_2)`, if a selected wall is unavailable or fails a thickness check, the closest assemblies within the same `cluster_id` serve as mathematically similar substitutes.

### Re-running Clustering
```powershell
C:\Users\soumy\specsynth_261024\.venv\Scripts\python.exe cluster_assemblies.py
```
