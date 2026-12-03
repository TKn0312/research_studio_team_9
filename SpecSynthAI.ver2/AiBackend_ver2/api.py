"""SpecSynth AI.ver2 - thin layer over the team AI backend (GitHub SpecSynthAI_Backend/api.py).

install.ps1 deploys the team api.py as team_api.py and this file as api.py, so the AI Spec Assistant pane
(which starts "python api.py") gets the team backend plus three ver2 additions on POST /api/query:

1. "constraints": the measurable limits the backend understood from the question (max thickness, max U,
   min TLD, fire rating ...). The team engine already uses them to filter, but did not send them back.
   The answer text starts with an "Understood:" line, so the user can see what was actually checked.
2. Honest labels per wall: where the U-value comes from (CALCULATED / ESTIMATED by dataset author /
   MANUFACTURER DECLARED) is added to data_status, and fire ratings that are national certificates
   (e.g. Japanese 耐火構造, not EN 13501-2) are marked "not EN".
3. "evidence" per wall: value types, statuses, source name and URL, for the later model check.

Team files are not edited. Nothing in the catalogue is changed (the database is opened read-only).
"""
import contextvars
import os
import sqlite3
from pathlib import Path

from starlette.requests import Request
from starlette.responses import JSONResponse
from starlette.routing import Route, request_response

from team_api import app, v3_engine

VER2_LAYER = "ver2-constraints-4"
_last_query: dict = {}  # last /api/query, for the Revit model check (GET /api/last-query)
_last_plan: contextvars.ContextVar = contextvars.ContextVar("last_plan", default=None)

# Keep the plan the engine makes for a question, so it can be returned (no second Gemini call).
def _ensure_recording(engine):
    if getattr(engine, "_ver2_recording", False):
        return
    team_plan_route = engine.plan_route

    def plan_route_recording(user_query, api_key=None):
        plan = team_plan_route(user_query, api_key=api_key)
        _last_plan.set(plan)
        return plan

    engine.plan_route = plan_route_recording
    engine._ver2_recording = True


# (field, label, unit, how the engine applies it)
_LIMITS = [
    ("max_thickness_mm", "max thickness", "mm", "<="),
    ("min_thickness_mm", "min thickness", "mm", ">="),
    ("max_u_value", "max U", "W/m²K", "<="),
    ("max_lambda", "max λ", "W/mK", "<="),
    ("min_tld", "min TLD", "dB", ">="),
    ("max_mass_kg_m2", "max mass", "kg/m²", "<="),
    ("fire_resistance_contains", "fire rating contains", "", "contains"),
    ("manufacturer_contains", "manufacturer contains", "", "contains"),
    ("assembly_class", "assembly class", "", "="),
]

_U_TYPE_LABEL = {
    "CALCULATED": "U CALCULATED",
    "ESTIMATED_BY_DATASET_AUTHOR": "U ESTIMATED",
    "MANUFACTURER_DECLARED": "U DECLARED",
    "CERTIFIED": "U CERTIFIED",
}


def _fmt(v):
    if isinstance(v, float) and v.is_integer():
        return str(int(v))
    return str(v)


def _constraints(plan):
    out = []
    if plan is None:
        return out
    for field, label, unit, op in _LIMITS:
        v = getattr(plan, field, None)
        if v is None or v == "":
            continue
        out.append({"field": field, "label": label, "operator": op, "value": v, "unit": unit})
    return out


def _understood_line(plan, cons):
    if plan is None:
        return ""
    if plan.target_entity == "unsupported_category":
        return f"Understood: '{plan.detected_category}' (not in the wall catalogue)."
    if not cons:
        return "Understood: no measurable limits (search by meaning only, nothing filtered)."
    parts = []
    for c in cons:
        if c["operator"] == "contains":
            parts.append(f"{c['label']} '{c['value']}'")
        else:
            parts.append(f"{c['label']} {_fmt(c['value'])} {c['unit']}".strip())
    return "Understood: " + " · ".join(parts)


def _evidence_for(ids):
    """Per assembly: U-value type/status (first U row, same row the team engine shows), fire notes, source."""
    if not ids:
        return {}
    ev = {aid: {} for aid in ids}
    marks = ",".join("?" * len(ids))
    uri = f"file:{Path(v3_engine.db_path).as_posix()}?mode=ro"
    with sqlite3.connect(uri, uri=True) as conn:
        for aid, metric, vtype, status, notes in conn.execute(
            f"SELECT assembly_id, metric, value_type, status, notes FROM assembly_performance "
            f"WHERE assembly_id IN ({marks}) AND metric IN ('U_value','fire_resistance') ORDER BY rowid",
            ids,
        ):
            key = "u" if metric == "U_value" else "fire"
            if f"{key}_value_type" in ev[aid]:
                continue
            ev[aid][f"{key}_value_type"] = vtype
            ev[aid][f"{key}_status"] = status
            if key == "fire":
                n = notes or ""
                ev[aid]["fire_en_13501_2"] = "NOT_TRANSFERABLE" not in n
                ev[aid]["fire_notes"] = n
        for aid, sname, url, title in conn.execute(
            f"SELECT a.assembly_id, s.source_name, s.source_url, s.document_title FROM assemblies a "
            f"LEFT JOIN sources s ON a.source_id = s.source_id WHERE a.assembly_id IN ({marks})",
            ids,
        ):
            ev[aid]["source_name"] = sname
            ev[aid]["source_url"] = url
            ev[aid]["source_title"] = title
    return ev


def _label(result):
    walls = result.get("assemblies") or []
    ids = [w["assembly_id"] for w in walls
           if w.get("assembly_class") not in (None, "PRODUCT") and not str(w.get("assembly_class")).startswith("STAGED_")]
    try:
        ev = _evidence_for(ids)
    except Exception as exc:  # labels are extra; never break the answer
        result["ver2_label_error"] = str(exc)
        return
    non_en = 0
    for w in walls:
        e = ev.get(w.get("assembly_id"))
        if not e:
            continue
        w["evidence"] = e
        tag = _U_TYPE_LABEL.get(e.get("u_value_type"))
        if tag and w.get("u_value_W_m2K") is not None:
            w["data_status"] = f"{w.get('data_status') or 'PRELIMINARY'} · {tag}"
        if w.get("fire_resistance") and e.get("fire_en_13501_2") is False:
            w["fire_resistance"] = f"{w['fire_resistance']} · national, not EN 13501-2"
            non_en += 1
    if non_en:
        result["answer"] = (result.get("answer") or "") + (
            f"\nNote: {non_en} result(s) have a national fire rating that is not an EN 13501-2 classification "
            "(CANNOT VERIFY for EU compliance)."
        )


async def query_v3_ver2(request: Request) -> JSONResponse:
    try:
        body = await request.json()
    except Exception:
        return JSONResponse({"error": "Invalid JSON body."}, status_code=400)
    user_q = (body.get("query") or "").strip()
    if not user_q:
        return JSONResponse({"error": "Missing 'query' field."}, status_code=400)
    api_key = (body.get("api_key") or "").strip() or os.environ.get("GEMINI_API_KEY")
    top_k = max(1, min(50, int(body.get("top_k") or 12)))

    _ensure_recording(v3_engine)
    _last_plan.set(None)
    result = v3_engine.query(user_q, api_key=api_key, top_k=top_k)
    plan = _last_plan.get()

    cons = _constraints(plan)
    result["constraints"] = cons
    result["ver2_layer"] = VER2_LAYER
    understood = _understood_line(plan, cons)
    if understood:
        result["answer"] = understood + "\n" + (result.get("answer") or "")
    _label(result)
    _remember(user_q, result)
    return JSONResponse(result)


def _remember(user_q, result):
    """Keep what the model check in Revit needs: the question, its limits and the catalogue matches."""
    import datetime
    _last_query.clear()
    _last_query.update({
        "query": user_q,
        "asked_at": datetime.datetime.now().isoformat(timespec="seconds"),
        "route": result.get("route"),
        "constraints": result.get("constraints") or [],
        "matches": [
            {k: w.get(k) for k in ("assembly_id", "assembly_name", "manufacturer_name", "total_thickness_mm",
                                   "u_value_W_m2K", "sound_tld_dB", "fire_resistance", "data_status", "evidence")}
            for w in (result.get("assemblies") or [])
        ],
    })


async def last_query(request: Request) -> JSONResponse:
    if not _last_query:
        return JSONResponse({"error": "No query has been asked since the backend started."}, status_code=404)
    return JSONResponse(_last_query)


_cluster_map_cache = None


async def cluster_map(request: Request) -> JSONResponse:
    """Every catalogue assembly as a point: the team's PCA 2-D coordinates and K-Means cluster
    (assembly_clusters.sqlite, made by cluster_assemblies.py; read-only). For the Assistant's cluster map."""
    global _cluster_map_cache
    if _cluster_map_cache is None:
        db = Path(__file__).resolve().parent / "assembly_clusters.sqlite"
        if not db.exists():
            return JSONResponse({"error": f"{db.name} not found next to api.py"}, status_code=404)
        con = sqlite3.connect(f"file:{db.as_posix()}?mode=ro", uri=True)
        try:
            pts = [[r[0], r[1], round(r[2], 4), round(r[3], 4)] for r in con.execute(
                "SELECT assembly_id, cluster_id, pca_1, pca_2 FROM assembly_clusters "
                "WHERE pca_1 IS NOT NULL AND pca_2 IS NOT NULL")]
            prof = [dict(zip(("cluster_id", "cluster_label", "count", "median_thickness_mm", "median_u_value_W_m2K"), r))
                    for r in con.execute("SELECT cluster_id, cluster_label, count, median_thickness_mm, "
                                         "median_u_value_W_m2K FROM cluster_profiles ORDER BY cluster_id")]
            # Extra 2-D map views (team table assembly_projections, made by compute_projections.py).
            # Same order as "points"; [x, y] or null when a wall has no value. Absent if the table is missing.
            views = {}
            if con.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name='assembly_projections'").fetchone():
                proj = {r[0]: r[1:] for r in con.execute(
                    "SELECT assembly_id, umap_1, umap_2, tsne_1, tsne_2 FROM assembly_projections")}
                for name, i in (("umap", 0), ("tsne", 2)):
                    col = []
                    for p in pts:
                        v = proj.get(p[0])
                        col.append([round(v[i], 4), round(v[i + 1], 4)] if v and v[i] is not None and v[i + 1] is not None else None)
                    views[name] = col
        finally:
            con.close()
        _cluster_map_cache = {
            "method": "RobustScaler + PCA (2-D for display) + K-Means, cluster_assemblies.py",
            "source": "assembly_clusters.sqlite",
            "fields": ["assembly_id", "cluster_id", "pca_1", "pca_2"],
            "points": pts,
            "clusters": prof,
            "views": views,
            "views_method": "UMAP / t-SNE 2-D of the same features, compute_projections.py (display only; distances between clusters are not meaningful)",
        }
    return JSONResponse(_cluster_map_cache)


async def health_ver2(request: Request) -> JSONResponse:
    return JSONResponse({"status": "ok", "ver2_layer": VER2_LAYER, "v3_stats": v3_engine.get_stats()})


# Swap the two handlers; every other route stays the team's.
for _r in app.router.routes:
    if isinstance(_r, Route) and _r.path == "/api/query":
        _r.endpoint = query_v3_ver2
        _r.app = request_response(query_v3_ver2)
    elif isinstance(_r, Route) and _r.path == "/health":
        _r.endpoint = health_ver2
        _r.app = request_response(health_ver2)

app.router.routes.append(Route("/api/last-query", last_query, methods=["GET"]))
app.router.routes.append(Route("/api/cluster-map", cluster_map, methods=["GET"]))


if __name__ == "__main__":
    import uvicorn

    v3_engine.ensure_chroma_indexed()
    uvicorn.run(app, host="127.0.0.1", port=8000)
