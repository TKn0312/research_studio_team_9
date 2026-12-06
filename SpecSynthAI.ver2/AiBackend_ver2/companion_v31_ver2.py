"""SpecSynth AI.ver2 companion page: catalogue v3.1, two-track clusters, EPD carbon, web results in review.

Read-only: every database is opened with mode=ro. Figures are counted from the files at page load, never typed in.
Sources (all in the installed backend folder):
  SpecSynth_Production_Catalogue_v3.0.sqlite   catalogue (dataset 3.1.0 when install.ps1 found the v3.1 package)
  clustering_v3_1/two_tracks_v3_1.sqlite       two-track clustering v3.1 (two_tracks_v3_1.py)
  clustering_v3_1/assembly_clusters_v3_1.sqlite  v3.1 PCA positions (display only)
  staging_extractions.db                       PDF imports + web-search results waiting for review
"""
from __future__ import annotations

import sqlite3
from pathlib import Path

import pandas as pd
import plotly.express as px
import streamlit as st

import carbon_ver2

HERE = Path(__file__).resolve().parent
CATALOGUE = HERE / "SpecSynth_Production_Catalogue_v3.0.sqlite"
TRACKS = HERE / "clustering_v3_1" / "two_tracks_v3_1.sqlite"
PCA = HERE / "clustering_v3_1" / "assembly_clusters_v3_1.sqlite"
STAGING = HERE / "staging_extractions.db"

# ver2 brand (dark only)
GROUND, BLUE, TEAL, RED, AMBER, MUTED, INK, PANEL = "#0A0A0B", "#4361EE", "#2EC4B6", "#FF5A6E", "#FFB547", "#8892B0", "#F2F3F5", "#141519"
REAL_COLOURS = ["#2EC4B6", "#7D8CFF", "#FFB547"]
COMP_COLOURS = ["#4361EE", "#FF5A6E", "#A78BFA", "#22D3EE"]

st.markdown(f"""
<style>
@import url('https://fonts.googleapis.com/css2?family=Inter:wght@400;600&family=Space+Grotesk:wght@500;700&family=IBM+Plex+Mono&family=Instrument+Serif:ital@1&display=swap');
.stApp {{ background:{GROUND}; color:{INK}; font-family:Inter, 'Segoe UI', sans-serif; }}
h1, h2, h3 {{ font-family:'Space Grotesk', Inter, sans-serif; color:{INK}; }}
.ss-eyebrow {{ font-family:'IBM Plex Mono', Consolas, monospace; text-transform:uppercase; letter-spacing:.08em; font-size:11px; color:{MUTED}; }}
.ss-accent {{ font-family:'Instrument Serif', serif; font-style:italic; color:{BLUE}; }}
.ss-kpi {{ background:{PANEL}; border:1px solid #262830; border-radius:12px; padding:14px 16px; }}
.ss-kpi b {{ font-family:'Space Grotesk', sans-serif; font-size:26px; color:{INK}; }}
.ss-kpi span {{ display:block; color:{MUTED}; font-size:12px; margin-top:2px; }}
.ss-pill {{ display:inline-block; border:1px solid {AMBER}; color:{AMBER}; border-radius:999px; padding:1px 9px; font-size:11px; }}
</style>""", unsafe_allow_html=True)


def ro(path: Path) -> sqlite3.Connection:
    return sqlite3.connect(f"file:{path.as_posix()}?mode=ro", uri=True)


def kpi(col, value, label):
    col.markdown(f'<div class="ss-kpi"><b>{value}</b><span>{label}</span></div>', unsafe_allow_html=True)


def dark(fig, height=460):
    fig.update_layout(template="plotly_dark", paper_bgcolor=GROUND, plot_bgcolor=PANEL, height=height,
                      font=dict(family="Inter, Segoe UI, sans-serif", color=INK), margin=dict(l=10, r=10, t=40, b=10),
                      legend=dict(bgcolor="rgba(0,0,0,0)"))
    return fig


@st.cache_data(show_spinner=False)
def catalogue_stats(path: str, mtime: float) -> dict:
    con = ro(Path(path))
    try:
        info = dict(con.execute("SELECT key, value FROM schema_info").fetchall())
        q = lambda sql: con.execute(sql).fetchone()[0]
        classes = con.execute("SELECT assembly_class, COUNT(*) FROM assemblies GROUP BY 1 ORDER BY 2 DESC").fetchall()
        return {
            "dataset": info.get("dataset_version", "?"), "schema": info.get("schema_version", "?"),
            "products": q("SELECT COUNT(*) FROM products"), "variants": q("SELECT COUNT(*) FROM product_variants"),
            "manufacturers": q("SELECT COUNT(*) FROM manufacturers"), "sources": q("SELECT COUNT(*) FROM sources"),
            "assemblies": q("SELECT COUNT(*) FROM assemblies"),
            "gwp_products": q("SELECT COUNT(DISTINCT product_id) FROM environmental_properties WHERE indicator LIKE 'GWP%'"),
            "a1a3_products": q("SELECT COUNT(DISTINCT product_id) FROM environmental_properties WHERE indicator='GWP-total' AND module='A1-A3'"),
            "classes": classes,
        }
    finally:
        con.close()


@st.cache_data(show_spinner=False)
def tracks(path_t: str, path_p: str, mtime: float):
    con = ro(Path(path_t))
    try:
        real = pd.read_sql("SELECT * FROM real_wall_library", con)
        comp = pd.read_sql("SELECT * FROM computed_wall_clusters", con)
        prof = pd.read_sql("SELECT * FROM cluster_profiles", con)
        prods = pd.read_sql("SELECT * FROM product_clusters", con)
    finally:
        con.close()
    pca = pd.DataFrame()
    if Path(path_p).exists():
        con = ro(Path(path_p))
        try:
            pca = pd.read_sql("SELECT assembly_id, pca_1, pca_2 FROM assembly_clusters WHERE pca_1 IS NOT NULL", con)
            pca["pca_1"] = pd.to_numeric(pca["pca_1"], errors="coerce")
            pca["pca_2"] = pd.to_numeric(pca["pca_2"], errors="coerce")
        finally:
            con.close()
    return real, comp, prof, prods, pca


@st.cache_data(show_spinner=False)
def carbon_table(path: str, mtime: float) -> pd.DataFrame:
    return pd.DataFrame(carbon_ver2.coverage_table(path))


# ------------------------------------------------------------------ header
st.markdown('<div class="ss-eyebrow">SpecSynth.AI · Technical Companion · ver2</div>', unsafe_allow_html=True)
st.markdown('# Catalogue v3.1, <span class="ss-accent">honestly</span> grouped', unsafe_allow_html=True)
st.caption("Read-only view of the installed backend files. Every number below is counted from them when the page loads. "
           "The team's original companion (v3.0) is still in the sidebar.")

if not CATALOGUE.exists():
    st.error(f"Catalogue not found: {CATALOGUE}. Run SpecSynthAI.ver2\\install.ps1.")
    st.stop()

stats = catalogue_stats(str(CATALOGUE), CATALOGUE.stat().st_mtime)
c = st.columns(6)
kpi(c[0], stats["dataset"], f"dataset version (schema {stats['schema']})")
kpi(c[1], f"{stats['products']:,}", "products")
kpi(c[2], f"{stats['variants']:,}", "product variants")
kpi(c[3], f"{stats['manufacturers']:,}", "manufacturers")
kpi(c[4], f"{stats['sources']:,}", "source documents")
kpi(c[5], f"{stats['a1a3_products']:,}", "products with EPD GWP A1–A3")
if stats["dataset"] != "3.1.0":
    st.warning("This backend has the team's v3.0 catalogue, not v3.1. Re-run install.ps1 on a computer that has the dataset package.")

tab_c, tab_p, tab_e, tab_s = st.tabs(["Wall clusters (two tracks)", "Product clusters", "Embodied carbon (EPD)", "Waiting for review"])

# ------------------------------------------------------------------ two-track walls
with tab_c:
    if not TRACKS.exists():
        st.error(f"{TRACKS} not found. install.ps1 copies it from SpecSynthAI.ver2\\AiBackend_ver2\\clustering_v3_1.")
    else:
        real, comp, prof, prods, pca = tracks(str(TRACKS), str(PCA), TRACKS.stat().st_mtime)
        groups = sorted(real["library_group"].unique())
        rcode = {g: f"R{i}" for i, g in enumerate(groups)}
        real["group"] = real["library_group"].map(lambda g: f"{rcode[g]} · {g}")
        cp = prof[prof["track"] == "computed_walls"].set_index("cluster_id")
        comp["group"] = comp["cluster_id"].map(lambda i: f"W{int(i)} · {cp.loc[i, 'cluster_label']} [PRELIMINARY]")
        st.markdown("**Real walls** (manufacturer systems and panels) are a reference library: grouped, not clustered. "
                    "**Computed walls** (layer combinations calculated by the dataset) are clustered separately and are "
                    "<span class='ss-pill'>PRELIMINARY</span>. Mixing the two was the v3.0 problem.", unsafe_allow_html=True)
        k = st.columns(3)
        kpi(k[0], f"{len(real):,}", "real walls (R groups)")
        kpi(k[1], f"{len(comp):,}", "computed walls (W clusters)")
        kpi(k[2], f"{len(groups)} + {len(cp)}", "library groups + clusters")

        pts = pd.concat([real[["assembly_id", "group", "total_thickness_mm", "u_value_W_m2K"]].assign(track="Real walls"),
                         comp[["assembly_id", "group", "total_thickness_mm", "u_value_W_m2K"]].assign(track="Computed walls")])
        view = st.radio("View", ["Thickness × U", "PCA map (display only)"], horizontal=True)
        colours = {g: REAL_COLOURS[i % 3] for i, g in enumerate(sorted(real["group"].unique()))}
        colours.update({g: COMP_COLOURS[i % 4] for i, g in enumerate(sorted(comp["group"].unique()))})
        if view == "Thickness × U":
            d = pts.dropna(subset=["total_thickness_mm", "u_value_W_m2K"])
            fig = px.scatter(d, x="total_thickness_mm", y="u_value_W_m2K", color="group", symbol="track", color_discrete_map=colours,
                             hover_data=["assembly_id"], labels={"total_thickness_mm": "wall thickness (mm)", "u_value_W_m2K": "U (W/m²K)"},
                             opacity=0.75)
            st.caption(f"{len(pts) - len(d):,} walls have no thickness or U and are not drawn.")
        else:
            d = pts.merge(pca, on="assembly_id", how="inner")
            fig = px.scatter(d, x="pca_1", y="pca_2", color="group", symbol="track", color_discrete_map=colours,
                             hover_data=["assembly_id", "total_thickness_mm", "u_value_W_m2K"], opacity=0.75)
            st.caption("PCA positions from the v3.1 run are for display only; the groups are not drawn from them.")
        st.plotly_chart(dark(fig), width="stretch")

        st.markdown('<div class="ss-eyebrow">Group profiles</div>', unsafe_allow_html=True)
        rp = real.groupby("group").agg(walls=("assembly_id", "count"), median_thickness_mm=("total_thickness_mm", "median"),
                                       median_U=("u_value_W_m2K", "median")).reset_index()
        cpp = cp.reset_index().assign(group=lambda x: x["cluster_id"].map(lambda i: f"W{int(i)}"))[
            ["group", "cluster_label", "count", "median_thickness_mm", "median_u_value_W_m2K", "median_insulation_share"]]
        st.dataframe(rp, width="stretch", hide_index=True)
        st.dataframe(cpp.rename(columns={"median_u_value_W_m2K": "median_U"}), width="stretch", hide_index=True)
        st.caption("Source: clustering_v3_1/two_tracks_v3_1.sqlite (two_tracks_v3_1.py). Same groups as the Revit pane's cluster map.")

# ------------------------------------------------------------------ products
with tab_p:
    if TRACKS.exists():
        real, comp, prof, prods, pca = tracks(str(TRACKS), str(PCA), TRACKS.stat().st_mtime)
        pp = prof[prof["track"] == "products"]
        st.markdown(f"{len(prods)} products with the core features (λ, density, reaction to fire) clustered by those features. "
                    "Products without all three are left out rather than filled in.")
        d = prods.dropna(subset=["lambda_W_mK", "density_kg_m3"]).copy()
        d["cluster"] = d["cluster_id"].map(lambda i: f"P{int(i)} · {pp.set_index('cluster_id').loc[i, 'cluster_label']}" if i in set(pp["cluster_id"]) else f"P{i}")
        fig = px.scatter(d, x="density_kg_m3", y="lambda_W_mK", color="cluster", log_x=True,
                         hover_data=["product_name", "manufacturer_name", "family_group", "split_v3_1"],
                         labels={"density_kg_m3": "density (kg/m³, log)", "lambda_W_mK": "λ (W/(m·K))"})
        st.plotly_chart(dark(fig), width="stretch")
        st.dataframe(pp.drop(columns=["track"]), width="stretch", hide_index=True)

# ------------------------------------------------------------------ carbon
with tab_e:
    ct = carbon_table(str(CATALOGUE), CATALOGUE.stat().st_mtime)
    full = ct[ct["gwp_a1a3_kgco2e_m2"].notna()]
    k = st.columns(3)
    kpi(k[0], f"{len(full):,} / {len(ct):,}", "walls with an EPD for every layer")
    kpi(k[1], f"{(ct['covered'] > 0).sum():,}", "walls with at least one EPD layer")
    kpi(k[2], f"{stats['a1a3_products']:,}", "products with GWP A1–A3")
    st.markdown("Wall carbon = sum of each layer's EPD GWP-total A1–A3 per m². A wall gets a total **only when every layer has an "
                "EPD value**; otherwise it is CANNOT VERIFY. Same rule as the Revit pane's Compare tab (carbon_ver2.py).")
    st.info("GWP-total counts carbon stored in timber, cork or wood fibre as negative in A1–A3. It is released again at end of "
            "life (C3/C4), so A1–A3 alone favours bio-based walls. Compare like with like.")
    st.dataframe(ct.groupby(["assembly_class", "status"]).size().rename("walls").reset_index(), width="stretch", hide_index=True)
    if len(full):
        fig = px.histogram(full, x="gwp_a1a3_kgco2e_m2", nbins=40, color_discrete_sequence=[BLUE],
                           labels={"gwp_a1a3_kgco2e_m2": "GWP-total A1–A3 (kg CO2e/m² of wall)"})
        st.plotly_chart(dark(fig, 320), width="stretch")
        st.dataframe(full.sort_values("gwp_a1a3_kgco2e_m2"), width="stretch", hide_index=True)

# ------------------------------------------------------------------ staging
with tab_s:
    if not STAGING.exists():
        st.info("Nothing staged yet (staging_extractions.db does not exist).")
    else:
        con = ro(STAGING)
        try:
            stg = pd.read_sql("SELECT id, product_name, manufacturer, category, product_type, verification_status, source_file, "
                              "source_access_date, created_at FROM staged_products ORDER BY created_at DESC", con)
        finally:
            con.close()
        web = stg[stg["product_type"] == "web search result"]
        st.markdown(f"**{len(stg)}** staged products, **{len(web)}** of them from the web search. All are NEEDS_REVIEW: "
                    "they are not in search results and not in the catalogue until a person checks them.")
        st.dataframe(stg, width="stretch", hide_index=True,
                     column_config={"source_file": st.column_config.LinkColumn("source")})
