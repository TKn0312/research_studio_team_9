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
"""

from __future__ import annotations

import math
import sqlite3
from collections import Counter
from pathlib import Path

METHOD = ("Nearest catalogue walls by thickness and U-value (distance = √((Δt/100 mm)² + (Δlog10 U/0.15)²)); "
          "the wall's group = most common group among its 15 nearest. Real walls: v3.1 reference library groups (R). "
          "Computed walls: v3.1 K-Means clusters (W), PRELIMINARY.")

_cache: dict | None = None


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
                           "u_value_W_m2K, data_status, library_group FROM real_wall_library").fetchall()
        comp = con.execute("SELECT assembly_id, template, cluster_id, cluster_label, total_thickness_mm, u_value_W_m2K, "
                           "insulation_thickness_mm FROM computed_wall_clusters").fetchall()
    finally:
        con.close()
    groups = sorted({r[7] for r in real})            # same order as /api/cluster-map-v31 (R0, R1, R2)
    gid = {g: i for i, g in enumerate(groups)}
    real_rows = [dict(id=r[0], name=r[1] or r[0], manufacturer=r[2] or "", kind=r[3] or "", thickness_mm=r[4],
                      u=r[5], status=r[6] or "", group=f"R{gid[r[7]]}", group_label=f"Real walls: {r[7]}") for r in real]
    labels = {}
    comp_rows = []
    for a, tpl, cid, lab, t, u, ins in comp:
        labels[int(cid)] = lab
        comp_rows.append(dict(id=a, name=f"{(tpl or '').replace('_', ' ').title()} · {t or 0:.0f} mm", manufacturer="",
                              kind="COMPUTED", thickness_mm=t, u=u, status="PRELIMINARY", group=f"W{int(cid)}",
                              group_label=f"{lab} [PRELIMINARY]", insulation_mm=ins))
    _cache = {"real": real_rows, "computed": comp_rows,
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
        o = {k2: r[k2] for k2 in ("id", "name", "manufacturer", "kind", "thickness_mm", "u", "status", "group")}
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


def similar(folder: Path, thickness_mm, u_value, max_u=None, max_thickness_mm=None, k: int = 6) -> dict:
    data = _load(folder)
    t0 = float(thickness_mm) if thickness_mm else None
    u0 = float(u_value) if u_value and float(u_value) > 0 else None
    mu = float(max_u) if max_u else None
    mt = float(max_thickness_mm) if max_thickness_mm else None
    if t0 is None:
        raise ValueError("thickness_mm is needed")
    if t0 <= 0:
        raise ValueError("thickness_mm must be more than 0")
    real = _track(data["real"], t0, u0, mu, mt, k)
    comp = _track(data["computed"], t0, u0, mu, mt, k)
    real["group_label"] = data["real_groups"].get(real["group"] or "", "")
    comp["group_label"] = data["computed_groups"].get(comp["group"] or "", "")
    # points to draw: every real wall + every 8th computed wall (display only), [thickness, U, group].
    # 2026-12-13 (user: "select a wall inside the graph"): each point also carries the wall itself, appended after
    # the first three values so older add-ins (which read only [0..2]) still work:
    # [thickness, U, group, id, name, manufacturer, kind, status, passes]
    def pt(r):
        return [r["thickness_mm"], r["u"], r["group"], r["id"], r["name"], r["manufacturer"], r["kind"], r["status"],
                _passes(r, mu, mt)]
    pts = [pt(r) for r in data["real"] if r["thickness_mm"] and r["u"]]
    pts += [pt(r) for i, r in enumerate(data["computed"]) if i % 8 == 0 and r["thickness_mm"] and r["u"]]
    return {"method": METHOD, "used_u": u0 is not None, "real": real, "computed": comp,
            "groups": {**data["real_groups"], **data["computed_groups"]}, "points": pts}
