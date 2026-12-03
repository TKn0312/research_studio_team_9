"""
Precompute 2D and 3D UMAP, t-SNE, and PCA projections for all 4,984 wall assemblies
in SpecSynth_Production_Catalogue_v3.0.sqlite using the exact same 10-feature
RobustScaler representation as cluster_assemblies.py.

Outputs:
- assembly_clusters.sqlite: adds/replaces table `assembly_projections`
- assembly_clusters.csv: merges `pca_3`, `umap_1`, `umap_2`, `umap_3`, `tsne_1`, `tsne_2`
"""

import sqlite3
from pathlib import Path

import numpy as np
import pandas as pd
import umap
from sklearn.decomposition import PCA
from sklearn.impute import SimpleImputer
from sklearn.manifold import TSNE
from sklearn.preprocessing import RobustScaler

from cluster_assemblies import (
    OUT_CSV,
    OUT_SQLITE,
    V3_DB_PATH,
    load_v3_assembly_features,
)

FEATURE_COLS = [
    "total_thickness_mm",
    "u_value_W_m2K",
    "r_total_m2K_W",
    "mass_per_area",
    "has_mass_data",
    "layer_count",
    "insulation_thickness_sum_mm",
    "has_insulation_layer",
    "has_framing",
    "is_manufacturer_system",
]


def compute_and_store_projections() -> None:
    print("Loading v3.0 assembly features (read-only)...")
    feat_df = load_v3_assembly_features(V3_DB_PATH)
    X_raw = feat_df[FEATURE_COLS].copy()
    X_imp = SimpleImputer(strategy="median").fit_transform(X_raw)
    X_scaled = RobustScaler().fit_transform(X_imp)

    print("Computing 3D PCA...")
    pca_3d = PCA(n_components=3, random_state=42)
    X_pca = pca_3d.fit_transform(X_scaled)
    print(f"  PCA-3D explained variance ratio: {pca_3d.explained_variance_ratio_.round(4).tolist()}")

    print("Computing 2D UMAP...")
    umap_2d = umap.UMAP(
        n_components=2,
        n_neighbors=20,
        min_dist=0.15,
        metric="euclidean",
        random_state=42,
    )
    X_umap2 = umap_2d.fit_transform(X_scaled)

    print("Computing 3D UMAP...")
    umap_3d = umap.UMAP(
        n_components=3,
        n_neighbors=20,
        min_dist=0.15,
        metric="euclidean",
        random_state=42,
    )
    X_umap3 = umap_3d.fit_transform(X_scaled)

    print("Computing 2D t-SNE...")
    tsne_2d = TSNE(
        n_components=2,
        perplexity=35.0,
        learning_rate="auto",
        init="pca",
        random_state=42,
    )
    X_tsne2 = tsne_2d.fit_transform(X_scaled)

    print("Computing 3D t-SNE...")
    tsne_3d = TSNE(
        n_components=3,
        perplexity=35.0,
        learning_rate="auto",
        init="pca",
        random_state=42,
    )
    X_tsne3 = tsne_3d.fit_transform(X_scaled)

    proj_df = pd.DataFrame(
        {
            "assembly_id": feat_df["assembly_id"],
            "pca_1": np.round(X_pca[:, 0], 5),
            "pca_2": np.round(X_pca[:, 1], 5),
            "pca_3": np.round(X_pca[:, 2], 5),
            "umap_1": np.round(X_umap2[:, 0], 5),
            "umap_2": np.round(X_umap2[:, 1], 5),
            "umap3_1": np.round(X_umap3[:, 0], 5),
            "umap3_2": np.round(X_umap3[:, 1], 5),
            "umap3_3": np.round(X_umap3[:, 2], 5),
            "tsne_1": np.round(X_tsne2[:, 0], 5),
            "tsne_2": np.round(X_tsne2[:, 1], 5),
            "tsne3_1": np.round(X_tsne3[:, 0], 5),
            "tsne3_2": np.round(X_tsne3[:, 1], 5),
            "tsne3_3": np.round(X_tsne3[:, 2], 5),
        }
    )

    print(f"Writing `assembly_projections` table to {OUT_SQLITE}...")
    with sqlite3.connect(OUT_SQLITE) as conn:
        proj_df.to_sql("assembly_projections", conn, if_exists="replace", index=False)
        conn.execute(
            "CREATE INDEX IF NOT EXISTS idx_proj_assembly_id ON assembly_projections(assembly_id)"
        )
        conn.commit()

    if OUT_CSV.exists():
        print(f"Updating {OUT_CSV} with projection columns...")
        existing_df = pd.read_csv(OUT_CSV)
        drop_cols = [c for c in ["pca_3", "umap_1", "umap_2", "umap3_1", "umap3_2", "umap3_3", "tsne_1", "tsne_2", "tsne3_1", "tsne3_2", "tsne3_3"] if c in existing_df.columns]
        if drop_cols:
            existing_df = existing_df.drop(columns=drop_cols)
        merged = existing_df.merge(
            proj_df[["assembly_id", "pca_3", "umap_1", "umap_2", "umap3_1", "umap3_2", "umap3_3", "tsne_1", "tsne_2", "tsne3_1", "tsne3_2", "tsne3_3"]],
            on="assembly_id",
            how="left",
        )
        merged.to_csv(OUT_CSV, index=False)

    print(f"Done! Stored projections for {len(proj_df)} assemblies.")


if __name__ == "__main__":
    compute_and_store_projections()
