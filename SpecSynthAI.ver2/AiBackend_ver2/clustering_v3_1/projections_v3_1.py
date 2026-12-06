r"""Map positions (PCA / UMAP / t-SNE, 2-D and 3-D) for the v3.1 wall clustering (ver2 side, 2026-12-05).

    python projections_v3_1.py [path\to\SpecSynth_Production_Catalogue_v3.0.sqlite]

Used by the ver2 companion (companion_team_v31_ver2.py), which keeps the team companion's look but shows v3.1 data.
Features and scaling are exactly those of cluster_assemblies_v3_1.py (log thickness, log U, log insulation thickness,
insulation share, layer count, framing; RobustScaler fitted on distinct stacks). Walls without a U-value get no
position (CANNOT VERIFY, not imputed). Positions are for display only; distances in UMAP / t-SNE are not physical.
Reads the catalogue read-only; writes only projections_v3_1.sqlite in this folder (same table and columns as the
team's assembly_projections). Fixed seed 42.
"""
import os, sqlite3, sys
os.environ.setdefault("LOKY_MAX_CPU_COUNT", str(os.cpu_count() or 1))
from pathlib import Path

import numpy as np
import pandas as pd
from sklearn.decomposition import PCA
from sklearn.manifold import TSNE
from sklearn.preprocessing import RobustScaler

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from cluster_assemblies_v3_1 import DEFAULT_DB, SEED, load  # same loader as the clustering

OUT = HERE / "projections_v3_1.sqlite"


def feats(d: pd.DataFrame) -> pd.DataFrame:  # identical to cluster_assemblies_v3_1.main()
    return pd.DataFrame({
        "log_thickness": np.log1p(d.total_thickness_mm.astype(float).clip(lower=0)),
        "log_u_value": np.log(d.u_value_W_m2K.astype(float).clip(lower=1e-3)),
        "log_insulation_thk": np.log1p(d.insulation_thickness_mm.astype(float)),
        "insulation_share": d.insulation_share.astype(float).clip(0, 1),
        "layer_count": d.layer_count.astype(float),
        "has_framing": d.has_framing.astype(float),
    })


def main():
    import umap
    db = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_DB
    df, _ = load(db)
    has_u = df.u_value_W_m2K.notna() & df.total_thickness_mm.notna()
    fit_df = df[has_u].drop_duplicates("stack_key")
    scaler = RobustScaler().fit(feats(fit_df))
    sub = df[has_u].reset_index(drop=True)
    X = scaler.transform(feats(sub))
    # tiny jitter so exact duplicate stacks don't sit on one pixel in t-SNE / UMAP (display only)
    rng = np.random.default_rng(SEED)
    Xj = X + rng.normal(0, 1e-3, X.shape)

    out = pd.DataFrame({"assembly_id": sub.assembly_id})
    P = PCA(n_components=3, random_state=SEED).fit(scaler.transform(feats(fit_df))).transform(X)
    out["pca_1"], out["pca_2"], out["pca_3"] = P[:, 0], P[:, 1], P[:, 2]
    U2 = umap.UMAP(n_components=2, n_neighbors=30, min_dist=0.1, random_state=SEED).fit_transform(Xj)
    U3 = umap.UMAP(n_components=3, n_neighbors=30, min_dist=0.1, random_state=SEED).fit_transform(Xj)
    out["umap_1"], out["umap_2"] = U2[:, 0], U2[:, 1]
    out["umap3_1"], out["umap3_2"], out["umap3_3"] = U3[:, 0], U3[:, 1], U3[:, 2]
    T2 = TSNE(n_components=2, perplexity=40, init="pca", random_state=SEED).fit_transform(Xj)
    T3 = TSNE(n_components=3, perplexity=40, init="pca", random_state=SEED).fit_transform(Xj)
    out["tsne_1"], out["tsne_2"] = T2[:, 0], T2[:, 1]
    out["tsne3_1"], out["tsne3_2"], out["tsne3_3"] = T3[:, 0], T3[:, 1], T3[:, 2]
    num = out.columns.drop("assembly_id")
    out[num] = out[num].astype(float).round(4)

    if OUT.exists():
        OUT.unlink()
    with sqlite3.connect(OUT) as con:
        out.to_sql("assembly_projections", con, index=False)
        pd.DataFrame([{"catalogue": str(db), "seed": SEED, "walls_placed": len(out),
                       "walls_without_u": int((~has_u).sum()), "features": ",".join(feats(fit_df).columns),
                       "umap": "n_neighbors=30, min_dist=0.1", "tsne": "perplexity=40, init=pca"}]).to_sql("meta", con, index=False)
    print(f"{len(out)} walls placed, {int((~has_u).sum())} without U (no position) -> {OUT}")


if __name__ == "__main__":
    main()
