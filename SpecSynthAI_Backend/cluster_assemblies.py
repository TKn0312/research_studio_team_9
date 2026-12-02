import json
import math
import sqlite3
from pathlib import Path
from typing import Any

import numpy as np
import pandas as pd
from sklearn.cluster import KMeans
from sklearn.decomposition import PCA
from sklearn.impute import SimpleImputer
from sklearn.metrics import (
    calinski_harabasz_score,
    davies_bouldin_score,
    silhouette_score,
)
from sklearn.preprocessing import RobustScaler


BASE_DIR = Path(__file__).resolve().parent
V3_DB_PATH = BASE_DIR / "SpecSynth_Production_Catalogue_v3.0.sqlite"
OUT_CSV = BASE_DIR / "assembly_clusters.csv"
OUT_JSON = BASE_DIR / "assembly_clusters.json"
OUT_SQLITE = BASE_DIR / "assembly_clusters.sqlite"

INSULATION_KEYWORDS = (
    "insul", "wool", "pir", "pur", "eps", "xps", "phenolic",
    "aerogel", "fibre", "fiber", "cellulose", "hemp", "cork", "foam", "aclear",
)


def load_v3_assembly_features(db_path: Path = V3_DB_PATH) -> pd.DataFrame:
    """
    Loads all 4,984 wall assemblies from SpecSynth_Production_Catalogue_v3.0.sqlite (read-only)
    and computes structural, geometric, and thermal features for clustering.
    """
    uri = f"file:{db_path.as_posix()}?mode=ro"
    with sqlite3.connect(uri, uri=True) as conn:
        conn.row_factory = sqlite3.Row
        assemblies = [
            dict(r)
            for r in conn.execute(
                """
                SELECT
                    a.assembly_id,
                    a.assembly_class,
                    a.assembly_name,
                    a.manufacturer_id,
                    m.manufacturer_name,
                    a.application,
                    a.total_thickness_mm,
                    a.framing,
                    a.data_status
                FROM assemblies a
                LEFT JOIN manufacturers m ON a.manufacturer_id = m.manufacturer_id
                ORDER BY a.assembly_id ASC
                """
            ).fetchall()
        ]
        perf_rows = conn.execute(
            "SELECT assembly_id, metric, value, value_text FROM assembly_performance"
        ).fetchall()
        layer_rows = conn.execute(
            "SELECT assembly_id, layer_role, material_description, thickness_mm FROM assembly_layers"
        ).fetchall()

    perf_map: dict[str, dict[str, Any]] = {}
    for pr in perf_rows:
        aid = pr["assembly_id"]
        b = perf_map.setdefault(aid, {})
        m = pr["metric"]
        if m == "U_value" and "u_value_W_m2K" not in b:
            b["u_value_W_m2K"] = pr["value"]
        elif m == "R_total" and "r_total_m2K_W" not in b:
            b["r_total_m2K_W"] = pr["value"]
        elif m == "mass_per_area" and "mass_per_area" not in b:
            b["mass_per_area"] = pr["value"]
        elif m == "sound_TLD" and "sound_TLD" not in b:
            b["sound_TLD"] = pr["value"]
        elif m == "fire_resistance" and "fire_resistance" not in b:
            b["fire_resistance"] = pr["value_text"] or (str(pr["value"]) if pr["value"] is not None else None)

    layer_stats: dict[str, dict[str, Any]] = {}
    for lr in layer_rows:
        aid = lr["assembly_id"]
        st = layer_stats.setdefault(aid, {"layer_count": 0, "insulation_thickness_sum_mm": 0.0, "has_insulation_layer": 0})
        st["layer_count"] += 1
        role_desc = f"{lr['layer_role'] or ''} {lr['material_description'] or ''}".lower()
        if any(kw in role_desc for kw in INSULATION_KEYWORDS):
            st["has_insulation_layer"] = 1
            if lr["thickness_mm"] is not None:
                st["insulation_thickness_sum_mm"] += float(lr["thickness_mm"])

    records: list[dict[str, Any]] = []
    for a in assemblies:
        aid = a["assembly_id"]
        p = perf_map.get(aid, {})
        ls = layer_stats.get(aid, {"layer_count": 0, "insulation_thickness_sum_mm": 0.0, "has_insulation_layer": 0})
        u_val = p.get("u_value_W_m2K")
        r_val = p.get("r_total_m2K_W")
        mass_val = p.get("mass_per_area")
        is_mfg = 1 if a["assembly_class"] in ("ACTUAL_MANUFACTURER_SYSTEM", "ACTUAL_MANUFACTURER_PRODUCT_AS_WALL") else 0
        has_framing = 1 if (a.get("framing") and str(a["framing"]).strip()) else 0

        records.append(
            {
                "assembly_id": aid,
                "assembly_class": a["assembly_class"],
                "assembly_name": a["assembly_name"],
                "manufacturer_name": a.get("manufacturer_name") or "Generic / Computed",
                "application": a.get("application") or "",
                "data_status": a["data_status"],
                "total_thickness_mm": a.get("total_thickness_mm"),
                "u_value_W_m2K": u_val,
                "r_total_m2K_W": r_val,
                "mass_per_area": mass_val,
                "has_mass_data": 1 if mass_val is not None else 0,
                "sound_TLD": p.get("sound_TLD"),
                "fire_resistance": p.get("fire_resistance"),
                "layer_count": ls["layer_count"],
                "insulation_thickness_sum_mm": ls["insulation_thickness_sum_mm"],
                "has_insulation_layer": ls["has_insulation_layer"],
                "has_framing": has_framing,
                "is_manufacturer_system": is_mfg,
            }
        )

    return pd.DataFrame(records)


def _interpret_cluster_label(cid: int, grp: pd.DataFrame, used_labels: set[str]) -> tuple[str, str]:
    """
    Generates a meaningful architectural label and description for a cluster
    based on its median physical, thermal, and structural properties.
    """
    med_thk = float(grp["total_thickness_mm"].median()) if grp["total_thickness_mm"].notna().any() else 0.0
    med_u = float(grp["u_value_W_m2K"].median()) if grp["u_value_W_m2K"].notna().any() else 9.9
    med_r = float(grp["r_total_m2K_W"].median()) if grp["r_total_m2K_W"].notna().any() else 0.0
    med_layers = float(grp["layer_count"].median())
    pct_mfg = float(grp["is_manufacturer_system"].mean()) * 100.0
    pct_framing = float(grp["has_framing"].mean()) * 100.0
    pct_insul = float(grp["has_insulation_layer"].mean()) * 100.0
    pct_mass = float(grp["has_mass_data"].mean()) * 100.0

    if pct_mfg >= 75.0 and med_layers >= 4:
        base = "Manufacturer Multi-Layer Fire & Acoustic Partitions"
    elif pct_mfg >= 40.0 and med_layers <= 1.5:
        base = "Single-Layer Insulation & Lining Boards"
    elif med_u <= 0.135 and med_thk >= 420:
        base = "Ultra-Low U-Value Passive House Envelopes"
    elif med_u <= 0.17:
        base = "Low-Energy / Near-Passive External Envelopes"
    elif med_u <= 0.21 and med_thk >= 320:
        base = "High-Performance Thick External Walls"
    elif med_u <= 0.26:
        base = "High-Performance Compact Envelopes"
    elif med_u >= 0.55 and med_thk <= 160:
        base = "Slim Internal & Low-Insulation Partitions"
    elif med_thk <= 230:
        base = "Compact Mid-Thickness Wall Assemblies"
    else:
        base = "Standard External Wall Assemblies"

    label = base
    if label in used_labels:
        label = f"{base} ({med_thk:.0f}mm / U={med_u:.2f})"
    used_labels.add(label)

    desc = (
        f"Median thickness {med_thk:.0f} mm, median U-value {med_u:.3f} W/(m²·K) "
        f"(R_total {med_r:.2f} m²·K/W), ~{med_layers:.0f} layers; "
        f"{pct_insul:.0f}% insulated, {pct_mfg:.0f}% manufacturer-catalogued."
    )
    return label, desc


def run_clustering() -> dict[str, Any]:
    df = load_v3_assembly_features()

    # Log-transform skewed continuous thermal/geometric features before RobustScaler
    feat_df = pd.DataFrame(
        {
            "log_thickness": np.log1p(df["total_thickness_mm"].clip(lower=0)),
            "log_u_value": np.log1p(df["u_value_W_m2K"].clip(lower=0)),
            "log_r_total": np.log1p(df["r_total_m2K_W"].clip(lower=0)),
            "log_mass": np.log1p(df["mass_per_area"].clip(lower=0)),
            "has_mass_data": df["has_mass_data"].astype(float),
            "layer_count": df["layer_count"].astype(float),
            "log_insul_thk": np.log1p(df["insulation_thickness_sum_mm"].clip(lower=0)),
            "has_insulation_layer": df["has_insulation_layer"].astype(float),
            "has_framing": df["has_framing"].astype(float),
            "is_manufacturer_system": df["is_manufacturer_system"].astype(float),
        }
    )

    imputer = SimpleImputer(strategy="median")
    X_imp = imputer.fit_transform(feat_df)

    scaler = RobustScaler()
    X_scaled = scaler.fit_transform(X_imp)

    # PCA for noise reduction (>= 95% variance) and 2D PCA for visualization
    pca_cluster = PCA(n_components=0.95, random_state=42)
    X_pca = pca_cluster.fit_transform(X_scaled)

    pca_2d = PCA(n_components=2, random_state=42)
    X_2d = pca_2d.fit_transform(X_scaled)

    # Evaluate k in [4..10] mathematically
    k_metrics: list[dict[str, Any]] = []
    best_k = 5
    best_sil = -1.0

    for k in range(4, 11):
        km = KMeans(n_clusters=k, n_init=20, random_state=42)
        labels = km.fit_predict(X_pca)
        sil = float(silhouette_score(X_pca, labels, sample_size=min(2500, len(X_pca)), random_state=42))
        ch = float(calinski_harabasz_score(X_pca, labels))
        db = float(davies_bouldin_score(X_pca, labels))
        min_size = int(pd.Series(labels).value_counts().min())
        k_metrics.append(
            {
                "k": k,
                "inertia": round(float(km.inertia_), 2),
                "silhouette": round(sil, 4),
                "calinski_harabasz": round(ch, 2),
                "davies_bouldin": round(db, 4),
                "min_cluster_size": min_size,
            }
        )
        if sil > best_sil and min_size >= 25:
            best_sil = sil
            best_k = k

    # Fit final KMeans with optimal k
    final_km = KMeans(n_clusters=best_k, n_init=30, random_state=42)
    cluster_ids = final_km.fit_predict(X_pca)
    dists = np.linalg.norm(X_pca - final_km.cluster_centers_[cluster_ids], axis=1)

    df["cluster_id"] = cluster_ids.astype(int)
    df["pca_1"] = np.round(X_2d[:, 0], 4)
    df["pca_2"] = np.round(X_2d[:, 1], 4)
    df["distance_to_centroid"] = np.round(dists, 4)

    # Interpret and label each cluster
    used_labels: set[str] = set()
    cluster_profiles: list[dict[str, Any]] = []
    id_to_label: dict[int, str] = {}
    id_to_desc: dict[int, str] = {}

    for cid in sorted(df["cluster_id"].unique()):
        grp = df[df["cluster_id"] == cid]
        lbl, desc = _interpret_cluster_label(int(cid), grp, used_labels)
        id_to_label[int(cid)] = lbl
        id_to_desc[int(cid)] = desc
        cluster_profiles.append(
            {
                "cluster_id": int(cid),
                "cluster_label": lbl,
                "cluster_description": desc,
                "count": int(len(grp)),
                "median_thickness_mm": round(float(grp["total_thickness_mm"].median()), 1) if grp["total_thickness_mm"].notna().any() else None,
                "median_u_value_W_m2K": round(float(grp["u_value_W_m2K"].median()), 4) if grp["u_value_W_m2K"].notna().any() else None,
                "median_r_total_m2K_W": round(float(grp["r_total_m2K_W"].median()), 3) if grp["r_total_m2K_W"].notna().any() else None,
                "median_layers": round(float(grp["layer_count"].median()), 1),
                "pct_manufacturer": round(float(grp["is_manufacturer_system"].mean()) * 100.0, 1),
            }
        )

    df["cluster_label"] = df["cluster_id"].map(id_to_label)
    df["cluster_description"] = df["cluster_id"].map(id_to_desc)

    # 1. Save CSV
    df.to_csv(OUT_CSV, index=False, encoding="utf-8")

    # 2. Save JSON
    payload = {
        "optimal_k": int(best_k),
        "total_assemblies": int(len(df)),
        "pca_components_95pct": int(pca_cluster.n_components_),
        "pca_2d_explained_variance": [round(float(v), 4) for v in pca_2d.explained_variance_ratio_],
        "k_selection_metrics": k_metrics,
        "cluster_profiles": cluster_profiles,
        "assignments": df[
            ["assembly_id", "cluster_id", "cluster_label", "pca_1", "pca_2", "distance_to_centroid"]
        ].to_dict(orient="records"),
    }
    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(payload, f, indent=2, ensure_ascii=False)

    # 3. Save SQLite sidecar
    if OUT_SQLITE.exists():
        OUT_SQLITE.unlink()
    with sqlite3.connect(OUT_SQLITE) as conn:
        df[
            [
                "assembly_id",
                "cluster_id",
                "cluster_label",
                "cluster_description",
                "pca_1",
                "pca_2",
                "distance_to_centroid",
            ]
        ].to_sql("assembly_clusters", conn, index=False, if_exists="replace")
        pd.DataFrame(cluster_profiles).to_sql(
            "cluster_profiles", conn, index=False, if_exists="replace"
        )
        conn.execute("CREATE INDEX idx_ac_id ON assembly_clusters(assembly_id);")
        conn.execute("CREATE INDEX idx_ac_cid ON assembly_clusters(cluster_id);")

    return payload


if __name__ == "__main__":
    res = run_clustering()
    print(f"Optimal k={res['optimal_k']} across {res['total_assemblies']} assemblies (PCA dims={res['pca_components_95pct']})")
    for p in res["cluster_profiles"]:
        print(f"  [C{p['cluster_id']}] {p['cluster_label']} ({p['count']} walls) -> {p['cluster_description']}")
