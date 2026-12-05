r"""Wall-assembly clustering v3.1 (ver2 side, 2026-12-05). Fixes audit findings D1-D6 (AUDIT_SpecSynthAI_2026-12-05.md, 12.3).

    python cluster_assemblies_v3_1.py [path\to\SpecSynth_Production_Catalogue_v3.0.sqlite]

The team script (SpecSynthAI.ver1\SpecSynthAI_Backend\cluster_assemblies.py) and its outputs are NOT changed.
This script reads the catalogue read-only and writes only into this folder:
    assembly_clusters_v3_1.sqlite   same tables as the team file (assembly_clusters, cluster_profiles) + extra columns
    clustering_v3_1_report.json     k selection, before/after comparison, rule counts
    CLUSTERING_V3_1.md              plain-language summary

What changed against the team clustering:
- D1 insulation comes from data, not words: a layer is insulation when its product family is in an insulation
  category (variant -> product -> family -> category) or, without a product link, when its lambda <= 0.06 W/(m K).
- D2 no "has data" flags and no mass in the features (mass is known for under half of the walls); mass stays for display.
- D3 provenance (manufacturer vs computed) is not a feature; the cross-table reports how classes fall into clusters.
- D4 exact duplicate stacks are fitted once; the copies get the same cluster.
- D5 both U-values are kept: stored U (declared panel R where it exists) and U from d/lambda (EN ISO 6946 layer sum,
  same Rsi/Rse as the stored record). The difference is reported, not hidden. Clustering uses the stored U.
- D6 walls without a U-value are not imputed: cluster_id = -1, label "CANNOT VERIFY - no U-value".
  Walls whose layer thicknesses do not add up to the total are flagged (thickness_mismatch = 1).
Fixed seed (42); deterministic.
"""
import json, os, sqlite3, sys, collections
os.environ.setdefault("LOKY_MAX_CPU_COUNT", str(os.cpu_count() or 1))
from pathlib import Path

import numpy as np
import pandas as pd
from sklearn.cluster import KMeans
from sklearn.metrics import silhouette_score, calinski_harabasz_score, davies_bouldin_score
from sklearn.preprocessing import RobustScaler

HERE = Path(__file__).resolve().parent
DEFAULT_DB = HERE.parents[3] / "dataset" / "SpecSynth_Production_Catalogue_v3.0" / "01_Master_Database" / "SpecSynth_Production_Catalogue_v3.0.sqlite"
TEAM_CLUSTERS = HERE.parents[2] / "SpecSynthAI.ver1" / "SpecSynthAI_Backend" / "assembly_clusters.sqlite"
OUT_SQLITE = HERE / "assembly_clusters_v3_1.sqlite"
OUT_JSON = HERE / "clustering_v3_1_report.json"
OUT_MD = HERE / "CLUSTERING_V3_1.md"

INSULATION_CATEGORIES = {"CAT_ADVANCED_INSULATION", "CAT_BIOBASED_INSULATION", "CAT_CELLULAR_GLASS", "CAT_FOAM_PLASTICS",
                         "CAT_MINERAL_WOOL", "CAT_SYNTHETIC_FIBRE", "CAT_SANDWICH_PANELS"}
LAMBDA_INSULATION_MAX = 0.06
SEED = 42


def load(db_path: Path) -> pd.DataFrame:
    con = sqlite3.connect(f"file:{db_path.as_posix()}?mode=ro", uri=True)
    con.row_factory = sqlite3.Row
    asm = pd.DataFrame([dict(r) for r in con.execute("""
        SELECT a.assembly_id, a.assembly_class, a.assembly_name, coalesce(m.manufacturer_name, 'Generic / Computed') AS manufacturer_name,
               a.application, a.total_thickness_mm, a.framing, a.data_status
        FROM assemblies a LEFT JOIN manufacturers m USING(manufacturer_id) ORDER BY a.assembly_id""")])
    perf = {}
    for r in con.execute("SELECT assembly_id, metric, value, value_text, Rsi_m2K_W, Rse_m2K_W FROM assembly_performance ORDER BY performance_id"):
        b = perf.setdefault(r["assembly_id"], {})
        if r["metric"] == "U_value" and "u" not in b and r["value"] is not None:
            b["u"], b["rsi"], b["rse"] = r["value"], r["Rsi_m2K_W"], r["Rse_m2K_W"]
        elif r["metric"] == "mass_per_area" and "mass" not in b:
            b["mass"] = r["value"]
    cat = {r[0]: r[1] for r in con.execute("""
        SELECT v.variant_id, f.category_id FROM product_variants v JOIN products p USING(product_id)
        JOIN material_families f USING(material_family_id)""")}
    layers = collections.defaultdict(list)
    for r in con.execute("SELECT assembly_id, layer_index, variant_id, material_description, thickness_mm, lambda_W_mK FROM assembly_layers ORDER BY assembly_id, layer_index"):
        layers[r["assembly_id"]].append(dict(r))
    con.close()

    rule = collections.Counter()
    recs = []
    for a in asm.to_dict("records"):
        aid = a["assembly_id"]
        L = layers.get(aid, [])
        p = perf.get(aid, {})
        ins_thk, sum_thk, r_layers, lam_known = 0.0, 0.0, 0.0, True
        for l in L:
            t = float(l["thickness_mm"] or 0.0)
            sum_thk += t
            c = cat.get(l["variant_id"])
            lam = l["lambda_W_mK"]
            if c is not None:
                is_ins = c in INSULATION_CATEGORIES
                rule["layer: by product category"] += 1
                rule["layer: insulation by category"] += is_ins
            else:
                is_ins = lam is not None and lam <= LAMBDA_INSULATION_MAX
                rule["layer: no product link -> lambda rule"] += 1
                rule["layer: insulation by lambda <= 0.06"] += is_ins
            if is_ins:
                ins_thk += t
            if lam and lam > 0:
                r_layers += (t / 1000.0) / lam
            else:
                lam_known = False
        u = p.get("u")
        u_dl = None
        if L and lam_known and p.get("rsi") is not None and p.get("rse") is not None:
            u_dl = 1.0 / (p["rsi"] + p["rse"] + r_layers)
        tot = a["total_thickness_mm"]
        recs.append(dict(
            a, u_value_W_m2K=u, u_value_d_lambda_W_m2K=None if u_dl is None else round(u_dl, 4),
            u_rule_diff_pct=None if (u is None or u_dl is None) else round(100.0 * (u_dl - u) / u, 2),
            mass_per_area=p.get("mass"), layer_count=len(L), insulation_thickness_mm=ins_thk,
            insulation_share=(ins_thk / tot) if tot else 0.0, has_framing=int(bool(a.get("framing") and str(a["framing"]).strip())),
            thickness_mismatch=int(bool(tot) and abs(sum_thk - tot) > 1.0),
            stack_key="|".join(f"{l['variant_id'] or l['material_description']}@{l['thickness_mm']}" for l in L),
        ))
    return pd.DataFrame(recs), rule


def label(grp: pd.DataFrame, used: set) -> tuple:
    thk, u = float(grp.total_thickness_mm.median()), float(grp.u_value_W_m2K.median())
    ins, lay = float(grp.insulation_share.median()), float(grp.layer_count.median())
    if ins < 0.05 and lay >= 3:
        base = "Multi-Layer Lined Partitions (little or no insulation)"
    elif ins < 0.05:
        base = "Single / Few-Layer Boards and Masonry"
    elif u <= 0.135 and thk >= 420:
        base = "Ultra-Low U-Value Thick Envelopes"
    elif u <= 0.17:
        base = "Low-Energy External Envelopes"
    elif u <= 0.21 and thk >= 320:
        base = "High-Performance Thick External Walls"
    elif u <= 0.26:
        base = "High-Performance Compact Envelopes"
    elif u >= 0.55:
        base = "Lightly Insulated Partitions"
    else:
        base = "Standard Insulated Walls"
    lbl = base if base not in used else f"{base} ({thk:.0f} mm / U={u:.2f})"
    used.add(lbl)
    desc = (f"Median thickness {thk:.0f} mm, median U {u:.3f} W/(m²·K), ~{lay:.0f} layers, "
            f"insulation {100 * ins:.0f}% of the thickness; {100 * grp.is_mfg.mean():.0f}% manufacturer-catalogued.")
    return lbl, desc


def main():
    db = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_DB
    df, rule = load(db)
    df["is_mfg"] = df.assembly_class.isin(["ACTUAL_MANUFACTURER_SYSTEM", "ACTUAL_MANUFACTURER_PRODUCT_AS_WALL"]).astype(int)
    has_u = df.u_value_W_m2K.notna() & df.total_thickness_mm.notna()
    fit_df = df[has_u].drop_duplicates("stack_key")  # D4: one row per distinct stack
    feats = lambda d: pd.DataFrame({
        "log_thickness": np.log1p(d.total_thickness_mm.astype(float).clip(lower=0)),
        "log_u_value": np.log(d.u_value_W_m2K.astype(float).clip(lower=1e-3)),
        "log_insulation_thk": np.log1p(d.insulation_thickness_mm.astype(float)),
        "insulation_share": d.insulation_share.astype(float).clip(0, 1),
        "layer_count": d.layer_count.astype(float),
        "has_framing": d.has_framing.astype(float),
    })
    scaler = RobustScaler().fit(feats(fit_df))
    X = scaler.transform(feats(fit_df))
    metrics, best_k, best_sil = [], None, -1.0
    for k in range(4, 11):
        km = KMeans(n_clusters=k, n_init=20, random_state=SEED).fit(X)
        lab = km.labels_
        sil = float(silhouette_score(X, lab, sample_size=min(2500, len(X)), random_state=SEED))
        mins = int(pd.Series(lab).value_counts().min())
        metrics.append(dict(k=k, silhouette=round(sil, 4), calinski_harabasz=round(float(calinski_harabasz_score(X, lab)), 1),
                            davies_bouldin=round(float(davies_bouldin_score(X, lab)), 4), min_cluster_size=mins))
        if sil > best_sil and mins >= 25:
            best_k, best_sil = k, sil
    km = KMeans(n_clusters=best_k, n_init=30, random_state=SEED).fit(X)
    Xall = scaler.transform(feats(df[has_u]))
    cid = km.predict(Xall)  # duplicates land with their twin (same features)
    dist = np.linalg.norm(Xall - km.cluster_centers_[cid], axis=1)
    # 2D projection for plots (PCA on the fitted space)
    from sklearn.decomposition import PCA
    pca = PCA(n_components=2, random_state=SEED).fit(X)
    P2 = pca.transform(Xall)
    df["cluster_id"], df["distance_to_centroid"], df["pca_1"], df["pca_2"] = -1, None, None, None
    df.loc[has_u, "cluster_id"] = cid
    df.loc[has_u, "distance_to_centroid"] = np.round(dist, 4)
    df.loc[has_u, "pca_1"], df.loc[has_u, "pca_2"] = np.round(P2[:, 0], 4), np.round(P2[:, 1], 4)

    used, profiles, lab_of, desc_of = set(), [], {}, {}
    for c in sorted(df.cluster_id.unique()):
        g = df[df.cluster_id == c]
        if c == -1:
            lbl, desc = "CANNOT VERIFY - no U-value", "Walls without a stored U-value; not placed (no imputation)."
        else:
            lbl, desc = label(g, used)
        lab_of[c], desc_of[c] = lbl, desc
        profiles.append(dict(cluster_id=int(c), cluster_label=lbl, cluster_description=desc, count=int(len(g)),
                             median_thickness_mm=round(float(g.total_thickness_mm.median()), 1) if g.total_thickness_mm.notna().any() else None,
                             median_u_value_W_m2K=round(float(g.u_value_W_m2K.median()), 4) if g.u_value_W_m2K.notna().any() else None,
                             median_insulation_share=round(float(g.insulation_share.median()), 3),
                             median_layers=round(float(g.layer_count.median()), 1),
                             pct_manufacturer=round(100.0 * float(g.is_mfg.mean()), 1)))
    df["cluster_label"] = df.cluster_id.map(lab_of)
    df["cluster_description"] = df.cluster_id.map(desc_of)

    # Before / after: team clustering (if present) cross-table and the mass split it had
    compare = {}
    if TEAM_CLUSTERS.exists():
        with sqlite3.connect(f"file:{TEAM_CLUSTERS.as_posix()}?mode=ro", uri=True) as tc:
            old = pd.read_sql("SELECT assembly_id, cluster_id AS old_cluster_id FROM assembly_clusters", tc)
            oldp = pd.read_sql("SELECT cluster_id, cluster_label FROM cluster_profiles", tc)
        m = df.merge(old, on="assembly_id", how="left")
        compare["old_silhouette_reported"] = 0.42
        compare["old_k"] = int(oldp.shape[0])
        compare["old_share_with_mass_by_cluster"] = {int(k): round(float(v), 3) for k, v in
                                                     m.groupby("old_cluster_id").mass_per_area.apply(lambda s: s.notna().mean()).items()}
        compare["new_share_with_mass_by_cluster"] = {int(k): round(float(v), 3) for k, v in
                                                     m.groupby("cluster_id").mass_per_area.apply(lambda s: s.notna().mean()).items()}
        compare["cross_table_old_x_new"] = {f"old C{int(a)}": {f"new C{int(b)}": int(n) for b, n in g.cluster_id.value_counts().sort_index().items()}
                                            for a, g in m.dropna(subset=["old_cluster_id"]).groupby("old_cluster_id")}
    report = dict(
        catalogue=str(db), seed=SEED, features=list(feats(fit_df).columns), optimal_k=int(best_k),
        silhouette=round(best_sil, 4), k_selection_metrics=metrics,
        walls_total=int(len(df)), walls_clustered=int(has_u.sum()), walls_without_u_cannot_verify=int((~has_u).sum()),
        distinct_stacks_fitted=int(len(fit_df)), duplicate_walls_not_refitted=int(has_u.sum() - len(fit_df)),
        walls_thickness_mismatch=int(df.thickness_mismatch.sum()),
        walls_with_insulation=int((df.insulation_thickness_mm > 0).sum()),
        insulation_rule_counts=dict(rule),
        u_rules=dict(walls_with_both=int(df.u_rule_diff_pct.notna().sum()),
                     differ_more_than_1pct=int((df.u_rule_diff_pct.abs() > 1).sum()),
                     max_abs_diff_pct=float(df.u_rule_diff_pct.abs().max()) if df.u_rule_diff_pct.notna().any() else None),
        class_by_cluster={str(c): {k: int(v) for k, v in g.assembly_class.value_counts().items()} for c, g in df.groupby("cluster_id")},
        cluster_profiles=profiles, compare_with_team_clustering=compare,
        note="Silhouette values are only roughly comparable with the team's 0.42: features, scaling and the fitted set differ.",
    )

    if OUT_SQLITE.exists():
        OUT_SQLITE.unlink()
    with sqlite3.connect(OUT_SQLITE) as con:
        df[["assembly_id", "cluster_id", "cluster_label", "cluster_description", "pca_1", "pca_2", "distance_to_centroid",
            "u_value_W_m2K", "u_value_d_lambda_W_m2K", "u_rule_diff_pct", "insulation_thickness_mm", "insulation_share",
            "thickness_mismatch"]].to_sql("assembly_clusters", con, index=False)
        pd.DataFrame(profiles).to_sql("cluster_profiles", con, index=False)
        con.execute("CREATE INDEX idx_ac_id ON assembly_clusters(assembly_id)")
        con.execute("CREATE INDEX idx_ac_cid ON assembly_clusters(cluster_id)")
    OUT_JSON.write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")

    md = [f"# Wall clustering v3.1 (ver2 side)", "",
          f"Catalogue: `{db.name}` · seed {SEED} · k = {best_k} · silhouette {best_sil:.3f} (team clustering: 0.42, different features)", "",
          f"- Walls: {len(df)}; clustered {int(has_u.sum())}; **{int((~has_u).sum())} without U-value = CANNOT VERIFY** (not imputed)",
          f"- Distinct stacks fitted: {len(fit_df)} ({int(has_u.sum() - len(fit_df))} duplicate walls take their twin's cluster)",
          f"- Walls with an insulation layer: {int((df.insulation_thickness_mm > 0).sum())} (team script: almost none, because it searched words)",
          f"- Two U rules: {report['u_rules']['differ_more_than_1pct']} walls differ by more than 1 % (max {report['u_rules']['max_abs_diff_pct']} %). Both values are stored.",
          f"- Thickness of layers ≠ total: {int(df.thickness_mismatch.sum())} walls (flagged)", "",
          "| Cluster | Label | Walls | Median mm | Median U | Insulation share | Manufacturer % |", "|---|---|---|---|---|---|---|"]
    for p in profiles:
        md.append(f"| C{p['cluster_id']} | {p['cluster_label']} | {p['count']} | {p['median_thickness_mm']} | {p['median_u_value_W_m2K']} | "
                  f"{p['median_insulation_share']} | {p['pct_manufacturer']} |")
    md += ["", "Features: " + ", ".join(report["features"]) + ". No has-data flags, no mass, no provenance flag.",
           "Files: `assembly_clusters_v3_1.sqlite` (same tables as the team file + extra columns), `clustering_v3_1_report.json`."]
    OUT_MD.write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))


if __name__ == "__main__":
    main()
