"""
SpecSynth.AI — Technical Companion Website (ver2 copy on catalogue v3.1, 2026-12-05)
====================================================================================
Copied from the team's companion_app.py (GitHub, deployed unchanged as team_companion_app.py) so the look,
tabs and controls stay the teammate's. What this copy changes:
  * data: catalogue v3.1 (live counts), the two-track clustering v3.1 (real walls R0-R2 = reference library groups,
    computed walls W0-W2 = K-Means, PRELIMINARY) and UMAP / t-SNE / PCA positions computed on the v3.1 wall features
    (clustering_v3_1/projections_v3_1.py). Walls without a U-value have no position (CANNOT VERIFY, not imputed).
  * fixes: hard-coded v3.0 numbers and texts (k=9, 255 products, cluster names C0-C8) now come from the data;
    the k chart works with the v3.1 report; Pareto works on a copy (no pandas warning) and keeps PRELIMINARY visible;
    use_container_width (deprecated) -> width="stretch".
  * new: product archetypes (track 1) under the cluster map, and tab "05 · Embodied Carbon (EPD)" (carbon_ver2.py).
Read-only: nothing in the catalogue or the cluster files is changed.
Interactive technical companion to the SpecSynth.AI Revit Plugin & v3.1 Catalogue:
  00 · Overview & Provenance
  01 · Cluster Map (UMAP / t-SNE / PCA & k-Selection)
  02 · GA / Pareto Optimisation Explorer
  03 · Database & Staging Explorer (v3.0 + staging_extractions.db)
"""

from __future__ import annotations

import html
import io
import json
import sqlite3
from pathlib import Path
from typing import Any

import numpy as np
import pandas as pd
import plotly.express as px
import plotly.graph_objects as go
from plotly.subplots import make_subplots
import streamlit as st
import streamlit.components.v1 as components

from staging_store import STAGING_DB_DEFAULT
from v3_engine import CLUSTERS_DB_DEFAULT, V3_DB_DEFAULT, V3CatalogueEngine

BASE_DIR = Path(__file__).resolve().parent
CLUSTERS_JSON = BASE_DIR / "assembly_clusters.json"  # team v3.0 metadata (only used if the v3.1 files are missing)
V31_DIR = BASE_DIR / "clustering_v3_1"
TRACKS_DB = V31_DIR / "two_tracks_v3_1.sqlite"
WALLS_V31_DB = V31_DIR / "assembly_clusters_v3_1.sqlite"
PROJ_V31_DB = V31_DIR / "projections_v3_1.sqlite"
TRACKS_REPORT = V31_DIR / "two_tracks_v3_1_report.json"

# ---------------------------------------------------------------------------
# SpecSynth.AI Visual Identity Tokens (1:1 match with SpecSynthTheme.cs)
# ---------------------------------------------------------------------------
BG_CANVAS = "#080A10"
BG_CARD = "#10131C"
BG_ELEVATED = "#151926"
BG_INPUT = "#0B0E16"
BORDER_SUBTLE = "#1F2433"
BORDER_STRONG = "#2E364D"
COBALT = "#3B5BFF"
COBALT_HOVER = "#4F6BF7"
PERIWINKLE = "#7C8CFF"
EMERALD = "#10B981"
PASS_BG = "#0D2B26"
PASS_BORDER = "#1E4E45"
CORAL = "#F87171"
FAIL_BG = "#2E1418"
FAIL_BORDER = "#5C2229"
AMBER = "#FBBF24"
CV_BG = "#2A2012"
CV_BORDER = "#543E1A"
TEXT_PRIMARY = "#F9FAFB"
TEXT_SECONDARY = "#9CA3AF"
TEXT_EYEBROW = "#6E778B"
UI_FONT = "'Segoe UI', 'Inter', sans-serif"
MONO_FONT = "'Consolas', 'Cascadia Mono', monospace"

CLUSTER_PALETTE = [
    "#3B5BFF",  # C0 - Cobalt
    "#10B981",  # C1 - Emerald
    "#7C8CFF",  # C2 - Periwinkle
    "#FBBF24",  # C3 - Amber
    "#F87171",  # C4 - Coral
    "#22D3EE",  # C5 - Cyan
    "#A78BFA",  # C6 - Violet
    "#F472B6",  # C7 - Rose
    "#34D399",  # C8 - Mint
]

# Matches SpecSynthTheme.CreateHexagonLogo (pointy-top hex, 6 radial spokes, center node)
HEX_LOGO_SVG = """
<svg width="36" height="36" viewBox="0 0 36 36" fill="none" xmlns="http://www.w3.org/2000/svg">
  <polygon points="18,2 31.86,10 31.86,26 18,34 4.14,26 4.14,10" fill="#121B38" stroke="#4F6BF7" stroke-width="2"/>
  <line x1="18" y1="18" x2="18" y2="2" stroke="#3B5BFF" stroke-width="1.5"/>
  <line x1="18" y1="18" x2="31.86" y2="10" stroke="#3B5BFF" stroke-width="1.5"/>
  <line x1="18" y1="18" x2="31.86" y2="26" stroke="#3B5BFF" stroke-width="1.5"/>
  <line x1="18" y1="18" x2="18" y2="34" stroke="#3B5BFF" stroke-width="1.5"/>
  <line x1="18" y1="18" x2="4.14" y2="26" stroke="#3B5BFF" stroke-width="1.5"/>
  <line x1="18" y1="18" x2="4.14" y2="10" stroke="#3B5BFF" stroke-width="1.5"/>
  <circle cx="18" cy="18" r="3.6" fill="#7C8CFF" stroke="#4F6BF7" stroke-width="1"/>
</svg>
"""


# ---------------------------------------------------------------------------
# Page Config & Custom CSS
# ---------------------------------------------------------------------------
st.set_page_config(
    page_title="SpecSynth.AI — Technical Companion",
    page_icon="⬡",
    layout="wide",
    initial_sidebar_state="collapsed",
)


def render_html(html: str) -> None:
    """Render HTML without leading indentation so Markdown never turns it into a <pre><code> block."""
    cleaned = "\n".join(line.lstrip() for line in html.splitlines() if line.strip())
    st.markdown(cleaned, unsafe_allow_html=True)


def spacer(px: int = 24) -> None:
    st.markdown(f"<div style='height:{px}px;'></div>", unsafe_allow_html=True)


def inject_theme_css() -> None:
    st.markdown(
        f"""
        <style>
        .stApp {{
            background-color: {BG_CANVAS};
            color: {TEXT_PRIMARY};
            font-family: {UI_FONT};
        }}
        .block-container {{
            max-width: 1360px;
            padding: 2.2rem 3rem 4.5rem 3rem;
        }}
        [data-testid="stSidebar"], [data-testid="collapsedControl"] {{
            display: none !important;
        }}
        [data-testid="stHeader"], [data-testid="stToolbar"] {{
            display: none !important;
        }}
        code, pre {{
            font-family: {MONO_FONT} !important;
        }}
        .ss-header-card {{
            background: linear-gradient(135deg, {BG_CARD} 0%, #0D1120 100%);
            border: 1px solid {BORDER_STRONG};
            border-radius: 14px;
            padding: 20px 26px;
            margin-bottom: 24px;
            display: flex;
            align-items: center;
            justify-content: space-between;
            flex-wrap: wrap;
            gap: 16px;
        }}
        .ss-brand {{
            display: flex;
            align-items: center;
            gap: 14px;
        }}
        .ss-wordmark {{
            font-size: 1.6rem;
            font-weight: 700;
            letter-spacing: -0.02em;
            color: {TEXT_PRIMARY};
            margin: 0;
            line-height: 1.15;
        }}
        .ss-wordmark em {{
            color: {PERIWINKLE};
            font-style: italic;
        }}
        .ss-subtitle {{
            font-size: 0.88rem;
            color: {TEXT_SECONDARY};
            margin: 4px 0 0 0;
        }}
        .ss-eyebrow {{
            font-size: 0.72rem;
            font-weight: 700;
            text-transform: uppercase;
            letter-spacing: 0.1em;
            color: {TEXT_EYEBROW};
            margin-bottom: 6px;
        }}
        .ss-kpi-grid {{
            display: grid;
            grid-template-columns: repeat(auto-fit, minmax(175px, 1fr));
            gap: 16px;
            margin-bottom: 26px;
        }}
        .ss-kpi-card {{
            background-color: {BG_CARD};
            border: 1px solid {BORDER_SUBTLE};
            border-radius: 12px;
            padding: 20px 22px;
            transition: border-color 0.2s ease;
        }}
        .ss-kpi-card:hover {{
            border-color: {BORDER_STRONG};
        }}
        .ss-kpi-label {{
            font-size: 0.72rem;
            text-transform: uppercase;
            letter-spacing: 0.08em;
            color: {TEXT_EYEBROW};
            font-weight: 600;
            margin-bottom: 6px;
        }}
        .ss-kpi-value {{
            font-size: 1.7rem;
            font-weight: 700;
            color: {TEXT_PRIMARY};
            line-height: 1.15;
        }}
        .ss-kpi-sub {{
            font-size: 0.78rem;
            color: {PERIWINKLE};
            margin-top: 5px;
        }}
        .ss-badge {{
            display: inline-block;
            padding: 4px 12px;
            border-radius: 999px;
            font-size: 0.72rem;
            font-weight: 700;
            letter-spacing: 0.05em;
            border: 1px solid transparent;
        }}
        .ss-badge-pass {{
            background-color: {PASS_BG};
            color: {EMERALD};
            border-color: {PASS_BORDER};
        }}
        .ss-badge-warn {{
            background-color: {CV_BG};
            color: {AMBER};
            border-color: {CV_BORDER};
        }}
        .ss-badge-fail {{
            background-color: {FAIL_BG};
            color: {CORAL};
            border-color: {FAIL_BORDER};
        }}
        .ss-badge-cobalt {{
            background-color: rgba(59, 91, 255, 0.16);
            color: {PERIWINKLE};
            border-color: rgba(79, 107, 247, 0.45);
        }}
        .ss-section-box {{
            background-color: {BG_CARD};
            border: 1px solid {BORDER_SUBTLE};
            border-radius: 12px;
            padding: 20px 24px;
            margin-bottom: 22px;
        }}
        .stTabs [data-baseweb="tab-list"] {{
            gap: 10px;
            border-bottom: 1px solid {BORDER_SUBTLE};
            padding-bottom: 6px;
            margin-bottom: 18px;
        }}
        .stTabs [data-baseweb="tab"] {{
            background-color: {BG_CARD};
            border: 1px solid {BORDER_SUBTLE};
            border-radius: 10px 10px 0 0;
            color: {TEXT_SECONDARY};
            padding: 10px 20px;
            font-weight: 600;
            font-size: 0.9rem;
        }}
        .stTabs [aria-selected="true"] {{
            background-color: rgba(59, 91, 255, 0.16) !important;
            border-color: {COBALT_HOVER} !important;
            color: {TEXT_PRIMARY} !important;
        }}
        [data-testid="stMetric"] {{
            background-color: {BG_CARD};
            border: 1px solid {BORDER_SUBTLE};
            border-radius: 10px;
            padding: 12px 16px;
        }}
        </style>
        """,
        unsafe_allow_html=True,
    )


def apply_plotly_theme(fig: go.Figure, title: str = "", height: int = 500) -> go.Figure:
    fig.update_layout(
        title=dict(text=title, font=dict(color=TEXT_PRIMARY, size=15)),
        paper_bgcolor=BG_CARD,
        plot_bgcolor=BG_CANVAS,
        font=dict(color=TEXT_PRIMARY, family="Inter, Segoe UI, sans-serif", size=12),
        height=height,
        margin=dict(l=40, r=24, t=48, b=40),
        legend=dict(
            bgcolor="rgba(16, 19, 28, 0.85)",
            bordercolor=BORDER_SUBTLE,
            borderwidth=1,
            font=dict(color=TEXT_PRIMARY, size=11),
        ),
        xaxis=dict(gridcolor=BORDER_SUBTLE, zerolinecolor=BORDER_SUBTLE),
        yaxis=dict(gridcolor=BORDER_SUBTLE, zerolinecolor=BORDER_SUBTLE),
    )
    return fig


def _short_text(value, limit: int = 42) -> str:
    if value is None or (isinstance(value, float) and pd.isna(value)):
        return "—"
    text = str(value).strip()
    if not text or text.lower() in ("nan", "none", "null"):
        return "—"
    return text if len(text) <= limit else text[: limit - 1] + "…"


def add_compact_hover(df: pd.DataFrame) -> pd.DataFrame:
    """Add short hover columns (name, cluster, U-value, thickness, status) for the projection scatter plots."""
    out = df.copy()
    name_src = out["assembly_name"] if "assembly_name" in out.columns else out.get("assembly_id", pd.Series("", index=out.index))
    out["_hv_name"] = name_src.map(_short_text)
    tag = out["cluster_tag"].map(_short_text) if "cluster_tag" in out.columns else "—"
    out["_hv_cluster"] = tag
    if "u_value_W_m2K" in out.columns:
        u = pd.to_numeric(out["u_value_W_m2K"], errors="coerce")
        out["_hv_u"] = u.map(lambda v: "—" if pd.isna(v) else f"{v:.2f} W/m²K")
    else:
        out["_hv_u"] = "—"
    if "total_thickness_mm" in out.columns:
        t = pd.to_numeric(out["total_thickness_mm"], errors="coerce")
        out["_hv_t"] = t.map(lambda v: "—" if pd.isna(v) else f"{v:.0f} mm")
    else:
        out["_hv_t"] = "—"
    out["_hv_status"] = out["data_status"].map(_short_text) if "data_status" in out.columns else "—"
    return out


COMPACT_HOVER_COLS = ["_hv_name", "_hv_cluster", "_hv_u", "_hv_t", "_hv_status"]
COMPACT_HOVER_TEMPLATE = (
    "<b>%{customdata[0]}</b><br>"
    "Cluster %{customdata[1]} · U %{customdata[2]}<br>"
    "%{customdata[3]} · %{customdata[4]}"
    "<extra></extra>"
)


def apply_compact_hover(fig: go.Figure) -> go.Figure:
    """Short hover box (name, cluster, U-value, thickness, status) in a dark label, instead of every column."""
    fig.update_traces(hovertemplate=COMPACT_HOVER_TEMPLATE)
    fig.update_layout(
        hoverlabel=dict(
            bgcolor="rgba(16, 19, 28, 0.94)",
            bordercolor=BORDER_SUBTLE,
            font=dict(color=TEXT_PRIMARY, size=11, family="Inter, Segoe UI, sans-serif"),
            align="left",
        )
    )
    return fig


def render_animated_3d_plotly(
    fig: go.Figure,
    div_id: str,
    height: int = 560,
    auto_orbit: bool = True,
) -> None:
    """Render a 3D Plotly scatter with smooth WebGL auto-orbit camera animation.

    The title and the orbit button sit in a header bar above the plot, so they never overlap Plotly's toolbar;
    the legend goes below the plot.
    """
    HEADER_PX = 44
    title_text = ""
    if fig.layout.title is not None and fig.layout.title.text:
        title_text = html.escape(str(fig.layout.title.text))
    fig.update_layout(
        title=dict(text=""),
        autosize=True,
        height=height,
        margin=dict(l=10, r=10, t=34, b=10),
        legend=dict(orientation="h", yanchor="top", y=-0.02, xanchor="center", x=0.5, title_text=""),
        scene=dict(
            bgcolor=BG_CANVAS,
            xaxis=dict(gridcolor=BORDER_SUBTLE, zerolinecolor=BORDER_SUBTLE, showbackground=False),
            yaxis=dict(gridcolor=BORDER_SUBTLE, zerolinecolor=BORDER_SUBTLE, showbackground=False),
            zaxis=dict(gridcolor=BORDER_SUBTLE, zerolinecolor=BORDER_SUBTLE, showbackground=False),
            camera=dict(eye=dict(x=1.65, y=0.0, z=0.72)),
        ),
    )
    inner_html = fig.to_html(
        include_plotlyjs="cdn",
        full_html=False,
        div_id=div_id,
        config={"displayModeBar": True, "responsive": True},
    )
    initial_state = "true" if auto_orbit else "false"
    btn_label = "⏸ Pause Orbit" if auto_orbit else "▶ Auto-Orbit"
    wrapper_html = f"""
    <div style="position:relative;background:{BG_CARD};border:1px solid {BORDER_SUBTLE};border-radius:10px;overflow:hidden;">
      <div style="display:flex;align-items:center;justify-content:space-between;gap:12px;
          height:{HEADER_PX}px;box-sizing:border-box;padding:0 12px 0 16px;border-bottom:1px solid {BORDER_SUBTLE};">
        <span style="color:{TEXT_PRIMARY};font-family:Inter,Segoe UI,sans-serif;font-size:15px;font-weight:600;
            white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">{title_text}</span>
        <button id="{div_id}_btn" style="flex:0 0 auto;
          background:rgba(16,19,28,0.88);color:{PERIWINKLE};
          border:1px solid {COBALT};border-radius:999px;
          padding:4px 12px;font-size:12px;font-weight:600;cursor:pointer;
          font-family:Inter,Segoe UI,sans-serif;">
        {btn_label}
        </button>
      </div>
      {inner_html}
    </div>
    <script>
      (function() {{
        const gd = document.getElementById("{div_id}");
        const btn = document.getElementById("{div_id}_btn");
        if (!gd || !btn) return;
        let orbiting = {initial_state};
        let angle = 0.0;
        const radius = 1.68;
        let lastTime = performance.now();

        function updateBtn() {{
          btn.textContent = orbiting ? "⏸ Pause Orbit" : "▶ Auto-Orbit";
        }}

        btn.addEventListener("click", function() {{
          orbiting = !orbiting;
          lastTime = performance.now();
          updateBtn();
        }});

        ["mousedown", "wheel", "touchstart"].forEach(function(evt) {{
          gd.addEventListener(evt, function() {{
            if (orbiting) {{
              orbiting = false;
              updateBtn();
            }}
          }}, {{ passive: true }});
        }});

        function step(now) {{
          const dt = (now - lastTime) / 1000.0;
          lastTime = now;
          if (orbiting && window.Plotly) {{
            angle += dt * 0.42;
            const eye = {{
              x: radius * Math.cos(angle),
              y: radius * Math.sin(angle),
              z: 0.72
            }};
            Plotly.relayout(gd, {{ "scene.camera.eye": eye }}).catch(function() {{}});
          }}
          requestAnimationFrame(step);
        }}
        requestAnimationFrame(step);
      }})();
    </script>
    """
    components.html(wrapper_html, height=height + HEADER_PX + 14)


# ---------------------------------------------------------------------------
# Cached Data Loaders (Read-only for v3.0)
# ---------------------------------------------------------------------------
@st.cache_resource
def get_engine() -> V3CatalogueEngine:
    return V3CatalogueEngine(
        db_path=V3_DB_DEFAULT,
        clusters_db_path=CLUSTERS_DB_DEFAULT,
    )


@st.cache_data(ttl=300)
def load_stats() -> dict[str, Any]:
    return get_engine().get_stats()


def _ro_sql(path: Path, sql: str) -> pd.DataFrame:
    with sqlite3.connect(f"file:{Path(path).as_posix()}?mode=ro", uri=True) as conn:
        return pd.read_sql_query(sql, conn)


@st.cache_data(ttl=300)
def load_catalogue_info() -> dict[str, Any]:
    """dataset version + EPD counts, read live from the installed catalogue."""
    with sqlite3.connect(f"file:{Path(V3_DB_DEFAULT).as_posix()}?mode=ro", uri=True) as conn:
        info = dict(conn.execute("SELECT key, value FROM schema_info").fetchall())
        q = lambda sql: conn.execute(sql).fetchone()[0]
        return {
            "dataset": info.get("dataset_version", "?"),
            "schema": info.get("schema_version", "?"),
            "sources": q("SELECT COUNT(*) FROM sources"),
            "a1a3_products": q("SELECT COUNT(DISTINCT product_id) FROM environmental_properties "
                               "WHERE indicator='GWP-total' AND module='A1-A3'"),
        }


@st.cache_data(ttl=300)
def load_assemblies_with_projections() -> pd.DataFrame:
    """v3.1: two-track group per wall (R = real-wall library group, W = computed cluster) + v3.1 map positions.
    Falls back to the team's v3.0 clusters and projections only if the v3.1 files are missing."""
    if TRACKS_DB.exists() and PROJ_V31_DB.exists():
        df = pd.DataFrame(get_engine().fetch_all_assemblies_summary())
        df = df.drop(columns=[c for c in df.columns if c.startswith(("cluster_", "pca_", "umap", "tsne"))
                              or c in ("distance_to_centroid",)], errors="ignore")
        real = _ro_sql(TRACKS_DB, "SELECT assembly_id, library_group FROM real_wall_library")
        groups = sorted(real["library_group"].dropna().unique().tolist())
        gid = {g: i for i, g in enumerate(groups)}
        real["cluster_tag"] = real["library_group"].map(lambda g: f"R{gid[g]}")
        real["cluster_label"] = "Real walls: " + real["library_group"]
        real["track"] = "Real walls (library, not clustered)"
        comp = _ro_sql(TRACKS_DB, "SELECT assembly_id, cluster_id, cluster_label FROM computed_wall_clusters")
        comp["cluster_tag"] = comp["cluster_id"].map(lambda c: f"W{int(c)}")
        comp["cluster_label"] = comp["cluster_label"] + " [PRELIMINARY]"
        comp["track"] = "Computed walls (PRELIMINARY)"
        tracks = pd.concat([real[["assembly_id", "cluster_tag", "cluster_label", "track"]],
                            comp[["assembly_id", "cluster_tag", "cluster_label", "track"]]], ignore_index=True)
        df = df.merge(tracks, on="assembly_id", how="left")
        df["cluster_tag"] = df["cluster_tag"].fillna("Unassigned")
        if WALLS_V31_DB.exists():
            w = _ro_sql(WALLS_V31_DB, "SELECT assembly_id, cluster_id AS wall_cluster_id, u_value_d_lambda_W_m2K, "
                                      "u_rule_diff_pct, insulation_share, thickness_mismatch FROM assembly_clusters")
            w["wall_cluster_v31"] = w["wall_cluster_id"].map(lambda c: "CANNOT VERIFY (no U)" if int(c) < 0 else f"C{int(c)}")
            df = df.merge(w.drop(columns=["wall_cluster_id"]), on="assembly_id", how="left")
        df = df.merge(_ro_sql(PROJ_V31_DB, "SELECT * FROM assembly_projections"), on="assembly_id", how="left")
        df.attrs["source"] = "v3.1"
        return df

    engine = get_engine()
    rows = engine.fetch_all_assemblies_summary()
    df = pd.DataFrame(rows)
    clusters_db_path = Path(CLUSTERS_DB_DEFAULT)
    if clusters_db_path.exists():
        uri = f"file:{clusters_db_path.as_posix()}?mode=ro"
        with sqlite3.connect(uri, uri=True) as conn:
            tables = {
                r[0]
                for r in conn.execute(
                    "SELECT name FROM sqlite_master WHERE type='table'"
                ).fetchall()
            }
            if "assembly_projections" in tables:
                proj_df = pd.read_sql_query("SELECT * FROM assembly_projections", conn)
                df = df.merge(proj_df, on="assembly_id", how="left")
    if "cluster_id" in df.columns:
        df["cluster_tag"] = df["cluster_id"].apply(
            lambda x: f"C{int(x)}" if pd.notna(x) else "Unassigned"
        )
    return df


@st.cache_data(ttl=300)
def load_products_df() -> pd.DataFrame:
    return pd.DataFrame(get_engine().fetch_all_products_summary())


@st.cache_data(ttl=300)
def load_clusters_meta() -> dict[str, Any]:
    """v3.1: k selection of the computed-wall clusters + profiles of all groups (R real, W computed, P products)."""
    if TRACKS_DB.exists():
        meta: dict[str, Any] = {"source": "v3.1"}
        rep_ = json.loads(TRACKS_REPORT.read_text(encoding="utf-8")) if TRACKS_REPORT.exists() else {}
        t3 = rep_.get("track_3_computed_walls", {})
        meta["optimal_k"] = t3.get("optimal_k", 3)
        meta["silhouette"] = t3.get("silhouette_equal_template_sample")
        meta["k_selection_metrics"] = [
            {"k": m["k"], "silhouette": m.get("silhouette_equal_template_sample"), "min_cluster_size": m.get("min_cluster_size")}
            for m in t3.get("k_selection", [])]
        meta["products_track"] = {k: v for k, v in rep_.get("track_1_products", {}).items() if k != "k_selection"}
        lib = _ro_sql(TRACKS_DB, "SELECT library_group, total_thickness_mm, u_value_W_m2K, fire_resistance, sound "
                                 "FROM real_wall_library")
        profiles = []
        for i, g in enumerate(sorted(lib["library_group"].dropna().unique().tolist())):
            sub = lib[lib["library_group"] == g]
            profiles.append({
                "tag": f"R{i}", "cluster_id": i, "cluster_label": f"Real walls: {g}", "count": int(len(sub)),
                "median_thickness_mm": sub["total_thickness_mm"].median(), "median_u_value_W_m2K": sub["u_value_W_m2K"].median(),
                "cluster_description": (f"Manufacturer walls kept as a reference library (not clustered). "
                                        f"With U: {int(sub['u_value_W_m2K'].notna().sum())} · with fire rating: "
                                        f"{int(sub['fire_resistance'].notna().sum())} · with sound value: {int(sub['sound'].notna().sum())}."),
            })
        cp = _ro_sql(TRACKS_DB, "SELECT * FROM cluster_profiles ORDER BY track, cluster_id")
        n_real = len(profiles)
        for r in cp[cp["track"] == "computed_walls"].to_dict("records"):
            profiles.append({
                "tag": f"W{int(r['cluster_id'])}", "cluster_id": n_real + int(r["cluster_id"]),
                "cluster_label": f"{r['cluster_label']} [PRELIMINARY]", "count": int(r["count"]),
                "median_thickness_mm": r["median_thickness_mm"], "median_u_value_W_m2K": r["median_u_value_W_m2K"],
                "median_insulation_share": r["median_insulation_share"],
                "cluster_description": f"Physics-computed layer combinations (PRELIMINARY). Templates: {r['templates']}.",
            })
        meta["cluster_profiles"] = profiles
        meta["product_profiles"] = cp[cp["track"] == "products"].to_dict("records")
        meta["n_real_groups"] = n_real
        return meta
    if CLUSTERS_JSON.exists():
        return json.loads(CLUSTERS_JSON.read_text(encoding="utf-8"))
    return {}


@st.cache_data(ttl=300)
def load_carbon_df() -> pd.DataFrame:
    try:
        import carbon_ver2
        return pd.DataFrame(carbon_ver2.coverage_table(str(V3_DB_DEFAULT)))
    except Exception as exc:  # carbon module missing or catalogue without EPD table
        return pd.DataFrame({"error": [str(exc)]})


@st.cache_data(ttl=60)
def load_staging_df() -> pd.DataFrame:
    staging_db_path = Path(STAGING_DB_DEFAULT)
    if not staging_db_path.exists():
        return pd.DataFrame()
    uri = f"file:{staging_db_path.as_posix()}?mode=ro"
    with sqlite3.connect(uri, uri=True) as conn:
        tables = {
            r[0]
            for r in conn.execute(
                "SELECT name FROM sqlite_master WHERE type='table'"
            ).fetchall()
        }
        if "staged_products" not in tables:
            return pd.DataFrame()
        return pd.read_sql_query(
            """
            SELECT id, product_name, manufacturer, model_number, category, product_type,
                   attributes_json, source_file, source_citation, extraction_confidence,
                   category_confidence, verification_status, training_eligible, created_at
            FROM staged_products
            ORDER BY created_at DESC
            LIMIT 500
            """,
            conn,
        )


def to_excel_bytes(df: pd.DataFrame, sheet_name: str = "SpecSynth_Export") -> bytes:
    buf = io.BytesIO()
    with pd.ExcelWriter(buf, engine="openpyxl") as writer:
        df.to_excel(writer, index=False, sheet_name=sheet_name[:31])
    return buf.getvalue()


def compute_pareto_front(df: pd.DataFrame, x_col: str, y_col: str) -> pd.Series:
    """
    Returns boolean Series indicating non-dominated Pareto-optimal points
    assuming BOTH x_col and y_col are minimized (e.g., lower thickness & lower U-value).
    """
    valid = df[[x_col, y_col]].notna().all(axis=1)
    is_pareto = pd.Series(False, index=df.index)
    if not valid.any():
        return is_pareto

    sub = df.loc[valid, [x_col, y_col]].sort_values([x_col, y_col], ascending=[True, True])
    best_y = float("inf")
    pareto_idx = []
    for idx, row in sub.iterrows():
        y_val = float(row[y_col])
        if y_val < best_y - 1e-12:
            pareto_idx.append(idx)
            best_y = y_val
    is_pareto.loc[pareto_idx] = True
    return is_pareto


# ---------------------------------------------------------------------------
# Main App
# ---------------------------------------------------------------------------
def main() -> None:
    inject_theme_css()

    stats = load_stats()
    assemblies_df = load_assemblies_with_projections()
    products_df = load_products_df()
    clusters_meta = load_clusters_meta()
    staging_df = load_staging_df()
    cat_info = load_catalogue_info()
    is_v31 = assemblies_df.attrs.get("source") == "v3.1"
    ds = cat_info.get("dataset", "v3")
    n_real_groups = clusters_meta.get("n_real_groups", 0)
    k_comp = clusters_meta.get("optimal_k", 9)
    sil_comp = clusters_meta.get("silhouette")
    n_placed = int(assemblies_df["umap_1"].notna().sum()) if "umap_1" in assemblies_df.columns else 0
    n_no_pos = len(assemblies_df) - n_placed

    # Prominent Top Brand Lockup (unobstructed by Streamlit Deploy toolbar)
    hero_logo_svg = HEX_LOGO_SVG.replace('width="36" height="36"', 'width="50" height="50"')
    render_html(
        f"""
        <div style="display:flex;align-items:center;gap:16px;padding:6px 0 18px 0;">
            {hero_logo_svg}
            <div>
                <p class="ss-wordmark" style="font-size:2.05rem;margin:0;line-height:1.1;"><em>SpecSynth</em>.AI</p>
                <p style="font-size:0.86rem;color:{TEXT_SECONDARY};margin:3px 0 0 0;">
                    AI-Native Wall Specification &amp; Revit BIM Intelligence
                </p>
            </div>
        </div>
        """
    )

    tabs = st.tabs(
        [
            "Home · SpecSynth.AI",
            "00 · Overview & Provenance",
            "01 · Cluster Map (UMAP / t-SNE / PCA)",
            "02 · GA / Pareto Optimisation",
            "03 · Database & Staging Explorer",
            "04 · Embodied Carbon (EPD)",
        ]
    )

    # -----------------------------------------------------------------------
    # TAB 0 (COVER): Home · SpecSynth.AI Revit Integration Cover Page
    # -----------------------------------------------------------------------
    with tabs[0]:
        hero_left, hero_right = st.columns([1.15, 1.0], gap="large")
        with hero_left:
            render_html(
                f"""
                <div style="padding: 8px 0 4px 0;">
                    <span class="ss-badge ss-badge-cobalt" style="margin-bottom:12px;">
                        AI-POWERED REVIT MODEL INTEGRATION
                    </span>
                    <h1 style="font-size:2.15rem;line-height:1.15;font-weight:800;color:{TEXT_PRIMARY};margin:10px 0 14px 0;">
                        Specify, Verify &amp; Optimise Wall Assemblies
                        <span style="color:{PERIWINKLE};font-style:italic;">Directly Inside Revit</span>
                    </h1>
                    <p style="font-size:1.05rem;font-weight:600;color:{TEXT_PRIMARY};margin-bottom:10px;">
                        Not just a material library — an AI Engineering Companion inside Revit.
                    </p>
                    <p style="font-size:0.98rem;line-height:1.68;color:{TEXT_SECONDARY};margin-bottom:18px;">
                        Conventional BIM plugins only sync static manufacturer tables. <strong style="color:{TEXT_PRIMARY};">SpecSynth.AI</strong>
                        embeds four coordinated AI layers directly into your design workflow: a
                        <strong style="color:{PERIWINKLE};">Conversational AI Spec Assistant</strong> inside Revit,
                        <strong style="color:{PERIWINKLE};">RAG-powered PDF datasheet extraction</strong> with isolated staging guardrails,
                        <strong style="color:{EMERALD};">unsupervised ML clustering (K-Means + UMAP/t-SNE)</strong> across {stats.get('assemblies', 4984):,} assemblies (catalogue {ds}),
                        and automated <code style="color:{EMERALD};">PASS</code> / <code style="color:{CORAL};">FAIL</code> /
                        <code style="color:{AMBER};">CANNOT VERIFY</code> compliance &amp; Pareto optimisation.
                    </p>
                </div>
                """
            )
            m1, m2, m3, m4 = st.columns(4)
            m1.metric("Assemblies", f"{stats.get('assemblies', 0):,}")
            m2.metric("Products", f"{stats.get('products', 0):,}")
            m3.metric("Manufacturers", f"{stats.get('manufacturers', 0)}")
            m4.metric("Wall groups", f"{n_real_groups} R + {k_comp} W" if is_v31 else f"{k_comp}")
            st.caption(
                f"Use the tabs above to explore the live {ds} Catalogue, animated 3D UMAP/t-SNE Cluster Map, "
                "Pareto Frontier, Staging Pipeline and EPD carbon. R = real-wall library groups, W = computed-wall clusters (PRELIMINARY)."
            )

        with hero_right:
            hero_candidates = [
                BASE_DIR / "assets" / "hero_revit.png",
                BASE_DIR / "assets" / "hero_revit.jpg",
            ]
            hero_img = next((p for p in hero_candidates if p.exists()), None)
            if hero_img is not None:
                st.image(str(hero_img), width="stretch")
                st.caption("SpecSynth.AI × Revit Model Integration (placeholder visual — replace `assets/hero_revit.png` anytime)")
            else:
                render_html(
                    f"""
                    <div class="ss-section-box" style="text-align:center;padding:48px 24px;">
                        <div style="color:{PERIWINKLE};font-weight:700;">Hero Image Slot</div>
                        <div style="color:{TEXT_SECONDARY};font-size:0.85rem;">Place <code>assets/hero_revit.png</code> to display here.</div>
                    </div>
                    """
                )

        spacer(28)
        st.markdown("---")
        spacer(12)
        render_html('<div class="ss-eyebrow">CORE AI &amp; BIM CAPABILITIES</div>')
        st.subheader("Why SpecSynth.AI Goes Beyond Static BIM Material Libraries")
        spacer(10)

        icon_ai = f'<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="{COBALT_HOVER}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3l1.9 5.8L20 11l-6.1 2.2L12 19l-1.9-5.8L4 11l6.1-2.2L12 3z"/></svg>'
        icon_shield = f'<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="{EMERALD}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/><path d="M9 12l2 2 4-4"/></svg>'
        icon_cluster = f'<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="{PERIWINKLE}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="7" cy="8" r="2.5"/><circle cx="17" cy="7" r="2.5"/><circle cx="12" cy="17" r="2.5"/><circle cx="17.5" cy="15.5" r="2"/><line x1="9.2" y1="9.2" x2="11" y2="14.8"/><line x1="14.8" y1="8.2" x2="9.3" y2="8"/><line x1="15.5" y1="9" x2="13" y2="14.8"/></svg>'
        icon_pareto = f'<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="{AMBER}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 3v18h18"/><path d="M7 15c2-5 6-8 12-9"/><circle cx="7" cy="15" r="1.5" fill="{AMBER}"/><circle cx="12" cy="9.5" r="1.5" fill="{AMBER}"/><circle cx="19" cy="6" r="1.5" fill="{AMBER}"/></svg>'

        pillars = [
            (
                COBALT,
                "rgba(59, 91, 255, 0.14)",
                icon_ai,
                "01 · Conversational AI Companion & PDF RAG",
                "Ask specification questions in plain English inside Revit or upload new manufacturer PDF datasheets via "
                "<strong>Docling + ChromaDB</strong>. Every answer cites its source, and uncertain or non-wall products "
                "(e.g. MEP fixtures) are automatically quarantined in <code>staging_extractions.db</code> as <code>NEEDS_REVIEW</code>.",
            ),
            (
                EMERALD,
                PASS_BG,
                icon_shield,
                "02 · Live Revit Model Verification",
                "Reads your active Revit wall layers and evaluates thermal transmittance (U-value), total thickness, "
                "fire resistance, and acoustic targets in real time — surfacing clear "
                "<code style='color:#10B981;'>PASS</code> / <code style='color:#F87171;'>FAIL</code> / "
                "<code style='color:#FBBF24;'>CANNOT VERIFY</code> diagnostics.",
            ),
            (
                PERIWINKLE,
                "rgba(124, 140, 255, 0.14)",
                icon_cluster,
                "03 · Two-Track ML Clustering & Companion Analytics",
                f"Real manufacturer walls stay a <strong>reference library</strong> ({n_real_groups} groups, not clustered); "
                f"physics-computed walls are clustered with <strong>K-Means (k={k_comp})</strong> on 6 physical &amp; thermal "
                "features and marked <code>PRELIMINARY</code>. Animated <strong>3D UMAP / t-SNE</strong> maps in this "
                "Technical Companion show why alternatives sit together.",
            ),
            (
                AMBER,
                CV_BG,
                icon_pareto,
                "04 · Multi-Objective Pareto Optimisation",
                "Automatically isolates the non-dominated <strong>Pareto-optimal frontier</strong> balancing envelope "
                "compactness (thickness or mass) against thermal performance (U-value), with one-click <code>.xlsx</code> "
                "schedules ready for design reviews and submissions.",
            ),
        ]

        def render_pillar_card(accent: str, icon_bg: str, icon_svg: str, title: str, body: str) -> None:
            render_html(
                f"""
                <div class="ss-kpi-card" style="border-top:3px solid {accent};padding:24px 26px;height:100%;">
                    <div style="display:flex;align-items:center;gap:14px;margin-bottom:12px;">
                        <div style="width:42px;height:42px;border-radius:10px;background:{icon_bg};border:1px solid {BORDER_STRONG};display:flex;align-items:center;justify-content:center;flex-shrink:0;">
                            {icon_svg}
                        </div>
                        <div style="font-weight:700;color:{TEXT_PRIMARY};font-size:1.05rem;line-height:1.25;">
                            {title}
                        </div>
                    </div>
                    <div style="font-size:0.90rem;color:{TEXT_SECONDARY};line-height:1.65;">
                        {body}
                    </div>
                </div>
                """
            )

        row1_c1, row1_c2 = st.columns(2, gap="large")
        with row1_c1:
            render_pillar_card(*pillars[0])
        with row1_c2:
            render_pillar_card(*pillars[1])

        spacer(18)
        row2_c1, row2_c2 = st.columns(2, gap="large")
        with row2_c1:
            render_pillar_card(*pillars[2])
        with row2_c2:
            render_pillar_card(*pillars[3])

        spacer(28)
        render_html('<div class="ss-eyebrow">ARCHITECTURE</div>')
        st.subheader("End-to-End Integration Workflow")
        spacer(8)
        w1, w2, w3, w4 = st.columns(4, gap="medium")
        steps_wf = [
            ("STEP 1", "Revit BIM Model", "Select or model wall types directly inside Autodesk Revit."),
            ("STEP 2", "SpecSynth.AI Plugin", "Send wall layers &amp; constraints via REST API or ask the AI Assistant."),
            ("STEP 3", f"{ds} + RAG + Staging", f"Hybrid search across {stats.get('assemblies', 0):,} assemblies, {stats.get('products', 0):,} products, &amp; staged PDFs."),
            ("STEP 4", "Companion &amp; Export", "Inspect 3D clusters, Pareto trade-offs, &amp; export .xlsx schedules."),
        ]
        for col, (tag, heading, desc) in zip([w1, w2, w3, w4], steps_wf):
            with col:
                render_html(
                    f"""
                    <div class="ss-section-box" style="margin-bottom:0;padding:18px 20px;">
                        <div style="font-size:0.72rem;font-weight:700;color:{PERIWINKLE};letter-spacing:0.08em;">{tag}</div>
                        <div style="font-size:1.0rem;font-weight:700;color:{TEXT_PRIMARY};margin:6px 0 8px 0;">{heading}</div>
                        <div style="font-size:0.84rem;color:{TEXT_SECONDARY};line-height:1.5;">{desc}</div>
                    </div>
                    """
                )

    # -----------------------------------------------------------------------
    # TAB 1: Overview & Provenance
    # -----------------------------------------------------------------------
    with tabs[1]:
        render_html(
            f"""
            <div class="ss-kpi-grid">
                <div class="ss-kpi-card">
                    <div class="ss-kpi-label">Wall Assemblies</div>
                    <div class="ss-kpi-value">{stats.get('assemblies', 0):,}</div>
                    <div class="ss-kpi-sub">Catalogue {ds} (schema {cat_info.get('schema', '?')})</div>
                </div>
                <div class="ss-kpi-card">
                    <div class="ss-kpi-label">Catalogued Products</div>
                    <div class="ss-kpi-value">{stats.get('products', 0):,}</div>
                    <div class="ss-kpi-sub">{stats.get('manufacturers', 0)} Manufacturers</div>
                </div>
                <div class="ss-kpi-card">
                    <div class="ss-kpi-label">Product Variants</div>
                    <div class="ss-kpi-value">{stats.get('variants', stats.get('product_variants', 0)):,}</div>
                    <div class="ss-kpi-sub">Thickness / SKU rows</div>
                </div>
                <div class="ss-kpi-card">
                    <div class="ss-kpi-label">Computed-Wall Clusters</div>
                    <div class="ss-kpi-value">{k_comp}</div>
                    <div class="ss-kpi-sub">Silhouette {f"{sil_comp:.3f}" if sil_comp is not None else "n/a"} · + {n_real_groups} real-wall groups</div>
                </div>
                <div class="ss-kpi-card">
                    <div class="ss-kpi-label">Staged Extractions</div>
                    <div class="ss-kpi-value">{len(staging_df)}</div>
                    <div class="ss-kpi-sub">staging_extractions.db</div>
                </div>
            </div>
            """
        )

        spacer(10)
        c1, c2 = st.columns(2, gap="large")
        with c1:
            if not assemblies_df.empty and "data_status" in assemblies_df.columns:
                status_counts = (
                    assemblies_df["data_status"]
                    .fillna("UNKNOWN")
                    .value_counts()
                    .reset_index()
                )
                status_counts.columns = ["data_status", "count"]
                fig_status = px.bar(
                    status_counts,
                    x="data_status",
                    y="count",
                    color="data_status",
                    text="count",
                    color_discrete_map={
                        "PRELIMINARY": AMBER,
                        "PARTIALLY_VERIFIED": COBALT,
                        "VERIFIED": EMERALD,
                    },
                )
                fig_status.update_traces(textposition="outside")
                apply_plotly_theme(fig_status, "Data Provenance & Verification Status", height=380)
                st.plotly_chart(fig_status, width="stretch")

        with c2:
            if not assemblies_df.empty and "assembly_class" in assemblies_df.columns:
                cls_counts = (
                    assemblies_df["assembly_class"]
                    .fillna("UNKNOWN")
                    .value_counts()
                    .reset_index()
                )
                cls_counts.columns = ["assembly_class", "count"]
                fig_cls = px.pie(
                    cls_counts,
                    names="assembly_class",
                    values="count",
                    hole=0.52,
                    color_discrete_sequence=[COBALT, EMERALD, PERIWINKLE, AMBER],
                )
                apply_plotly_theme(fig_cls, "Assembly Class Composition", height=380)
                st.plotly_chart(fig_cls, width="stretch")

        spacer(22)
        if not assemblies_df.empty and "manufacturer_name" in assemblies_df.columns:
            top_mfg = (
                assemblies_df["manufacturer_name"]
                .fillna("Generic / Computed")
                .value_counts()
                .head(12)
                .reset_index()
            )
            top_mfg.columns = ["manufacturer_name", "count"]
            fig_mfg = px.bar(
                top_mfg.sort_values("count"),
                x="count",
                y="manufacturer_name",
                orientation="h",
                color_discrete_sequence=[PERIWINKLE],
                text="count",
            )
            fig_mfg.update_traces(textposition="outside")
            apply_plotly_theme(fig_mfg, f"Top 12 Manufacturers / Sources in {ds} Assemblies", height=400)
            st.plotly_chart(fig_mfg, width="stretch")

        spacer(24)
        # Key Technical Conclusions (Tab 0)
        n_total = len(assemblies_df)
        n_prelim = int((assemblies_df["data_status"] == "PRELIMINARY").sum()) if "data_status" in assemblies_df.columns else 0
        n_verified = n_total - n_prelim
        n_mfg_sys = int(assemblies_df["assembly_class"].isin(["ACTUAL_MANUFACTURER_SYSTEM", "ACTUAL_MANUFACTURER_PRODUCT_AS_WALL"]).sum()) if "assembly_class" in assemblies_df.columns else 0
        render_html(
            f"""
            <div class="ss-section-box" style="border-left: 3px solid {COBALT};">
                <div style="font-weight:700;color:{PERIWINKLE};margin-bottom:6px;">
                    Key Technical Conclusions — Catalogue &amp; Provenance
                </div>
                <ul style="margin:0;padding-left:18px;color:{TEXT_SECONDARY};line-height:1.6;">
                    <li><strong style="color:{TEXT_PRIMARY};">Hybrid Catalogue Scale:</strong> The {ds} database unifies <strong>{n_total:,}</strong> wall assemblies derived from <strong>{stats.get('products', 0):,}</strong> catalogued building products (<strong>{stats.get('variants', 0):,}</strong> SKU/thickness variants) across <strong>{stats.get('manufacturers', 0)}</strong> manufacturers.</li>
                    <li><strong style="color:{TEXT_PRIMARY};">Computed vs. Manufacturer Systems:</strong> <strong>{n_mfg_sys:,}</strong> assemblies are direct manufacturer-catalogued systems/products, while <strong>{n_prelim:,}</strong> are physics-computed layer combinations explicitly tagged <code>PRELIMINARY</code> ({n_verified:,} tagged <code>PARTIALLY_VERIFIED</code> / <code>VERIFIED</code>).</li>
                    <li><strong style="color:{TEXT_PRIMARY};">Zero-Hallucination Guardrail:</strong> Newly ingested datasheets (e.g. non-wall MEP/sanitary PDFs) land in an isolated <code>staging_extractions.db</code> with <code>NEEDS_REVIEW</code> status so unverified extractions never contaminate the production catalogue.</li>
                    <li><strong style="color:{TEXT_PRIMARY};">Sources &amp; EPDs:</strong> <strong>{cat_info.get('sources', 0):,}</strong> source documents; <strong>{cat_info.get('a1a3_products', 0):,}</strong> products carry an EPD GWP-total A1–A3 value (see tab 04).</li>
                </ul>
            </div>
            """
        )

    # -----------------------------------------------------------------------
    # TAB 2: Cluster Map (UMAP / t-SNE / PCA)
    # -----------------------------------------------------------------------
    with tabs[2]:
        render_html(
            f"""
            <div class="ss-section-box">
                <strong>Embedding &amp; Clustering Methodology (v3.1):</strong> Each wall is described by 6 physical &amp; thermal
                features (log thickness, log U-value, log insulation thickness, insulation share, layer count, framing), scaled with
                <code>RobustScaler</code>. <strong>No imputation</strong>: {n_no_pos:,} walls without a U-value have no map position
                (<code style="color:{AMBER};">CANNOT VERIFY</code>). Colours: <strong>R0–R{max(n_real_groups - 1, 0)}</strong> = real
                manufacturer walls as library groups (not clustered), <strong>W0–W{max(k_comp - 1, 0)}</strong> = computed walls,
                K-Means k={k_comp}, equal weight per template, <code style="color:{AMBER};">PRELIMINARY</code>. Compare
                <strong>UMAP</strong> (local + global topology), <strong>t-SNE</strong> (local neighborhoods) and linear
                <strong>PCA</strong>; map distances are for display, not physical.
            </div>
            """
        )

        ctrl1, ctrl2, ctrl3, ctrl4 = st.columns([1.4, 1.1, 1.3, 0.8])
        with ctrl1:
            view_mode = st.selectbox(
                "Projection View",
                [
                    "UMAP 3D vs t-SNE 3D (Animated Orbit)",
                    "UMAP vs t-SNE (Side-by-Side 2D)",
                    "UMAP 3D Interactive",
                    "t-SNE 3D Interactive",
                    "UMAP 2D",
                    "t-SNE 2D",
                    "PCA 3D Interactive",
                    "PCA 2D",
                ],
                index=0,
            )
        with ctrl2:
            color_by = st.selectbox(
                "Color Points By",
                [c for c in ["cluster_tag", "wall_cluster_v31", "u_value_W_m2K", "total_thickness_mm", "insulation_share",
                             "assembly_class", "data_status"] if c in assemblies_df.columns],
                index=0,
            )
        with ctrl3:
            all_tags = sorted(assemblies_df["cluster_tag"].dropna().unique().tolist())
            selected_tags = st.multiselect(
                "Filter Clusters",
                options=all_tags,
                default=all_tags,
            )
        with ctrl4:
            auto_orbit = st.checkbox("Auto-Orbit 3D", value=True)

        plot_df = assemblies_df[assemblies_df["cluster_tag"].isin(selected_tags)].copy()
        plot_df = add_compact_hover(plot_df)
        if is_v31:
            st.caption(f"{n_placed:,} walls placed · {n_no_pos:,} without a U-value have no position (CANNOT VERIFY). "
                       "Positions: v3.1 features (clustering_v3_1/projections_v3_1.py), seed 42.")
        hover_cols = [
            "assembly_id",
            "assembly_name",
            "manufacturer_name",
            "cluster_tag",
            "cluster_label",
            "wall_cluster_v31",
            "u_value_W_m2K",
            "total_thickness_mm",
            "data_status",
        ]
        hover_cols = [c for c in hover_cols if c in plot_df.columns]

        has_umap = {"umap_1", "umap_2"}.issubset(plot_df.columns) and plot_df["umap_1"].notna().any()
        has_tsne = {"tsne_1", "tsne_2"}.issubset(plot_df.columns) and plot_df["tsne_1"].notna().any()
        has_umap3 = {"umap3_1", "umap3_2", "umap3_3"}.issubset(plot_df.columns) and plot_df["umap3_1"].notna().any()
        has_tsne3 = {"tsne3_1", "tsne3_2", "tsne3_3"}.issubset(plot_df.columns) and plot_df["tsne3_1"].notna().any()

        if view_mode == "UMAP 3D vs t-SNE 3D (Animated Orbit)" and has_umap3 and has_tsne3:
            col_u3, col_t3 = st.columns(2)
            with col_u3:
                fig_u3 = px.scatter_3d(
                    plot_df,
                    x="umap3_1",
                    y="umap3_2",
                    z="umap3_3",
                    color=color_by,
                    color_discrete_sequence=CLUSTER_PALETTE,
                    color_continuous_scale="Turbo",
                    custom_data=COMPACT_HOVER_COLS,
                    opacity=0.82,
                )
                fig_u3.update_traces(marker=dict(size=2.8))
                apply_compact_hover(fig_u3)
                apply_plotly_theme(fig_u3, "UMAP (3D) — Local + Global Topology", height=540)
                render_animated_3d_plotly(fig_u3, div_id="ss_umap_3d_side", height=540, auto_orbit=auto_orbit)
            with col_t3:
                fig_t3 = px.scatter_3d(
                    plot_df,
                    x="tsne3_1",
                    y="tsne3_2",
                    z="tsne3_3",
                    color=color_by,
                    color_discrete_sequence=CLUSTER_PALETTE,
                    color_continuous_scale="Turbo",
                    custom_data=COMPACT_HOVER_COLS,
                    opacity=0.82,
                )
                fig_t3.update_traces(marker=dict(size=2.8))
                apply_compact_hover(fig_t3)
                apply_plotly_theme(fig_t3, "t-SNE (3D) — Local Neighborhoods", height=540)
                render_animated_3d_plotly(fig_t3, div_id="ss_tsne_3d_side", height=540, auto_orbit=auto_orbit)
        elif view_mode == "UMAP vs t-SNE (Side-by-Side 2D)" and has_umap and has_tsne:
            col_u, col_t = st.columns(2)
            with col_u:
                fig_u = px.scatter(
                    plot_df,
                    x="umap_1",
                    y="umap_2",
                    color=color_by,
                    color_discrete_sequence=CLUSTER_PALETTE,
                    color_continuous_scale="Turbo",
                    custom_data=COMPACT_HOVER_COLS,
                    opacity=0.78,
                )
                fig_u.update_traces(marker=dict(size=5))
                apply_compact_hover(fig_u)
                apply_plotly_theme(fig_u, "UMAP (2D) — Local + Global Structure", height=540)
                st.plotly_chart(fig_u, width="stretch")
            with col_t:
                fig_t = px.scatter(
                    plot_df,
                    x="tsne_1",
                    y="tsne_2",
                    color=color_by,
                    color_discrete_sequence=CLUSTER_PALETTE,
                    color_continuous_scale="Turbo",
                    custom_data=COMPACT_HOVER_COLS,
                    opacity=0.78,
                )
                fig_t.update_traces(marker=dict(size=5))
                apply_compact_hover(fig_t)
                apply_plotly_theme(fig_t, "t-SNE (2D) — Local Neighborhood Structure", height=540)
                st.plotly_chart(fig_t, width="stretch")
        elif view_mode == "UMAP 3D Interactive" and has_umap3:
            fig_3d = px.scatter_3d(
                plot_df,
                x="umap3_1",
                y="umap3_2",
                z="umap3_3",
                color=color_by,
                color_discrete_sequence=CLUSTER_PALETTE,
                color_continuous_scale="Turbo",
                custom_data=COMPACT_HOVER_COLS,
                opacity=0.80,
            )
            fig_3d.update_traces(marker=dict(size=3.2))
            apply_compact_hover(fig_3d)
            apply_plotly_theme(fig_3d, "UMAP (3D) — Wall Assembly Feature Manifold", height=620)
            render_animated_3d_plotly(fig_3d, div_id="ss_umap_3d_solo", height=620, auto_orbit=auto_orbit)
        elif view_mode == "t-SNE 3D Interactive" and has_tsne3:
            fig_t3s = px.scatter_3d(
                plot_df,
                x="tsne3_1",
                y="tsne3_2",
                z="tsne3_3",
                color=color_by,
                color_discrete_sequence=CLUSTER_PALETTE,
                color_continuous_scale="Turbo",
                custom_data=COMPACT_HOVER_COLS,
                opacity=0.80,
            )
            fig_t3s.update_traces(marker=dict(size=3.2))
            apply_compact_hover(fig_t3s)
            apply_plotly_theme(fig_t3s, "t-SNE (3D) — Wall Assembly Feature Manifold", height=620)
            render_animated_3d_plotly(fig_t3s, div_id="ss_tsne_3d_solo", height=620, auto_orbit=auto_orbit)
        elif view_mode == "UMAP 2D" and has_umap:
            fig_u2 = px.scatter(
                plot_df,
                x="umap_1",
                y="umap_2",
                color=color_by,
                color_discrete_sequence=CLUSTER_PALETTE,
                color_continuous_scale="Turbo",
                custom_data=COMPACT_HOVER_COLS,
                opacity=0.78,
            )
            fig_u2.update_traces(marker=dict(size=5.5))
            apply_compact_hover(fig_u2)
            apply_plotly_theme(fig_u2, "UMAP (2D) — Wall Assembly Feature Space", height=580)
            st.plotly_chart(fig_u2, width="stretch")
        elif view_mode == "t-SNE 2D" and has_tsne:
            fig_t2 = px.scatter(
                plot_df,
                x="tsne_1",
                y="tsne_2",
                color=color_by,
                color_discrete_sequence=CLUSTER_PALETTE,
                color_continuous_scale="Turbo",
                custom_data=COMPACT_HOVER_COLS,
                opacity=0.78,
            )
            fig_t2.update_traces(marker=dict(size=5.5))
            apply_compact_hover(fig_t2)
            apply_plotly_theme(fig_t2, "t-SNE (2D) — Wall Assembly Feature Space", height=580)
            st.plotly_chart(fig_t2, width="stretch")
        elif view_mode == "PCA 3D Interactive" and {"pca_1", "pca_2", "pca_3"}.issubset(plot_df.columns):
            fig_p3 = px.scatter_3d(
                plot_df,
                x="pca_1",
                y="pca_2",
                z="pca_3",
                color=color_by,
                color_discrete_sequence=CLUSTER_PALETTE,
                color_continuous_scale="Turbo",
                custom_data=COMPACT_HOVER_COLS,
                opacity=0.80,
            )
            fig_p3.update_traces(marker=dict(size=3.2))
            apply_compact_hover(fig_p3)
            apply_plotly_theme(fig_p3, "PCA (3D) — Linear Variance Axes", height=620)
            render_animated_3d_plotly(fig_p3, div_id="ss_pca_3d_solo", height=620, auto_orbit=auto_orbit)
        else:
            fig_p2 = px.scatter(
                plot_df,
                x="pca_1",
                y="pca_2",
                color=color_by,
                color_discrete_sequence=CLUSTER_PALETTE,
                color_continuous_scale="Turbo",
                custom_data=COMPACT_HOVER_COLS,
                opacity=0.78,
            )
            fig_p2.update_traces(marker=dict(size=5.5))
            apply_compact_hover(fig_p2)
            apply_plotly_theme(fig_p2, "PCA (2D) — Linear Variance Projection", height=580)
            st.plotly_chart(fig_p2, width="stretch")

        spacer(28)
        render_html('<div class="ss-eyebrow">STATISTICAL VALIDATION &amp; DISTRIBUTIONS</div>')
        # k-Selection & Cluster Boxplots
        k_col, box_col = st.columns(2, gap="large")
        with k_col:
            k_metrics = clusters_meta.get("k_selection_metrics", [])
            if k_metrics:
                k_df = pd.DataFrame(k_metrics)
                sil_col = "silhouette" if "silhouette" in k_df.columns else "silhouette_score"
                fig_k = make_subplots(specs=[[{"secondary_y": True}]])
                fig_k.add_trace(
                    go.Scatter(
                        x=k_df["k"],
                        y=k_df[sil_col],
                        name="Silhouette Score (higher = better)",
                        mode="lines+markers",
                        line=dict(color=EMERALD, width=3),
                        marker=dict(size=8),
                    ),
                    secondary_y=False,
                )
                second_col = "inertia" if "inertia" in k_df.columns else "min_cluster_size"
                fig_k.add_trace(
                    go.Scatter(
                        x=k_df["k"],
                        y=k_df[second_col],
                        name="Inertia (SSE)" if second_col == "inertia" else "Smallest cluster (walls)",
                        mode="lines+markers",
                        line=dict(color=PERIWINKLE, width=2, dash="dot"),
                        marker=dict(size=7),
                    ),
                    secondary_y=True,
                )
                fig_k.add_vline(
                    x=clusters_meta.get("optimal_k", 9),
                    line_dash="dash",
                    line_color=AMBER,
                    annotation_text=f"Selected k={clusters_meta.get('optimal_k', 9)}",
                )
                apply_plotly_theme(fig_k, "Optimal k Selection — Computed Walls" if is_v31 else "Optimal k Selection (Silhouette vs. Inertia)", height=400)
                fig_k.update_yaxes(title_text="Silhouette Score", secondary_y=False, gridcolor=BORDER_SUBTLE)
                fig_k.update_yaxes(title_text="Inertia" if second_col == "inertia" else "Smallest cluster", secondary_y=True, showgrid=False)
                st.plotly_chart(fig_k, width="stretch")

        with box_col:
            metric_choice = st.radio(
                "Cluster Distribution Metric",
                ["u_value_W_m2K", "total_thickness_mm"],
                horizontal=True,
            )
            fig_box = px.box(
                plot_df.sort_values("cluster_tag"),
                x="cluster_tag",
                y=metric_choice,
                color="cluster_tag",
                color_discrete_sequence=CLUSTER_PALETTE,
                points=False,
            )
            apply_plotly_theme(fig_box, f"Cluster Distribution: {metric_choice}", height=360)
            fig_box.update_layout(showlegend=False)
            st.plotly_chart(fig_box, width="stretch")

        profiles = clusters_meta.get("cluster_profiles", [])
        if profiles:
            spacer(32)
            optimal_k = clusters_meta.get("optimal_k", len(profiles))
            best_sil = max((p.get("silhouette") or 0.0 for p in clusters_meta.get("k_selection_metrics", [])), default=0.4167)
            if is_v31:
                wprof = [p for p in profiles if str(p.get("tag", "")).startswith("W")]
                rprof = [p for p in profiles if str(p.get("tag", "")).startswith("R")]
                lo = min(wprof, key=lambda p: p.get("median_u_value_W_m2K") or 9) if wprof else {}
                hi = max(wprof, key=lambda p: p.get("median_u_value_W_m2K") or 0) if wprof else {}
                ptr = clusters_meta.get("products_track", {})
                render_html(
                    f"""
                    <div class="ss-section-box" style="border-left: 3px solid {EMERALD};">
                        <div style="font-weight:700;color:{EMERALD};margin-bottom:8px;">
                            Key Technical Conclusions — Two Tracks, Why k={optimal_k} &amp; What the Maps Show
                        </div>
                        <ul style="margin:0;padding-left:18px;color:{TEXT_SECONDARY};line-height:1.7;">
                            <li><strong style="color:{TEXT_PRIMARY};">Real and computed walls are kept apart:</strong> {sum(p['count'] for p in rprof):,} manufacturer walls form a reference library ({len(rprof)} groups, not clustered); {sum(p['count'] for p in wprof):,} computed walls are clustered and stay <code>PRELIMINARY</code>. Mixing them let the provenance flag drive the old clusters.</li>
                            <li><strong style="color:{TEXT_PRIMARY};">Why k={optimal_k}:</strong> evaluated with an equal sample per template; silhouette <strong>{(sil_comp or best_sil):.3f}</strong>. Silhouettes of different feature sets are not comparable with the team's 0.42.</li>
                            <li><strong style="color:{TEXT_PRIMARY};">Practical takeaway:</strong> {hi.get('tag', '')} (median U={(hi.get('median_u_value_W_m2K') or 0):.3f}, {(hi.get('median_thickness_mm') or 0):.0f} mm) vs {lo.get('tag', '')} (median U={(lo.get('median_u_value_W_m2K') or 0):.3f}, {(lo.get('median_thickness_mm') or 0):.0f} mm): the lower-U archetype is thicker — computed values, check them against product data before use.</li>
                            <li><strong style="color:{TEXT_PRIMARY};">Products (track 1):</strong> {ptr.get('products', 0)} core-complete products, k={ptr.get('optimal_k', '?')}, fitted on {ptr.get('train', '?')} train / checked on {ptr.get('test', '?')} test products (silhouette {ptr.get('silhouette_train', 0):.3f} / {ptr.get('silhouette_test', 0):.3f}); archetypes below.</li>
                        </ul>
                    </div>
                    """
                )
            else:
              render_html(
                f"""
                <div class="ss-section-box" style="border-left: 3px solid {EMERALD};">
                    <div style="font-weight:700;color:{EMERALD};margin-bottom:8px;">
                        Key Technical Conclusions — Why {optimal_k} Clusters &amp; What UMAP / t-SNE Reveal
                    </div>
                    <ul style="margin:0;padding-left:18px;color:{TEXT_SECONDARY};line-height:1.7;">
                        <li><strong style="color:{TEXT_PRIMARY};">Why k={optimal_k} K-Means Clusters:</strong> Evaluating <em>k</em>=4&hellip;10 on 5-component PCA space (95% variance retained) achieved the highest Silhouette Score (<strong>{best_sil:.4f}</strong>) at <strong>k={optimal_k}</strong>, separating thin manufacturer partitions, single-layer boards, standard cavity/external walls, and ultra-low-U passive-house envelopes without fragmenting into tiny outliers (minimum cluster size: 63 assemblies).</li>
                        <li><strong style="color:{TEXT_PRIMARY};">UMAP vs. t-SNE Topology:</strong> In 3D UMAP, <strong>C5</strong> (Manufacturer Multi-Layer Fire &amp; Acoustic Partitions) and <strong>C1</strong> (Single-Layer Boards) form distinct islands separated from the main continuous thermal-thickness gradient (<strong>C4 &rarr; C0 &rarr; C2 &rarr; C8 &rarr; C7 &rarr; C3</strong>), whereas t-SNE packs local neighborhoods tightly together.</li>
                        <li><strong style="color:{TEXT_PRIMARY};">Practical Design Takeaway:</strong> Moving from Standard External Walls (<strong>C0</strong>, median U=0.334) to Near-Passive Envelopes (<strong>C7</strong>, median U=0.142) and Passive House Envelopes (<strong>C3</strong>, median U=0.125) cuts heat loss by ~63% while increasing median wall thickness from 307 mm to 472 mm.</li>
                    </ul>
                </div>
                """
            )

            spacer(28)
            render_html('<div class="ss-eyebrow">CLUSTER DEFINITIONS</div>')
            st.subheader("Wall Archetypes (R = real-wall library groups, W = computed clusters)" if is_v31 else f"Cluster Archetypes (C0 – C{len(profiles) - 1})")
            spacer(12)
            cols_per_row = 3
            for i in range(0, len(profiles), cols_per_row):
                row_cols = st.columns(cols_per_row, gap="large")
                for j, col in enumerate(row_cols):
                    if i + j < len(profiles):
                        p = profiles[i + j]
                        cid = int(p.get("cluster_id", i + j))
                        tag = p.get("tag", f"C{cid}")
                        color = CLUSTER_PALETTE[cid % len(CLUSTER_PALETTE)]
                        med_r = p.get("median_r_total_m2K_W")
                        med_ins = p.get("median_insulation_share")
                        r_str = f"{med_r:.2f}" if med_r is not None else "N/A"
                        third = (f"Insulation: <strong>{med_ins:.0%}</strong>" if med_ins is not None and not pd.isna(med_ins)
                                 else f"R: <strong>{r_str}</strong>") if is_v31 else f"R: <strong>{r_str}</strong>"
                        med_t, med_u = p.get("median_thickness_mm"), p.get("median_u_value_W_m2K")
                        t_str = f"{med_t:.0f} mm" if med_t is not None and not pd.isna(med_t) else "n/a"
                        u_str = f"{med_u:.3f}" if med_u is not None and not pd.isna(med_u) else "n/a"
                        with col:
                            render_html(
                                f"""
                                <div class="ss-kpi-card" style="border-top:3px solid {color};padding:22px 24px;height:100%;">
                                    <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:10px;">
                                        <span style="font-weight:700;color:{color};font-size:0.85rem;letter-spacing:0.05em;">{"GROUP" if tag.startswith("R") else "CLUSTER"} {tag}</span>
                                        <span class="ss-badge ss-badge-cobalt">{p.get('count', 0):,} assemblies</span>
                                    </div>
                                    <div style="font-weight:700;color:{TEXT_PRIMARY};font-size:1.0rem;line-height:1.3;margin-bottom:10px;">
                                        {p.get('cluster_label', '')}
                                    </div>
                                    <div style="font-size:0.82rem;color:{PERIWINKLE};margin-bottom:10px;font-family:{MONO_FONT};">
                                        Thickness: <strong>{t_str}</strong> &middot;
                                        U: <strong>{u_str}</strong> &middot;
                                        {third}
                                    </div>
                                    <div style="font-size:0.84rem;color:{TEXT_SECONDARY};line-height:1.58;">
                                        {p.get('cluster_description', '')}
                                    </div>
                                </div>
                                """
                            )
                if i + cols_per_row < len(profiles):
                    spacer(20)

            spacer(20)

            prof_df = pd.DataFrame(profiles)
            display_cols = [
                c
                for c in [
                    "tag",
                    "cluster_id",
                    "cluster_label",
                    "count",
                    "median_thickness_mm",
                    "median_u_value_W_m2K",
                    "median_r_total_m2K_W",
                    "median_insulation_share",
                    "median_layers",
                    "pct_manufacturer",
                    "cluster_description",
                ]
                if c in prof_df.columns
            ]
            with st.expander("View Full Cluster Metrics Table", expanded=False):
                st.dataframe(prof_df[display_cols], width="stretch", hide_index=True)

            pprof = clusters_meta.get("product_profiles", [])
            if pprof:
                spacer(28)
                render_html('<div class="ss-eyebrow">PRODUCT ARCHETYPES · TRACK 1 (REAL PRODUCT DATA)</div>')
                st.subheader(f"Product Archetypes (P0 – P{len(pprof) - 1})")
                st.caption("Clustered on λ, density and Euroclass of core-complete products only (no computed values).")
                for i in range(0, len(pprof), 3):
                    row_cols = st.columns(3, gap="large")
                    for j, col in enumerate(row_cols):
                        if i + j >= len(pprof):
                            continue
                        p = pprof[i + j]
                        pid = int(p.get("cluster_id", i + j))
                        color = CLUSTER_PALETTE[(pid + 3) % len(CLUSTER_PALETTE)]
                        with col:
                            render_html(
                                f"""
                                <div class="ss-kpi-card" style="border-top:3px solid {color};padding:22px 24px;height:100%;">
                                    <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:10px;">
                                        <span style="font-weight:700;color:{color};font-size:0.85rem;letter-spacing:0.05em;">PRODUCTS P{pid}</span>
                                        <span class="ss-badge ss-badge-cobalt">{int(p.get('count', 0))} products</span>
                                    </div>
                                    <div style="font-weight:700;color:{TEXT_PRIMARY};font-size:1.0rem;line-height:1.3;margin-bottom:10px;">
                                        {p.get('cluster_label', '')}
                                    </div>
                                    <div style="font-size:0.82rem;color:{PERIWINKLE};margin-bottom:10px;font-family:{MONO_FONT};">
                                        λ: <strong>{p.get('median_lambda_W_mK') or 0:.3f}</strong> W/(m·K) &middot;
                                        ρ: <strong>{p.get('median_density_kg_m3') or 0:.0f}</strong> kg/m³
                                    </div>
                                    <div style="font-size:0.84rem;color:{TEXT_SECONDARY};line-height:1.58;">
                                        {p.get('family_groups', '')}
                                    </div>
                                </div>
                                """
                            )
                    spacer(16)

    # -----------------------------------------------------------------------
    # TAB 3: GA / Pareto Optimisation
    # -----------------------------------------------------------------------
    with tabs[3]:
        render_html(
            f"""
            <div class="ss-section-box">
                <strong>Multi-Objective Pareto Frontier:</strong> Explore trade-offs between wall envelope compactness
                (thickness or mass) and thermal performance (U-value). Non-dominated <strong>Pareto-optimal</strong>
                assemblies are highlighted in <span style="color:{EMERALD};font-weight:700;">emerald</span>.
            </div>
            """
        )

        p1, p2, p3, p4 = st.columns(4)
        with p1:
            x_axis = st.selectbox(
                "Minimize X-Axis",
                ["total_thickness_mm", "mass_kg_m2"],
                index=0,
            )
        with p2:
            max_u = st.slider("Max U-value (W/m²·K)", 0.08, 2.00, 0.45, 0.01)
        with p3:
            max_thk = st.slider("Max Thickness (mm)", 50, 900, 600, 10)
        with p4:
            include_prelim = st.checkbox("Include PRELIMINARY assemblies", value=True)

        pareto_df = assemblies_df.copy()
        if x_axis not in pareto_df.columns:
            pareto_df[x_axis] = np.nan
        pareto_df = pareto_df[
            pareto_df["u_value_W_m2K"].notna()
            & pareto_df[x_axis].notna()
            & (pareto_df["u_value_W_m2K"] <= max_u)
            & (pareto_df["total_thickness_mm"] <= max_thk)
        ].copy()
        if not include_prelim:
            pareto_df = pareto_df[pareto_df["data_status"] != "PRELIMINARY"].copy()
        if x_axis == "mass_kg_m2":
            st.caption(f"Mass per m² is known for {int(assemblies_df.get('mass_kg_m2', pd.Series(dtype=float)).notna().sum()):,} of "
                       f"{len(assemblies_df):,} walls; walls without it are left out of this front.")

        pareto_df["is_pareto"] = compute_pareto_front(pareto_df, x_axis, "u_value_W_m2K")
        front_df = pareto_df[pareto_df["is_pareto"]].sort_values(x_axis)
        dom_df = pareto_df[~pareto_df["is_pareto"]]

        fig_par = go.Figure()
        if not dom_df.empty:
            fig_par.add_trace(
                go.Scatter(
                    x=dom_df[x_axis],
                    y=dom_df["u_value_W_m2K"],
                    mode="markers",
                    name=f"Dominated Candidates ({len(dom_df):,})",
                    marker=dict(color=COBALT, size=5, opacity=0.35),
                    text=dom_df["assembly_name"],
                    customdata=dom_df[["assembly_id", "manufacturer_name", "data_status"]],
                    hovertemplate=(
                        "<b>%{text}</b><br>"
                        "ID: %{customdata[0]}<br>"
                        "Manufacturer: %{customdata[1]}<br>"
                        "Status: %{customdata[2]}<br>"
                        f"{x_axis}: %{{x:.1f}}<br>"
                        "U-value: %{y:.3f} W/(m²·K)<extra></extra>"
                    ),
                )
            )
        if not front_df.empty:
            fig_par.add_trace(
                go.Scatter(
                    x=front_df[x_axis],
                    y=front_df["u_value_W_m2K"],
                    mode="lines+markers",
                    name=f"Pareto-Optimal Front ({len(front_df)})",
                    line=dict(color=EMERALD, width=2.5),
                    marker=dict(color=EMERALD, size=9, symbol="diamond"),
                    text=front_df["assembly_name"],
                    customdata=front_df[["assembly_id", "manufacturer_name", "data_status"]],
                    hovertemplate=(
                        "<b>PARETO OPTIMAL: %{text}</b><br>"
                        "ID: %{customdata[0]}<br>"
                        "Manufacturer: %{customdata[1]}<br>"
                        "Status: %{customdata[2]}<br>"
                        f"{x_axis}: %{{x:.1f}}<br>"
                        "U-value: %{y:.3f} W/(m²·K)<extra></extra>"
                    ),
                )
            )

        apply_plotly_theme(fig_par, f"Pareto Frontier: U-value vs {x_axis}", height=520)
        fig_par.update_xaxes(title_text=x_axis)
        fig_par.update_yaxes(title_text="u_value_W_m2K [W/(m²·K)]")
        st.plotly_chart(fig_par, width="stretch")
        if include_prelim and not pareto_df.empty:
            st.caption(f"{int((pareto_df['data_status'] == 'PRELIMINARY').sum()):,} of {len(pareto_df):,} candidates are physics-computed "
                       "(PRELIMINARY): their U-values are calculated, not manufacturer-declared.")

        if not front_df.empty:
            compact_row = front_df.iloc[0]
            thermal_row = front_df.loc[front_df["u_value_W_m2K"].idxmin()]
            unit_x = "mm" if x_axis == "total_thickness_mm" else "kg/m²"
            render_html(
                f"""
                <div class="ss-section-box" style="border-left: 3px solid {EMERALD};">
                    <div style="font-weight:700;color:{EMERALD};margin-bottom:6px;">
                        Key Technical Conclusions — Pareto Trade-Off Frontier
                    </div>
                    <ul style="margin:0;padding-left:18px;color:{TEXT_SECONDARY};line-height:1.6;">
                        <li><strong style="color:{TEXT_PRIMARY};">Non-Dominated Envelope:</strong> Out of <strong>{len(pareto_df):,}</strong> candidate assemblies meeting your sliders, exactly <strong>{len(front_df)}</strong> lie on the Pareto-optimal frontier — no other assembly achieves a lower U-value without increasing <code>{x_axis}</code>.</li>
                        <li><strong style="color:{TEXT_PRIMARY};">Most Compact Optimal Candidate:</strong> <code>{compact_row.get('assembly_id')}</code> ({compact_row.get('assembly_name')}) reaches <strong>{compact_row.get(x_axis, 0):.1f} {unit_x}</strong> at U = <strong>{compact_row.get('u_value_W_m2K', 0):.3f} W/(m²·K)</strong>.</li>
                        <li><strong style="color:{TEXT_PRIMARY};">Highest Thermal Performance Candidate:</strong> <code>{thermal_row.get('assembly_id')}</code> ({thermal_row.get('assembly_name')}) achieves U = <strong>{thermal_row.get('u_value_W_m2K', 0):.3f} W/(m²·K)</strong> at <strong>{thermal_row.get(x_axis, 0):.1f} {unit_x}</strong>, showing the diminishing-returns elbow as envelope thickness increases.</li>
                    </ul>
                </div>
                """
            )

        st.subheader(f"Pareto-Optimal Assemblies ({len(front_df)})")
        show_cols = [
            c
            for c in [
                "assembly_id",
                "assembly_name",
                "manufacturer_name",
                "cluster_tag",
                "total_thickness_mm",
                "u_value_W_m2K",
                "r_total_m2K_W",
                "mass_kg_m2",
                "data_status",
            ]
            if c in front_df.columns
        ]
        st.dataframe(front_df[show_cols], width="stretch", hide_index=True)
        if not front_df.empty:
            st.download_button(
                "Download Pareto Front (.xlsx)",
                data=to_excel_bytes(front_df[show_cols], "Pareto_Front"),
                file_name="SpecSynth_Pareto_Front.xlsx",
                mime="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            )

    # -----------------------------------------------------------------------
    # TAB 4: Database & Staging Explorer
    # -----------------------------------------------------------------------
    with tabs[4]:
        opt_asm = f"{ds} Wall Assemblies ({len(assemblies_df):,})"
        opt_prod = f"{ds} Catalogued Products ({len(products_df):,})"
        db_view = st.radio(
            "Select Data Source",
            [
                opt_asm,
                opt_prod,
                "Staging Extractions (staging_extractions.db)",
            ],
            horizontal=True,
        )

        if db_view == opt_asm:
            f1, f2, f3 = st.columns([2, 1, 1])
            with f1:
                q_asm = st.text_input("Search assembly name, ID, or manufacturer", "")
            with f2:
                cls_opts = ["All"] + sorted(assemblies_df["assembly_class"].dropna().unique().tolist())
                sel_cls = st.selectbox("Assembly Class", cls_opts)
            with f3:
                st_opts = ["All"] + sorted(assemblies_df["data_status"].dropna().unique().tolist())
                sel_st = st.selectbox("Data Status", st_opts)

            sub_asm = assemblies_df.copy()
            if q_asm.strip():
                mask = (
                    sub_asm["assembly_name"].fillna("").str.contains(q_asm, case=False)
                    | sub_asm["assembly_id"].fillna("").str.contains(q_asm, case=False)
                    | sub_asm["manufacturer_name"].fillna("").str.contains(q_asm, case=False)
                )
                sub_asm = sub_asm[mask]
            if sel_cls != "All":
                sub_asm = sub_asm[sub_asm["assembly_class"] == sel_cls]
            if sel_st != "All":
                sub_asm = sub_asm[sub_asm["data_status"] == sel_st]

            disp_cols = [
                c
                for c in [
                    "assembly_id",
                    "assembly_name",
                    "manufacturer_name",
                    "assembly_class",
                    "cluster_tag",
                    "wall_cluster_v31",
                    "total_thickness_mm",
                    "u_value_W_m2K",
                    "u_value_d_lambda_W_m2K",
                    "r_total_m2K_W",
                    "sound_tld_dB",
                    "fire_resistance",
                    "data_status",
                ]
                if c in sub_asm.columns
            ]
            st.caption(f"Showing {len(sub_asm):,} matching assemblies")
            st.dataframe(sub_asm[disp_cols].head(500), width="stretch", hide_index=True)

            if not sub_asm.empty:
                c_dl, c_ins = st.columns([1, 2])
                with c_dl:
                    st.download_button(
                        "Export Filtered Assemblies (.xlsx)",
                        data=to_excel_bytes(sub_asm[disp_cols], "v3_Assemblies"),
                        file_name="SpecSynth_v3_Assemblies.xlsx",
                        mime="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    )
                with c_ins:
                    pick_id = st.selectbox(
                        "Inspect Layer-by-Layer Build-Up (Assembly ID)",
                        options=sub_asm["assembly_id"].head(100).tolist(),
                    )
                    if pick_id:
                        detail = get_engine().get_assembly_detail(pick_id)
                        if detail and detail.get("layers"):
                            st.dataframe(pd.DataFrame(detail["layers"]), width="stretch", hide_index=True)

        elif db_view == opt_prod:
            q_prod = st.text_input("Search product name, code, or manufacturer", "")
            sub_prod = products_df.copy()
            if q_prod.strip():
                mask = (
                    sub_prod["product_name"].fillna("").str.contains(q_prod, case=False)
                    | sub_prod["product_code"].fillna("").str.contains(q_prod, case=False)
                    | sub_prod["manufacturer_name"].fillna("").str.contains(q_prod, case=False)
                )
                sub_prod = sub_prod[mask]
            st.caption(f"Showing {len(sub_prod):,} products")
            st.dataframe(sub_prod, width="stretch", hide_index=True)
            if not sub_prod.empty:
                st.download_button(
                    "Export Products (.xlsx)",
                    data=to_excel_bytes(sub_prod, "v3_Products"),
                    file_name="SpecSynth_v3_Products.xlsx",
                    mime="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                )

        else:
            render_html(
                f"""
                <div class="ss-section-box">
                    <strong>Isolated Staging Store:</strong> Newly ingested manufacturer PDFs are stored in
                    <code>staging_extractions.db</code> (<code>staged_products</code>) without mutating the read-only
                    <code>{ds}</code> production database. Web-search results from the Revit pane land here too
                    (<code>product_type</code> = "web search result", <code>NEEDS_REVIEW</code>).
                </div>
                """
            )
            if staging_df.empty:
                st.info("No staged extractions found in staging_extractions.db yet.")
            else:
                show_stg = [
                    c
                    for c in [
                        "id",
                        "product_name",
                        "manufacturer",
                        "model_number",
                        "category",
                        "product_type",
                        "verification_status",
                        "extraction_confidence",
                        "category_confidence",
                        "training_eligible",
                        "source_file",
                        "created_at",
                    ]
                    if c in staging_df.columns
                ]
                st.dataframe(staging_df[show_stg], width="stretch", hide_index=True)
                sel_stg_id = st.selectbox(
                    "Inspect Staged JSON Attributes (ID)",
                    options=staging_df["id"].tolist(),
                )
                row_match = staging_df[staging_df["id"] == sel_stg_id]
                if not row_match.empty:
                    raw_json = row_match.iloc[0].get("attributes_json", "{}")
                    try:
                        st.json(json.loads(raw_json))
                    except Exception:
                        st.code(str(raw_json))

    # -----------------------------------------------------------------------
    # TAB 5: Embodied Carbon (EPD) — ver2 addition, same rule as the Revit pane (carbon_ver2.py)
    # -----------------------------------------------------------------------
    with tabs[5]:
        carbon_df = load_carbon_df()
        render_html(
            f"""
            <div class="ss-section-box">
                <strong>Embodied Carbon from EPDs:</strong> wall carbon = sum of each layer's EPD <strong>GWP-total A1–A3</strong>
                per m² of wall. A wall gets a total <strong>only when every layer has an EPD value</strong>; otherwise it is
                <code style="color:{AMBER};">CANNOT VERIFY</code>. Expired or industry-average EPDs and implausible values are
                <code style="color:{AMBER};">PRELIMINARY</code>. Same rule as the Revit pane's Compare tab.
            </div>
            """
        )
        if "error" in carbon_df.columns:
            st.warning(f"Carbon data not available: {carbon_df['error'].iloc[0]}")
        else:
            full = carbon_df[carbon_df["gwp_a1a3_kgco2e_m2"].notna()]
            render_html(
                f"""
                <div class="ss-kpi-grid">
                    <div class="ss-kpi-card"><div class="ss-kpi-label">Walls With Full EPD Coverage</div>
                        <div class="ss-kpi-value">{len(full):,}</div><div class="ss-kpi-sub">of {len(carbon_df):,} walls</div></div>
                    <div class="ss-kpi-card"><div class="ss-kpi-label">Walls With ≥1 EPD Layer</div>
                        <div class="ss-kpi-value">{int((carbon_df['covered'] > 0).sum()):,}</div><div class="ss-kpi-sub">partial = CANNOT VERIFY</div></div>
                    <div class="ss-kpi-card"><div class="ss-kpi-label">Products With GWP A1–A3</div>
                        <div class="ss-kpi-value">{cat_info.get('a1a3_products', 0):,}</div><div class="ss-kpi-sub">environmental_properties</div></div>
                </div>
                """
            )
            st.info("GWP-total counts carbon stored in timber, cork or wood fibre as negative in A1–A3. It is released again at "
                    "end of life (C3/C4), so A1–A3 alone favours bio-based walls. Compare like with like.")
            c1, c2 = st.columns(2, gap="large")
            with c1:
                st_counts = carbon_df.groupby("status").size().reset_index(name="walls")
                fig_cs = px.bar(st_counts, x="status", y="walls", text="walls", color="status",
                                color_discrete_map={"CANNOT VERIFY": AMBER, "PRELIMINARY": AMBER, "PARTIALLY_VERIFIED": COBALT,
                                                    "VERIFIED": EMERALD})
                fig_cs.update_traces(textposition="outside")
                apply_plotly_theme(fig_cs, "Carbon Status per Wall", height=380)
                st.plotly_chart(fig_cs, width="stretch")
            with c2:
                if not full.empty:
                    fig_ch = px.histogram(full, x="gwp_a1a3_kgco2e_m2", nbins=40, color_discrete_sequence=[PERIWINKLE])
                    apply_plotly_theme(fig_ch, "GWP-total A1–A3 of Fully Covered Walls (kg CO2e/m²)", height=380)
                    st.plotly_chart(fig_ch, width="stretch")
            if not full.empty:
                st.subheader(f"Walls With a Carbon Total ({len(full)})")
                st.dataframe(full.sort_values("gwp_a1a3_kgco2e_m2"), width="stretch", hide_index=True)
                st.download_button(
                    "Download Carbon Table (.xlsx)",
                    data=to_excel_bytes(full, "EPD_Carbon"),
                    file_name="SpecSynth_EPD_Carbon.xlsx",
                    mime="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                )

    # Global Verification & Provenance Footer
    spacer(36)
    render_html(
        f"""
        <div style="border-top:1px solid {BORDER_SUBTLE};padding-top:18px;margin-top:12px;display:flex;justify-content:space-between;flex-wrap:wrap;gap:12px;font-size:0.78rem;color:{TEXT_EYEBROW};line-height:1.5;">
            <div>
                <strong style="color:{TEXT_SECONDARY};">Verification &amp; Provenance Note:</strong>
                <code>PASS</code> / <code>PARTIALLY_VERIFIED</code> indicates preliminary rule &amp; catalogue checks, not licensed engineering certification.
                Physics-computed layer combinations are explicitly marked <code>PRELIMINARY</code>; newly ingested datasheets remain isolated in <code>staging_extractions.db</code>.
            </div>
            <div style="font-family:{MONO_FONT};">SpecSynth.AI &middot; {ds} Read-Only Engine companion</div>
        </div>
        """
    )


if __name__ == "__main__":
    main()
