"""Similar catalogue walls for one Revit wall (ver2, 2026-12-09). Read-only.

Places a wall from the Revit model among the v3.1 two-track clustering (clustering_v3_1/two_tracks_v3_1.sqlite):
  * real walls  = reference-library groups R0.. (manufacturer systems / products; not clustered, see TWO_TRACKS_V3_1.md)
  * computed walls = K-Means clusters W0.. (rule-built walls, PRELIMINARY)

"Similar" = nearest by thickness and U-value only, because those are the two values a Revit wall gives reliably:
    distance = sqrt( ((t - t0) / 100 mm)^2 + ((log10 U - log10 U0) / 0.15)^2 )
(100 mm of thickness weighs like a factor 1.41 in U). Without a U for the Revit wall, thickness only.
The group / cluster of the Revit wall is the most common one among its 15 nearest walls of that track.
This is NOT the clustering model itself (its features include layer data a Revit wall may not have); it says
which catalogue group the wall sits closest to on the two values it has. Codes match /api/cluster-map-v31.

Wall function (2026-12-14, user: an exterior wall was offered an interior partition system, Tiger Dreamy). Every
catalogue wall carries a "use": interior / exterior / both / "" (not known), see _real_use / COMPUTED_USE. When the add-in
sends wall_use ("exterior" or "interior"), walls made for the other use are left out of the lists and the graph, and the
answer says how many were left out ("function"). Without wall_use nothing is filtered (the behaviour before).
Exterior wall systems that cannot be placed on the graph (no thickness / U in their catalogue: the Yoshino Tiger EX fire
certifications, data/Yoshino/yoshino_partition_systems.json "exterior_wall_systems") are counted and named in
"function.unplaced", so an exterior wall is told they exist but cannot be checked (CANNOT VERIFY), instead of getting an
interior product.
"""

from __future__ import annotations

import json
import math
import sqlite3
from collections import Counter
from pathlib import Path

METHOD = ("Nearest catalogue walls by thickness and U-value (distance = √((Δt/100 mm)² + (Δlog10 U/0.15)²)); "
          "the wall's group = most common group among its 15 nearest. Real walls: v3.1 reference library groups (R). "
          "Computed walls: v3.1 K-Means clusters (W), PRELIMINARY.")

_cache: dict | None = None

# Use of the computed walls, by template (Production Catalogue v3.0 "application" of COMPUTED_TEMPLATE_COMBINATION):
# all six are insulated envelope build-ups (T1 = masonry + internal insulated lining, T2-T4 / T6 = external insulation,
# T5 = façade sandwich panel), so they are exterior walls.
COMPUTED_USE = {"T1_INTERNAL_LINING": "exterior", "T2_EXTERNAL_INSULATION_NO_FINISH": "exterior",
                "T3_MASONRY_EXTERNAL_INSULATION": "exterior", "T4_CLT_EXTERNAL_INSULATION_CEMENT_BOARD": "exterior",
                "T5_SANDWICH_PANEL_SINGLE_LAYER": "exterior", "T6_V16_CLT_EXTERNAL_INSULATION_CEMENT_BOARD": "exterior"}

# Magon Master Panel families: "intended_use" in studio\dataset\magon_masterpanel_walls.json (from the Master Panel
# general catalogue): Master-F façade cladding, Master-Frigo cold rooms, Master-Modul modular buildings + interior
# partitions, Master-Basic PIR board for floors, walls and ceilings.
MAGON_USE = {"Master-F ": "exterior", "Master-Frigo": "interior", "Master-Modul": "both", "Master-Basic": "both"}


def _real_use(name: str, application: str, library_group: str) -> str:
    """interior / exterior / both / "" for one real catalogue wall (from its library group, application or family)."""
    app = (application or "").lower()
    for fam, use in MAGON_USE.items():
        if (name or "").startswith(fam):
            return use
    if "external" in app or "exterior" in app or "facade" in app or "façade" in app or library_group.startswith("External"):
        return "exterior"
    # Internal partitions (fire / acoustic systems) and the rule templates (party, corridor, plant room, core / shaft
    # walls, shaft walls, solid gypsum wall): all walls inside the building
    if library_group.startswith("Internal partitions") or library_group.startswith("Other / rule templates"):
        return "interior"
    return ""


def _fits(row_use: str, wall_use: str | None) -> bool:
    """True when a catalogue wall may be offered for a wall of this use ("" = not known: always offered)."""
    return not wall_use or row_use in ("", "both", wall_use)


def _exterior_catalogue(folder: Path) -> list[dict]:
    """Exterior wall systems of the shared Yoshino dataset (Tiger EX), if the file is there (read-only)."""
    for p in (folder / "yoshino_partition_systems.json",                                    # installed copy
              Path(__file__).resolve().parents[2] / "data" / "Yoshino" / "yoshino_partition_systems.json"):   # repo
        if p.exists():
            try:
                return json.loads(p.read_text(encoding="utf-8")).get("exterior_wall_systems") or []
            except (OSError, ValueError):
                return []
    return []


def _load(folder: Path) -> dict:
    global _cache
    if _cache is not None:
        return _cache
    db = folder / "two_tracks_v3_1.sqlite"
    if not db.exists():
        raise FileNotFoundError(f"{db.name} not found in {folder}")
    con = sqlite3.connect(f"file:{db.as_posix()}?mode=ro", uri=True)
    try:
        real = con.execute("SELECT assembly_id, assembly_name, manufacturer_name, assembly_class, total_thickness_mm, "
                           "u_value_W_m2K, data_status, library_group, application FROM real_wall_library").fetchall()
        comp = con.execute("SELECT assembly_id, template, cluster_id, cluster_label, total_thickness_mm, u_value_W_m2K, "
                           "insulation_thickness_mm FROM computed_wall_clusters").fetchall()
    finally:
        con.close()
    groups = sorted({r[7] for r in real})            # same order as /api/cluster-map-v31 (R0, R1, R2)
    gid = {g: i for i, g in enumerate(groups)}
    real_rows = [dict(id=r[0], name=r[1] or r[0], manufacturer=r[2] or "", kind=r[3] or "", thickness_mm=r[4],
                      u=r[5], status=r[6] or "", group=f"R{gid[r[7]]}", group_label=f"Real walls: {r[7]}",
                      use=_real_use(r[1] or "", r[8] or "", r[7] or "")) for r in real]
    labels = {}
    comp_rows = []
    for a, tpl, cid, lab, t, u, ins in comp:
        labels[int(cid)] = lab
        comp_rows.append(dict(id=a, name=f"{(tpl or '').replace('_', ' ').title()} · {t or 0:.0f} mm", manufacturer="",
                              kind="COMPUTED", thickness_mm=t, u=u, status="PRELIMINARY", group=f"W{int(cid)}",
                              group_label=f"{lab} [PRELIMINARY]", insulation_mm=ins, use=COMPUTED_USE.get(tpl or "", "")))
    _cache = {"real": real_rows, "computed": comp_rows, "exterior_unplaced": _exterior_catalogue(folder),
              "real_groups": {f"R{i}": f"Real walls: {g}" for g, i in gid.items()},
              "computed_groups": {f"W{c}": f"{l} [PRELIMINARY]" for c, l in labels.items()}}
    return _cache


def _dist(t0: float | None, u0: float | None, row: dict) -> float | None:
    t, u = row["thickness_mm"], row["u"]
    if t is None or t0 is None:
        return None
    d = ((t - t0) / 100.0) ** 2
    if u0 is not None:
        if u is None or u <= 0:
            return None
        d += ((math.log10(u) - math.log10(u0)) / 0.15) ** 2
    return math.sqrt(d)


def _passes(row: dict, max_u: float | None, max_t: float | None) -> bool | None:
    if max_u is None and max_t is None:
        return None
    if max_u is not None and (row["u"] is None or row["u"] > max_u + 0.0005):
        return False
    if max_t is not None and (row["thickness_mm"] is None or row["thickness_mm"] > max_t + 0.05):
        return False
    return True


def _track(rows: list[dict], t0, u0, max_u, max_t, k: int) -> dict:
    scored = [(d, r) for r in rows if (d := _dist(t0, u0, r)) is not None]
    scored.sort(key=lambda x: x[0])
    near = scored[:15]
    vote = Counter(r["group"] for _, r in near).most_common(1)
    group = vote[0][0] if vote else None

    def out(d, r):
        o = {k2: r[k2] for k2 in ("id", "name", "manufacturer", "kind", "thickness_mm", "u", "status", "group", "use")}
        o["distance"] = round(d, 3)
        o["passes"] = _passes(r, max_u, max_t)
        return o

    # passing walls of the wall's own group first (same kind of wall), then the nearest of any group
    ok = [(d, r) for d, r in scored if _passes(r, max_u, max_t)]
    ok.sort(key=lambda x: (x[1]["group"] != group, x[0]))
    # one wall per (thickness, U): manufacturer variants of the same system would fill the list otherwise
    seen, uniq = set(), []
    for d, r in ok:
        sig = (round(r["thickness_mm"] or 0), round(r["u"] or 0, 3))
        if sig in seen:
            continue
        seen.add(sig)
        uniq.append((d, r))
    passing = [out(d, r) for d, r in uniq[:k]]
    return {"group": group, "group_votes": vote[0][1] if vote else 0, "nearest": [out(d, r) for d, r in scored[:k]],
            "passing": passing, "compared": len(scored)}


def _wall_use(v) -> str | None:
    s = str(v or "").strip().lower()
    return s if s in ("exterior", "interior") else None


def similar(folder: Path, thickness_mm, u_value, max_u=None, max_thickness_mm=None, k: int = 6, wall_use=None) -> dict:
    data = _load(folder)
    wu = _wall_use(wall_use)
    t0 = float(thickness_mm) if thickness_mm else None
    u0 = float(u_value) if u_value and float(u_value) > 0 else None
    mu = float(max_u) if max_u else None
    mt = float(max_thickness_mm) if max_thickness_mm else None
    if t0 is None:
        raise ValueError("thickness_mm is needed")
    if t0 <= 0:
        raise ValueError("thickness_mm must be more than 0")
    real_rows = [r for r in data["real"] if _fits(r["use"], wu)]
    comp_rows = [r for r in data["computed"] if _fits(r["use"], wu)]
    real = _track(real_rows, t0, u0, mu, mt, k)
    comp = _track(comp_rows, t0, u0, mu, mt, k)
    real["group_label"] = data["real_groups"].get(real["group"] or "", "")
    comp["group_label"] = data["computed_groups"].get(comp["group"] or "", "")
    # points to draw: every real wall + every 8th computed wall (display only), [thickness, U, group].
    # 2026-12-13 (user: "select a wall inside the graph"): each point also carries the wall itself, appended after
    # the first three values so older add-ins (which read only [0..2]) still work:
    # [thickness, U, group, id, name, manufacturer, kind, status, passes, use]
    def pt(r):
        return [r["thickness_mm"], r["u"], r["group"], r["id"], r["name"], r["manufacturer"], r["kind"], r["status"],
                _passes(r, mu, mt), r["use"]]
    pts = [pt(r) for r in data["real"] if r["thickness_mm"] and r["u"] and _fits(r["use"], wu)]
    # (the every-8th sample is taken from the whole list, so an unfiltered graph shows the same dots as before)
    pts += [pt(r) for i, r in enumerate(data["computed"]) if i % 8 == 0 and r["thickness_mm"] and r["u"] and _fits(r["use"], wu)]
    unplaced = data["exterior_unplaced"] if wu == "exterior" else []
    function = {
        "wall_use": wu or "",
        "rule": ("only catalogue walls for " + wu + " use (or both uses) are compared" if wu
                 else "wall use not known: all catalogue walls are compared"),
        "hidden_real": len(data["real"]) - len(real_rows), "hidden_computed": len(data["computed"]) - len(comp_rows),
        "unplaced": {
            "count": len(unplaced),
            "note": ("Exterior wall systems in the catalogue without a total thickness or U-value (fire certifications of "
                     "timber-frame exterior walls): they cannot be placed on the graph or checked against your limits "
                     "(CANNOT VERIFY)." if unplaced else ""),
            "examples": [{"id": x.get("id", ""), "name": x.get("name_en", ""), "rating": x.get("rating_en", ""),
                          "certificates": x.get("certificates", []), "evidence": x.get("evidence", "")} for x in unplaced[:3]],
            "source": "Yoshino Gypsum Tiger EX Progre / Tiger EX Hyper catalogue (2026-07), data/Yoshino" if unplaced else "",
        },
    }
    return {"method": METHOD, "used_u": u0 is not None, "real": real, "computed": comp,
            "groups": {**data["real_groups"], **data["computed_groups"]}, "points": pts, "function": function}
