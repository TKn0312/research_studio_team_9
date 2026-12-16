"""SpecSynth AI.ver2 - thin layer over the team AI backend (GitHub SpecSynthAI_Backend/api.py).

install.ps1 deploys the team api.py as team_api.py and this file as api.py, so the AI Spec Assistant pane
(which starts "python api.py") gets the team backend plus five ver2 additions on POST /api/query:

1. "constraints": the measurable limits the backend understood from the question (max thickness, max U,
   min TLD, fire rating ...). The team engine already uses them to filter, but did not send them back.
   The answer text starts with an "Understood:" line, so the user can see what was actually checked.
2. Honest labels per wall: where the U-value comes from (CALCULATED / ESTIMATED by dataset author /
   MANUFACTURER DECLARED) is added to data_status, and fire ratings that are national certificates
   (e.g. Japanese 耐火構造, not EN 13501-2) are marked "not EN".
3. "evidence" per wall: value types, statuses, source name and URL, for the later model check.
4. Questions that name a catalogue manufacturer of products (not of wall systems) also search products
   (the team router only does that for a few words and six brand names).
5. Wall questions that name a wall-system maker (Yoshino, Pladur, Magon) are filtered to that maker's walls.

Extra GET routes: /api/last-query, /api/cluster-map (team clustering, v3.0) and /api/cluster-map-v31
(two-track clustering v3.1, read from the clustering_v3_1 folder next to this file).
Added 2026-12-05 (layer ver2-constraints-8): POST /api/web-product-search + /api/web-product-stage
(web_search_ver2.py, results PARTIALLY_VERIFIED at most, staged as NEEDS_REVIEW), GET /api/carbon/assembly/{id},
POST /api/carbon/layers and GET /api/carbon/insulations (carbon_ver2.py, EPD GWP-total A1-A3).
(Climate Analysis runs inside the add-in, Services/ClimateEstimator.cs, and needs no backend.)

Team files are not edited. Nothing in the catalogue is changed (the database is opened read-only).
"""
import contextvars
import os
import re
import sqlite3
from pathlib import Path

from starlette.requests import Request
from starlette.responses import JSONResponse
from starlette.routing import Route, request_response

from team_api import app, v3_engine

VER2_LAYER = "ver2-constraints-9"
_last_query: dict = {}  # last /api/query, for the Revit model check (GET /api/last-query)
_last_plan: contextvars.ContextVar = contextvars.ContextVar("last_plan", default=None)

# Keep the plan the engine makes for a question, so it can be returned (no second Gemini call).
def _ensure_recording(engine):
    if getattr(engine, "_ver2_recording", False):
        return
    team_plan_route = engine.plan_route

    def plan_route_recording(user_query, api_key=None):
        plan = team_plan_route(user_query, api_key=api_key)
        plan = _manufacturer_product_route(plan, user_query)
        _last_plan.set(plan)
        return plan

    engine.plan_route = plan_route_recording
    engine._ver2_recording = True


# 4. Manufacturer names -> product search (2026-12-05). The team router looks at products only for a few words
#    ("product", "board", "lambda") and six brand names. A question that names a catalogue manufacturer that has
#    products but no wall systems ("Essepi CLT panel", "ISOMAT EPS graphite") now searches products too.
#    Questions with wall words (wall, partition, U-value ...) and manufacturers of wall systems (e.g. Yoshino)
#    keep the team's route.
# 5. Wall-system makers -> manufacturer filter (2026-12-05). A wall question that names a maker of wall systems in
#    the catalogue (Yoshino, Pladur, Magon) sets the engine's existing manufacturer filter, so only that maker's
#    walls are returned (the meaning-only search could miss them). The "Understood:" line shows the filter.
_ASSEMBLY_WORDS = re.compile(r"\b(wall|walls|assembly|assemblies|partition|partitions|envelope|u-value|u_value|tld|passive|cluster|layer|layers)\b")
_NAME_STOP = {"building", "solutions", "insulation", "insulations", "group", "industries", "industry", "limited", "ltd", "gmbh",
              "s.a.", "s.p.a.", "s.r.l", "srl", "spa", "nyrt", "plaat", "sanayi", "ticaret", "products", "systems", "materials",
              "international", "company", "corporation", "the", "and", "pty", "oyj", "nv", "bv", "ag", "as", "sa", "sl", "inc"}
_PLACE_WORDS = {"europe", "european", "france", "british", "britain", "east", "west", "north", "south", "spain", "italia", "italy",
                "germany", "deutschland", "hungary", "vietnam", "india", "mexico", "australia", "brand", "construction", "technologies",
                "technology", "manufacturing", "holding", "holdings", "d.o.o", "a.s", "kft", "s.l", "s.r.l", "s.a", "co.", "ltd.",
                # generic words found in maker names that are also ordinary query words
                "brick", "fiber", "fibre", "peak", "performance", "power", "middle", "system", "innovations", "packaging",
                "renewable", "plywood", "beton", "clima", "relais", "grup", "grupo", "l.l.c", "s.p.a", "x-lam", "xlam",
                "styrene", "bonus"}
_maker_tokens = None
_wall_maker_tokens = None
_WALL_MAKER_STOP = {"gypsum", "master", "panel", "panels", "group"}


def _load_maker_tokens():
    """Distinctive name words of manufacturers that have products but no wall systems in the catalogue."""
    tokens = set()
    try:
        uri = f"file:{Path(v3_engine.db_path).as_posix()}?mode=ro"
        with sqlite3.connect(uri, uri=True) as con:
            rows = con.execute("""
                SELECT DISTINCT m.manufacturer_name FROM manufacturers m
                WHERE EXISTS (SELECT 1 FROM products p WHERE p.manufacturer_id = m.manufacturer_id)
                  AND NOT EXISTS (SELECT 1 FROM assemblies a WHERE a.manufacturer_id = m.manufacturer_id)""").fetchall()
            # Words that also name materials or walls ("gypsum", "brick", "cork", "glass" ...) are not brand words,
            # and neither are words of makers that DO have wall systems (e.g. Saint-Gobain via British Gypsum).
            common = set()
            for (txt,) in con.execute("""
                    SELECT m.manufacturer_name FROM manufacturers m
                    WHERE EXISTS (SELECT 1 FROM assemblies a WHERE a.manufacturer_id = m.manufacturer_id)"""):
                common.update(w.strip(".-") for w in re.split(r"[\s,/()]+", (txt or "").lower()))
            for (txt,) in con.execute("""
                    SELECT assembly_name FROM assemblies UNION ALL SELECT family_name FROM material_families
                    UNION ALL SELECT material_family_id FROM material_families UNION ALL SELECT category_id FROM material_families"""):
                common.update(w.strip(".-") for w in re.split(r"[\s,/()_+:]+", (txt or "").lower()))
        for (name,) in rows:
            for w in re.split(r"[\s,/()]+", (name or "").lower()):
                w = w.strip(".-")
                if len(w) >= 4 and w not in _NAME_STOP and w not in _PLACE_WORDS and w not in common and not w.isdigit():
                    tokens.add(w)
    except Exception:
        pass  # no catalogue: keep the team's routing unchanged
    return tokens


def _load_wall_maker_tokens():
    """Distinctive name words of manufacturers that have wall systems (assemblies) in the catalogue."""
    tokens = set()
    try:
        uri = f"file:{Path(v3_engine.db_path).as_posix()}?mode=ro"
        with sqlite3.connect(uri, uri=True) as con:
            rows = con.execute("""
                SELECT DISTINCT m.manufacturer_name FROM manufacturers m
                WHERE EXISTS (SELECT 1 FROM assemblies a WHERE a.manufacturer_id = m.manufacturer_id)""").fetchall()
            material = set()
            for (txt,) in con.execute("SELECT family_name FROM material_families UNION ALL SELECT material_family_id FROM material_families"):
                material.update(w.strip(".-") for w in re.split(r"[\s,/()_+:]+", (txt or "").lower()))
        for (name,) in rows:
            for w in re.split(r"[\s,/()]+", (name or "").lower()):
                w = w.strip(".-")
                if (len(w) >= 4 and w not in _NAME_STOP and w not in _PLACE_WORDS and w not in _WALL_MAKER_STOP
                        and w not in material and not w.isdigit()):
                    tokens.add(w)
    except Exception:
        pass
    return tokens


def _manufacturer_product_route(plan, user_query):
    global _maker_tokens, _wall_maker_tokens
    try:
        if plan is None or getattr(plan, "target_entity", None) != "assembly":
            return plan
        ql = (user_query or "").lower()
        if _wall_maker_tokens is None:
            _wall_maker_tokens = _load_wall_maker_tokens()
        wall_hit = next((t for t in sorted(_wall_maker_tokens) if re.search(rf"(?<![\w-]){re.escape(t)}(?![\w-])", ql)), None)
        if wall_hit:
            if not getattr(plan, "manufacturer_contains", None):
                plan.manufacturer_contains = wall_hit  # engine filter: substring of manufacturer_name, case-insensitive
                if plan.route == "semantic":
                    plan.route = "hybrid"
                plan.reasoning = (plan.reasoning or "") + f" [wall-system maker '{wall_hit}' named -> manufacturer filter]"
            return plan
        if _ASSEMBLY_WORDS.search(ql):
            return plan
        if _maker_tokens is None:
            _maker_tokens = _load_maker_tokens()
        hit = next((t for t in sorted(_maker_tokens) if re.search(rf"(?<![\w-]){re.escape(t)}(?![\w-])", ql)), None)
        if not hit:
            return plan
        plan.target_entity = "product"
        plan.detected_category = "Thermal Insulation / Board"
        plan.reasoning = (plan.reasoning or "") + f" [manufacturer '{hit}' named -> product search]"
    except Exception:
        pass  # never break the team route
    return plan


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


_cluster_map_v31_cache = None


async def cluster_map_v31(request: Request) -> JSONResponse:
    """Two-track clustering v3.1 (clustering_v3_1\\two_tracks_v3_1.py) in the same shape as /api/cluster-map.
    Real walls are a reference library (groups, not clusters); computed walls are clustered separately and are
    PRELIMINARY. The 2-D positions are the v3.1 PCA of all walls (assembly_clusters_v3_1.sqlite), for display only.
    Group ids: 0-2 real-wall library groups, 3+ computed-wall clusters (W0 = 3). Read-only."""
    global _cluster_map_v31_cache
    if _cluster_map_v31_cache is None:
        folder = Path(__file__).resolve().parent / "clustering_v3_1"
        tracks, pca = folder / "two_tracks_v3_1.sqlite", folder / "assembly_clusters_v3_1.sqlite"
        missing = [p.name for p in (tracks, pca) if not p.exists()]
        if missing:
            return JSONResponse({"error": f"{', '.join(missing)} not found in {folder}"}, status_code=404)
        con = sqlite3.connect(f"file:{tracks.as_posix()}?mode=ro", uri=True)
        try:
            real = con.execute("SELECT assembly_id, library_group, total_thickness_mm, u_value_W_m2K "
                               "FROM real_wall_library").fetchall()
            groups = sorted({r[1] for r in real})
            gid = {g: i for i, g in enumerate(groups)}
            offset = len(groups)
            comp = con.execute("SELECT assembly_id, cluster_id FROM computed_wall_clusters").fetchall()
            comp_prof = con.execute("SELECT cluster_id, cluster_label, count, median_thickness_mm, median_u_value_W_m2K "
                                    "FROM cluster_profiles WHERE track='computed_walls' ORDER BY cluster_id").fetchall()
        finally:
            con.close()
        group_of = {r[0]: gid[r[1]] for r in real}
        group_of.update({a: offset + int(c) for a, c in comp})

        def median(vals):
            v = sorted(x for x in vals if x is not None)
            if not v:
                return None
            m = len(v) // 2
            return round(v[m] if len(v) % 2 else (v[m - 1] + v[m]) / 2, 4)

        prof = []
        for g in groups:
            rows = [r for r in real if r[1] == g]
            prof.append({"cluster_id": gid[g], "cluster_label": f"Real walls: {g}", "count": len(rows),
                         "median_thickness_mm": median(r[2] for r in rows),
                         "median_u_value_W_m2K": median(r[3] for r in rows), "track": "real_walls"})
        for cid, label, count, mt, mu in comp_prof:
            prof.append({"cluster_id": offset + int(cid), "cluster_label": f"{label} [PRELIMINARY]", "count": count,
                         "median_thickness_mm": mt, "median_u_value_W_m2K": mu, "track": "computed_walls"})
        con = sqlite3.connect(f"file:{pca.as_posix()}?mode=ro", uri=True)
        try:
            pts = [[r[0], group_of[r[0]], round(float(r[1]), 4), round(float(r[2]), 4)] for r in con.execute(  # stored as text
                "SELECT assembly_id, pca_1, pca_2 FROM assembly_clusters WHERE pca_1 IS NOT NULL AND pca_2 IS NOT NULL")
                if r[0] in group_of]
        finally:
            con.close()
        placed = {p[0] for p in pts}
        # Walls without a map position (no U-value, so no PCA point) still belong to a group.
        unplaced = [[a, g] for a, g in sorted(group_of.items()) if a not in placed]
        _cluster_map_v31_cache = {
            "method": "v3.1 two tracks: real walls = reference library groups (not clustered); computed walls = "
                      "K-Means, equal weight per template (PRELIMINARY). Positions: v3.1 PCA, display only.",
            "source": "clustering_v3_1/two_tracks_v3_1.sqlite + assembly_clusters_v3_1.sqlite",
            "fields": ["assembly_id", "cluster_id", "pca_1", "pca_2"],
            "points": pts,
            "clusters": prof,
            "unplaced": unplaced,
            "views": {},
            "views_method": "",
        }
    return JSONResponse(_cluster_map_v31_cache)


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
app.router.routes.append(Route("/api/cluster-map-v31", cluster_map_v31, methods=["GET"]))

# Web product search (2026-12-05, web_search_ver2.py): results are PARTIALLY_VERIFIED (web) leads, never catalogue data.
async def web_product_search(request: Request) -> JSONResponse:
    from starlette.concurrency import run_in_threadpool
    import web_search_ver2
    try:
        body = await request.json()
    except Exception:
        return JSONResponse({"error": "Invalid JSON body."}, status_code=400)
    api_key = (body.get("api_key") or "").strip() or os.environ.get("GEMINI_API_KEY")
    if not api_key:
        return JSONResponse({"error": "A Gemini API key is needed for the web search."}, status_code=400)
    try:
        res = await run_in_threadpool(web_search_ver2.search, body.get("query") or "", api_key, int(body.get("max_pages") or 3))
        return JSONResponse(res)
    except ValueError as exc:
        return JSONResponse({"error": str(exc)}, status_code=400)
    except Exception as exc:
        return JSONResponse({"error": str(exc)[:400]}, status_code=502)


async def web_product_stage(request: Request) -> JSONResponse:
    from starlette.concurrency import run_in_threadpool
    import web_search_ver2
    from team_api import staging_storage
    try:
        body = await request.json()
    except Exception:
        return JSONResponse({"error": "Invalid JSON body."}, status_code=400)
    try:
        rec = await run_in_threadpool(web_search_ver2.stage, body.get("candidate") or {}, staging_storage)
        return JSONResponse({"status": "ok", "staged": rec})
    except ValueError as exc:
        return JSONResponse({"error": str(exc)}, status_code=400)
    except Exception as exc:
        return JSONResponse({"error": str(exc)[:400]}, status_code=500)


app.router.routes.append(Route("/api/web-product-search", web_product_search, methods=["POST"]))
app.router.routes.append(Route("/api/web-product-stage", web_product_stage, methods=["POST"]))

# Embodied carbon from EPDs (2026-12-05, carbon_ver2.py): GWP-total A1-A3 per m² of wall, CANNOT VERIFY unless
# every layer has an EPD value. Read-only.
def _catalogue_db() -> str:
    import v3_engine as _v3mod  # module (the name v3_engine above is the team's engine object)
    return str(_v3mod.V3_DB_DEFAULT)


async def carbon_assembly(request: Request) -> JSONResponse:
    from starlette.concurrency import run_in_threadpool
    import carbon_ver2
    aid = request.path_params["assembly_id"]
    res = await run_in_threadpool(carbon_ver2.assembly_carbon, _catalogue_db(), aid)
    if res is None:
        return JSONResponse({"error": f"Assembly '{aid}' not found."}, status_code=404)
    return JSONResponse(res)


async def carbon_layers(request: Request) -> JSONResponse:
    from starlette.concurrency import run_in_threadpool
    import carbon_ver2
    try:
        body = await request.json()
        layers = [l for l in (body.get("layers") or []) if isinstance(l, dict)]
    except Exception:
        return JSONResponse({"error": "Invalid JSON body."}, status_code=400)
    return JSONResponse(await run_in_threadpool(carbon_ver2.layers_carbon, _catalogue_db(), layers))


app.router.routes.append(Route("/api/carbon/assembly/{assembly_id}", carbon_assembly, methods=["GET"]))
app.router.routes.append(Route("/api/carbon/layers", carbon_layers, methods=["POST"]))


async def carbon_insulations(request: Request) -> JSONResponse:
    from starlette.concurrency import run_in_threadpool
    import carbon_ver2
    return JSONResponse({"insulations": await run_in_threadpool(carbon_ver2.insulations_with_epd, _catalogue_db())})


app.router.routes.append(Route("/api/carbon/insulations", carbon_insulations, methods=["GET"]))


# Similar catalogue walls for one Revit wall (2026-12-09, similar_walls_ver2.py): nearest real walls (library groups R)
# and computed walls (clusters W, PRELIMINARY) by thickness and U. Read-only.
async def similar_walls(request: Request) -> JSONResponse:
    from starlette.concurrency import run_in_threadpool
    import similar_walls_ver2
    try:
        b = await request.json()
    except Exception:
        return JSONResponse({"error": "Invalid JSON body."}, status_code=400)
    folder = Path(__file__).resolve().parent / "clustering_v3_1"
    try:
        res = await run_in_threadpool(similar_walls_ver2.similar, folder, b.get("thickness_mm"), b.get("u_value"),
                                      b.get("max_u"), b.get("max_thickness_mm"), int(b.get("k") or 6),
                                      b.get("wall_use"))   # 2026-12-14: "exterior" / "interior" (optional)
        return JSONResponse(res)
    except (ValueError, FileNotFoundError) as exc:
        return JSONResponse({"error": str(exc)}, status_code=400)


app.router.routes.append(Route("/api/similar-walls", similar_walls, methods=["POST"]))


# Manufacturer document of one catalogue product (2026-12-13, product_source_ver2.py): for the Fix dialog's
# "Best options" list, the clicked catalogue option's PDF / datasheet. Read-only.
async def product_source(request: Request) -> JSONResponse:
    from starlette.concurrency import run_in_threadpool
    import product_source_ver2
    pid = request.path_params["product_id"]
    res = await run_in_threadpool(product_source_ver2.product_source, _catalogue_db(), pid)
    if res is None:
        return JSONResponse({"error": f"Product '{pid}' not found."}, status_code=404)
    return JSONResponse(res)


app.router.routes.append(Route("/api/product-source/{product_id}", product_source, methods=["GET"]))


if __name__ == "__main__":
    import uvicorn

    v3_engine.ensure_chroma_indexed()
    uvicorn.run(app, host="127.0.0.1", port=8000)
