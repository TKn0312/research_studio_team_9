"""SpecSynth AI.ver2 - Technical Companion entry point (Streamlit), 2026-12-05.

install.ps1 deploys the team's companion_app.py (GitHub, unchanged) as team_companion_app.py and this file as
companion_app.py, the same pattern as api.py / team_api.py. Both launchers (the Revit button and
Team9_AI_Backend\\Start-Companion-App.cmd) still run "streamlit run companion_app.py", so nothing else changes.

Pages (a row of page links above every page; the team design hides the Streamlit menu):
  * "Companion · catalogue v3.1" (companion_team_v31_ver2.py, default): the teammate's companion design and tabs,
    on catalogue v3.1, the two-track clustering (real walls R = library groups, computed walls W = PRELIMINARY)
    and UMAP / t-SNE / PCA positions of the v3.1 features; plus product archetypes and EPD carbon.
  * "Team original (v3.0)": the team's app, unchanged (old route kept).
  * "v3.1 tables (simple)": the earlier ver2 page (companion_v31_ver2.py), kept as an extra route.
"""
from pathlib import Path

import streamlit as st

HERE = Path(__file__).resolve().parent

st.set_page_config(page_title="SpecSynth.AI Companion", page_icon="⬡", layout="wide", initial_sidebar_state="collapsed")

pages = []
if (HERE / "companion_team_v31_ver2.py").exists():
    pages.append(st.Page(str(HERE / "companion_team_v31_ver2.py"), title="Companion · catalogue v3.1", icon=":material/hexagon:", default=True))
if (HERE / "team_companion_app.py").exists():
    pages.append(st.Page(str(HERE / "team_companion_app.py"), title="Team original (v3.0)", icon="🗂️"))
pages.append(st.Page(str(HERE / "companion_v31_ver2.py"), title="v3.1 tables (simple)", icon="🧭", default=not pages))

# The team design hides Streamlit's header and sidebar (and with them the page menu), so the page links are drawn
# here, above every page (also above the unchanged team original, so you can always switch back).
pg = st.navigation(pages, position="hidden")
if len(pages) > 1:
    with st.container(horizontal=True, gap="small"):
        for p in pages:
            st.page_link(p, label=p.title, icon=p.icon or None, width="content")
pg.run()
