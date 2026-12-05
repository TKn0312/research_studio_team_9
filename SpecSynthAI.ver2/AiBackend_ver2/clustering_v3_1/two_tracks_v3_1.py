r"""Two-track clustering (ver2 side, 2026-12-05). Real data and computed (synthetic) walls are kept apart.

    python two_tracks_v3_1.py [path\to\SpecSynth_Production_Catalogue_v3.0.sqlite]

Track 1  PRODUCTS (real data): the core-complete thermal products of split_assignments_v3_1.
         Features: log lambda, log density, Euroclass rank (A1=1 ... F=7). Fitted on 'train', 'test' products are
         only assigned (predict), so the test silhouette shows whether the groups hold on unseen products.
         GWP is NOT a feature: EPDs declare it per m2, m3 or kg, so the numbers are not comparable.
Track 2  REAL WALLS: manufacturer systems + products-as-wall (+ rule templates). Too few for clustering: a
         reference library grouped by application, with U, thickness, fire and sound as stored.
Track 3  COMPUTED WALLS (status PRELIMINARY, "hypothetical template combination"): clustered on their own with
         equal weight per template (T1-T6), so the biggest template does not decide the clusters. Uses the
         physics features of cluster_assemblies_v3_1.py (D1-D6 fixes). Labelled "computed" everywhere.

Writes only into this folder: two_tracks_v3_1.sqlite, two_tracks_v3_1_report.json, TWO_TRACKS_V3_1.md.
The catalogue is opened read-only; team files are not changed. Fixed seed 42.
Images: product_media links (if any) are carried along for display only; they are not a clustering feature.
"""
import json, os, re, sqlite3, sys, collections, warnings
os.environ.setdefault("LOKY_MAX_CPU_COUNT", str(os.cpu_count() or 1))
warnings.filterwarnings("ignore", category=UserWarning)
from pathlib import Path

import numpy as np
import pandas as pd
from sklearn.cluster import KMeans
from sklearn.metrics import silhouette_score
from sklearn.preprocessing import RobustScaler

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import cluster_assemblies_v3_1 as walls  # same loader + D1-D6 rules

SEED = 42
OUT_SQLITE = HERE / "two_tracks_v3_1.sqlite"
OUT_JSON = HERE / "two_tracks_v3_1_report.json"
OUT_MD = HERE / "TWO_TRACKS_V3_1.md"
RANK = {"A1": 1, "A2": 2, "B": 3, "C": 4, "D": 5, "E": 6, "F": 7}
BAD = "('CONFLICTED','SUPERSEDED','EXCLUDED')"


def euro_rank(v):
    m = re.match(r"\s*(A1|A2|B|C|D|E|F)\b", str(v or ""))
    return RANK.get(m.group(1)) if m else None


# ------------------------------------------------------------------ Track 1: products
def track_products(con):
    prods = pd.read_sql("""
        SELECT s.product_id, s.family_group, s.country, s.split_v3_1, p.product_name, p.material_family_id,
               coalesce(m.manufacturer_name, '') AS manufacturer_name
        FROM split_assignments_v3_1 s JOIN products p USING(product_id) LEFT JOIN manufacturers m USING(manufacturer_id)
        WHERE s.split_v3_1 IN ('train','test')""", con)
    props = pd.read_sql(f"""
        SELECT product_id, property_name, property_value, numeric_value FROM v_current_properties
        WHERE property_name IN ('thermal_conductivity','density','euroclass','reaction_to_fire')
          AND verification_status NOT IN {BAD}""", con)
    lam = props[(props.property_name == "thermal_conductivity") & props.numeric_value.notna() & (props.numeric_value > 0)].groupby("product_id").numeric_value.median()
    den = props[(props.property_name == "density") & props.numeric_value.notna() & (props.numeric_value > 0)].groupby("product_id").numeric_value.median()
    fr = props[props.property_name.isin(["euroclass", "reaction_to_fire"])].assign(r=lambda d: d.property_value.map(euro_rank)).dropna(subset=["r"])
    fire = fr.groupby("product_id").r.median()
    media = pd.read_sql("SELECT product_id, group_concat(url, ' ') AS image_or_page_urls FROM product_media GROUP BY product_id", con)
    df = prods.assign(lambda_W_mK=prods.product_id.map(lam), density_kg_m3=prods.product_id.map(den),
                      euroclass_rank=prods.product_id.map(fire)).merge(media, on="product_id", how="left")
    df = df.dropna(subset=["lambda_W_mK", "density_kg_m3", "euroclass_rank"])  # all should pass (core-complete)
    F = lambda d: pd.DataFrame({"log_lambda": np.log(d.lambda_W_mK), "log_density": np.log(d.density_kg_m3),
                                "euroclass_rank": d.euroclass_rank.astype(float)})
    tr, te = df[df.split_v3_1 == "train"], df[df.split_v3_1 == "test"]
    sc = RobustScaler().fit(F(tr))
    Xtr, Xte = sc.transform(F(tr)), sc.transform(F(te))
    metrics, best = [], (None, -1)
    for k in range(3, 9):
        km = KMeans(n_clusters=k, n_init=30, random_state=SEED).fit(Xtr)
        mins = int(np.bincount(km.labels_).min())
        s_tr = float(silhouette_score(Xtr, km.labels_))
        lte = km.predict(Xte)
        s_te = float(silhouette_score(Xte, lte)) if len(set(lte)) > 1 else None
        metrics.append(dict(k=k, silhouette_train=round(s_tr, 3), silhouette_test=None if s_te is None else round(s_te, 3), min_cluster_size=mins))
        if mins >= 3 and s_tr > best[1]:
            best = (k, s_tr)
    k = best[0]
    km = KMeans(n_clusters=k, n_init=30, random_state=SEED).fit(Xtr)
    df["cluster_id"] = km.predict(sc.transform(F(df)))
    profiles = []
    for c, g in df.groupby("cluster_id"):
        lm, dn, fr_ = g.lambda_W_mK.median(), g.density_kg_m3.median(), g.euroclass_rank.median()
        kind = ("High-performance insulation" if lm <= 0.025 else "Insulation" if lm <= 0.06 else
                "Lightweight board / masonry" if dn <= 800 else "Dense board / masonry")
        fire_txt = "non-combustible (A1/A2)" if fr_ <= 2 else "limited combustibility (B-C)" if fr_ <= 4 else "combustible (D-F)"
        fams = g.family_group.value_counts()
        profiles.append(dict(track="products", cluster_id=int(c), cluster_label=f"{kind}, {fire_txt}",
                             count=int(len(g)), n_train=int((g.split_v3_1 == "train").sum()), n_test=int((g.split_v3_1 == "test").sum()),
                             median_lambda_W_mK=round(float(lm), 4), median_density_kg_m3=round(float(dn), 1), median_euroclass_rank=float(fr_),
                             family_groups=", ".join(f"{a} {b}" for a, b in fams.items()),
                             countries=", ".join(f"{a} {b}" for a, b in g.country.fillna("?").value_counts().items())))
    lab = {p["cluster_id"]: p["cluster_label"] for p in profiles}
    df["cluster_label"] = df.cluster_id.map(lab)
    # purity: share of the largest family group in each cluster (high = clusters follow material families)
    purity = float(df.groupby("cluster_id").family_group.agg(lambda s: s.value_counts().iloc[0] / len(s)).mean())
    rep = dict(products=int(len(df)), train=int(len(tr)), test=int(len(te)), optimal_k=int(k),
               silhouette_train=round(best[1], 3),
               silhouette_test=next(m["silhouette_test"] for m in metrics if m["k"] == k),
               mean_family_purity=round(purity, 3), k_selection=metrics,
               features=["log_lambda", "log_density", "euroclass_rank"])
    return df, profiles, rep


# ------------------------------------------------------------------ Track 2: real walls
def track_real_walls(con):
    w = pd.read_sql("""
        SELECT a.assembly_id, a.assembly_class, a.assembly_name, coalesce(m.manufacturer_name,'') AS manufacturer_name,
               a.application, a.total_thickness_mm, a.data_status,
               (SELECT value FROM assembly_performance p WHERE p.assembly_id=a.assembly_id AND metric='U_value' AND value IS NOT NULL LIMIT 1) AS u_value_W_m2K,
               (SELECT coalesce(value_text, value) FROM assembly_performance p WHERE p.assembly_id=a.assembly_id AND metric='fire_resistance' LIMIT 1) AS fire_resistance,
               (SELECT coalesce(value_text, value) FROM assembly_performance p WHERE p.assembly_id=a.assembly_id AND metric IN ('sound_Rw_C_Ctr','sound_RA','sound_TLD') LIMIT 1) AS sound,
               (SELECT value FROM assembly_performance p WHERE p.assembly_id=a.assembly_id AND metric='mass_per_area' LIMIT 1) AS mass_kg_m2
        FROM assemblies a LEFT JOIN manufacturers m USING(manufacturer_id)
        WHERE a.assembly_class != 'COMPUTED_TEMPLATE_COMBINATION' ORDER BY a.assembly_class, a.application, a.total_thickness_mm""", con)

    def group(r):
        app = (r.application or "").lower()
        if r.assembly_class == "ACTUAL_MANUFACTURER_PRODUCT_AS_WALL":
            return "Panel products used as a wall"
        if "partition" in app or "internal" in app or (r.u_value_W_m2K is None and r.fire_resistance):
            return "Internal partitions (fire / acoustic systems)"
        if "external" in app or "facade" in app or "envelope" in app:
            return "External wall systems"
        return "Other / rule templates"
    w["library_group"] = w.apply(group, axis=1)
    rep = dict(walls=int(len(w)), by_class={k: int(v) for k, v in w.assembly_class.value_counts().items()},
               by_group={k: int(v) for k, v in w.library_group.value_counts().items()},
               with_u=int(w.u_value_W_m2K.notna().sum()), with_fire=int(w.fire_resistance.notna().sum()), with_sound=int(w["sound"].notna().sum()),
               note="Not clustered: too few distinct real walls; k-means on ~40 points gives clusters of ~4 walls.")
    return w, rep


# ------------------------------------------------------------------ Track 3: computed walls
def track_computed(db):
    df, _ = walls.load(db)
    df = df[(df.assembly_class == "COMPUTED_TEMPLATE_COMBINATION") & df.u_value_W_m2K.notna() & df.total_thickness_mm.notna()].copy()
    df["template"] = df.application.fillna("?")
    fit = df.drop_duplicates("stack_key")
    F = lambda d: pd.DataFrame({
        "log_thickness": np.log1p(d.total_thickness_mm.astype(float)), "log_u_value": np.log(d.u_value_W_m2K.astype(float).clip(lower=1e-3)),
        "log_insulation_thk": np.log1p(d.insulation_thickness_mm.astype(float)), "insulation_share": d.insulation_share.astype(float).clip(0, 1),
        "layer_count": d.layer_count.astype(float), "has_framing": d.has_framing.astype(float)})
    sc = RobustScaler().fit(F(fit))
    X = sc.transform(F(fit))
    wts = (1.0 / fit.template.map(fit.template.value_counts())).values
    wts = wts / wts.mean()
    # silhouette on an equal-size sample per template (same weighting idea; silhouette has no weights)
    smp = pd.concat([g.sample(min(len(g), 150), random_state=SEED) for _, g in fit.groupby("template")])
    Xs = sc.transform(F(smp))
    metrics, best = [], (None, -1)
    for k in range(3, 11):
        km = KMeans(n_clusters=k, n_init=20, random_state=SEED).fit(X, sample_weight=wts)
        ls = km.predict(Xs)
        s = float(silhouette_score(Xs, ls)) if len(set(ls)) > 1 else -1
        mins = int(np.bincount(km.labels_, minlength=k).min())
        metrics.append(dict(k=k, silhouette_equal_template_sample=round(s, 3), min_cluster_size=mins))
        if mins >= 25 and s > best[1]:
            best = (k, s)
    k = best[0]
    km = KMeans(n_clusters=k, n_init=30, random_state=SEED).fit(X, sample_weight=wts)
    df["cluster_id"] = km.predict(sc.transform(F(df)))
    profiles = []
    for c, g in df.groupby("cluster_id"):
        u, t = g.u_value_W_m2K.median(), g.total_thickness_mm.median()
        band = "U ≤ 0.15" if u <= 0.15 else "U 0.15-0.20" if u <= 0.20 else "U 0.20-0.30" if u <= 0.30 else "U > 0.30"
        tmix = g.template.value_counts()
        main = tmix.index[0].split("_", 1)[1].replace("_", " ").lower() if "_" in tmix.index[0] else tmix.index[0]
        profiles.append(dict(track="computed_walls", cluster_id=int(c),
                             cluster_label=f"Computed: {band}, ~{t:.0f} mm (mostly {main})",
                             count=int(len(g)), median_thickness_mm=round(float(t), 1), median_u_value_W_m2K=round(float(u), 4),
                             median_insulation_share=round(float(g.insulation_share.median()), 3),
                             templates=", ".join(f"{a} {b}" for a, b in tmix.items())))
    df["cluster_label"] = df.cluster_id.map({p["cluster_id"]: p["cluster_label"] for p in profiles})
    rep = dict(walls=int(len(df)), distinct_stacks_fitted=int(len(fit)), optimal_k=int(k),
               silhouette_equal_template_sample=round(best[1], 3), k_selection=metrics,
               templates={a: int(b) for a, b in df.template.value_counts().items()},
               weighting="each template has the same total weight in the fit (sample_weight = 1 / walls in its template)",
               status="PRELIMINARY: hypothetical template combinations, U = 1/(Rsi + sum R + Rse), no bridging")
    return df, profiles, rep


def main():
    db = Path(sys.argv[1]) if len(sys.argv) > 1 else walls.DEFAULT_DB
    con = sqlite3.connect(f"file:{db.as_posix()}?mode=ro", uri=True)
    p_df, p_prof, p_rep = track_products(con)
    r_df, r_rep = track_real_walls(con)
    con.close()
    c_df, c_prof, c_rep = track_computed(db)

    if OUT_SQLITE.exists():
        OUT_SQLITE.unlink()
    with sqlite3.connect(OUT_SQLITE) as out:
        p_df.to_sql("product_clusters", out, index=False)
        r_df.to_sql("real_wall_library", out, index=False)
        c_df[["assembly_id", "template", "cluster_id", "cluster_label", "total_thickness_mm", "u_value_W_m2K", "u_value_d_lambda_W_m2K",
              "u_rule_diff_pct", "insulation_thickness_mm", "insulation_share", "layer_count", "thickness_mismatch"]].assign(
            data_kind="COMPUTED (PRELIMINARY)").to_sql("computed_wall_clusters", out, index=False)
        pd.DataFrame(p_prof + c_prof).to_sql("cluster_profiles", out, index=False)
    report = dict(catalogue=str(db), seed=SEED, track_1_products=p_rep, track_2_real_walls=r_rep, track_3_computed_walls=c_rep,
                  product_profiles=p_prof, computed_profiles=c_prof)
    OUT_JSON.write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")

    md = ["# Two-track clustering v3.1 (ver2 side)", "",
          "Real data and computed walls are kept apart. Catalogue opened read-only; seed 42.", "",
          f"## Track 1 - Products (real data, {p_rep['products']} core-complete products)", "",
          f"Features: λ, density, Euroclass. Fitted on {p_rep['train']} train products; {p_rep['test']} test products only assigned. "
          f"k = {p_rep['optimal_k']}, silhouette train {p_rep['silhouette_train']}, test {p_rep['silhouette_test']}. "
          f"Mean share of the main family group per cluster: {p_rep['mean_family_purity']}.", "",
          "| Cluster | Label | Products (train/test) | Median λ | Median density | Family groups |", "|---|---|---|---|---|---|"]
    for p in p_prof:
        md.append(f"| P{p['cluster_id']} | {p['cluster_label']} | {p['count']} ({p['n_train']}/{p['n_test']}) | {p['median_lambda_W_mK']} | "
                  f"{p['median_density_kg_m3']} | {p['family_groups']} |")
    md += ["", f"## Track 2 - Real walls (reference library, {r_rep['walls']} walls, not clustered)", "",
           "| Group | Walls |", "|---|---|"] + [f"| {a} | {b} |" for a, b in r_rep["by_group"].items()]
    md += ["", f"With U: {r_rep['with_u']} · with fire rating: {r_rep['with_fire']} · with sound value: {r_rep['with_sound']}.", "",
           f"## Track 3 - Computed walls (PRELIMINARY, {c_rep['walls']} walls)", "",
           f"Equal weight per template. k = {c_rep['optimal_k']}, silhouette (equal sample per template) {c_rep['silhouette_equal_template_sample']}.", "",
           "| Cluster | Label | Walls | Median U | Templates |", "|---|---|---|---|---|"]
    for p in c_prof:
        md.append(f"| W{p['cluster_id']} | {p['cluster_label']} | {p['count']} | {p['median_u_value_W_m2K']} | {p['templates']} |")
    md += ["", "Silhouettes of the three tracks measure different things and are not comparable with each other or with the team's 0.42.",
           "Images: product_media links are carried in `product_clusters.image_or_page_urls` for display; they are not a feature."]
    OUT_MD.write_text("\n".join(md) + "\n", encoding="utf-8")
    print("\n".join(md))


if __name__ == "__main__":
    main()
