"""SpecSynth AI.ver2 - embodied carbon from EPDs (A1-A3 GWP-total), 2026-12-05.

Wall carbon = sum over layers of the layer's GWP-total A1-A3 per m² of wall. A layer counts only when its
catalogue variant has an EPD value in environmental_properties (catalogue v3.1). Read-only.

Layer rule (one value per layer, first that applies):
  1. EPD value of that variant declared per 1 m² (EPD_DECLARED_ORIGINAL_UNIT)      -> value (x thickness ratio*)
  2. EPD value of that variant declared per 1 m³                                    -> value x thickness [m]
  3. EPD value of the variant's product declared per 1 m³ (product-level EPD)       -> value x thickness [m]
  4. The dataset's own per-m² conversion for that variant (DERIVED_PER_M2)          -> value (x thickness ratio*)
  Anything else (per kg, per tonne, "1 m² at 100 mm" product-level rows) needs a density or thickness that
  is not stated with the value, so the layer is CANNOT VERIFY.
  * A per-m² value holds for the variant's own thickness. When a Revit layer is thicker or thinner, the value is
    scaled by the thickness ratio and the layer becomes PRELIMINARY.

Status of the wall: CANNOT VERIFY when any layer has no usable EPD value ("X of Y layers covered", and the sum
of the covered layers is shown separately, never as the wall total). Otherwise the weakest layer status
(PRELIMINARY < PARTIALLY_VERIFIED < VERIFIED); an EPD past its valid-until date makes its layer PRELIMINARY.
"""
from __future__ import annotations

import sqlite3
from datetime import date
from pathlib import Path
from typing import Any, Optional

_RANK = {"PRELIMINARY": 0, "PARTIALLY_VERIFIED": 1, "VERIFIED": 2}
_cache: dict[str, Any] = {}


def _con(db_path: str) -> sqlite3.Connection:
    con = sqlite3.connect(f"file:{Path(db_path).as_posix()}?mode=ro", uri=True)
    con.row_factory = sqlite3.Row
    return con


def _is_m2(declared: str) -> bool:
    d = (declared or "").strip().lower().replace("m2", "m²")
    return d == "1 m²"


def _is_m3(declared: str) -> bool:
    d = (declared or "").strip().lower().replace("m3", "m³")
    return d == "1 m³"


def _load(db_path: str) -> dict:
    key = str(Path(db_path).resolve())
    if _cache.get("key") == key:
        return _cache
    con = _con(db_path)
    try:
        rows = con.execute(
            "SELECT env_record_id, product_id, variant_id, epd_reference, value, unit, declared_unit, value_basis, "
            "epd_valid_until, verification_status, source_id, programme_operator, derivation_note "
            "FROM environmental_properties WHERE indicator='GWP-total' AND module='A1-A3' AND value IS NOT NULL "
            "ORDER BY env_record_id").fetchall()
        variants = {r["variant_id"]: (r["product_id"], r["thickness_mm"]) for r in con.execute(
            "SELECT variant_id, product_id, thickness_mm FROM product_variants")}
        names = {r["variant_id"]: r["variant_name"] for r in con.execute("SELECT variant_id, variant_name FROM product_variants")}
        srcurl = {r["source_id"]: r["source_url"] for r in con.execute("SELECT source_id, source_url FROM sources")}
        density = {r["product_id"]: r["d"] for r in con.execute(
            "SELECT product_id, MIN(numeric_value) AS d FROM technical_properties WHERE property_name LIKE 'density%' "
            "AND numeric_value > 0 GROUP BY product_id")}
    finally:
        con.close()
    by_var: dict[str, list] = {}
    by_prod: dict[str, list] = {}
    for r in rows:
        d = dict(r)
        if d["variant_id"]:
            by_var.setdefault(d["variant_id"], []).append(d)
        else:
            by_prod.setdefault(d["product_id"], []).append(d)
    _cache.clear()
    _cache.update(key=key, by_var=by_var, by_prod=by_prod, variants=variants, names=names, srcurl=srcurl, density=density)
    return _cache


def _status(row: dict, today: str) -> tuple[str, list[str]]:
    st = (row.get("verification_status") or "PRELIMINARY").upper()
    if st not in _RANK:
        st = "PRELIMINARY"
    notes = []
    vu = row.get("epd_valid_until")
    if vu and str(vu) < today:
        notes.append(f"EPD expired {vu}")
        st = "PRELIMINARY"
    dn = str(row.get("derivation_note") or "")
    if "INDUSTRY AVERAGE" in dn.upper():
        notes.append("industry-average EPD, not product-specific")
        st = "PRELIMINARY"
    return st, notes


def _plausibility(value_m3: Optional[float], density: Optional[float]) -> list[str]:
    """Flags only (values are never changed). Burning or storing 1 kg of dry biomass is about 1.8 kg CO2."""
    if value_m3 is None or not density:
        return []
    per_kg = value_m3 / float(density)
    if abs(per_kg) > 2.0:
        return [f"{per_kg:.1f} kg CO2e per kg of material (density {density:g} kg/m³) is unusually large: check the EPD"]
    return []


def layer_carbon(db_path: str, variant_id: Optional[str], thickness_mm: Optional[float], today: Optional[str] = None) -> dict:
    """GWP-total A1-A3 of one layer, kg CO2e per m² of wall, with its evidence."""
    today = today or date.today().isoformat()
    c = _load(db_path)
    out: dict[str, Any] = {"variant_id": variant_id or "", "thickness_mm": thickness_mm, "kgco2e_m2": None,
                           "status": "CANNOT VERIFY", "method": "", "epd_reference": "", "source_url": "", "notes": []}
    if not variant_id:
        out["notes"].append("no catalogue product linked to this layer")
        return out
    if variant_id not in c["variants"]:
        out["notes"].append("product not in catalogue v3.1")
        return out
    product_id, var_t = c["variants"][variant_id]
    t = float(thickness_mm) if thickness_mm else (float(var_t) if var_t else None)
    vrows = c["by_var"].get(variant_id, [])
    prows = c["by_prod"].get(product_id, [])
    pick = None
    for rows, test, how in ((vrows, lambda r: r["value_basis"] == "EPD_DECLARED_ORIGINAL_UNIT" and _is_m2(r["declared_unit"]), "m2"),
                            (vrows, lambda r: r["value_basis"] == "EPD_DECLARED_ORIGINAL_UNIT" and _is_m3(r["declared_unit"]), "m3"),
                            (prows, lambda r: r["value_basis"] == "EPD_DECLARED_ORIGINAL_UNIT" and _is_m3(r["declared_unit"]), "m3"),
                            (vrows, lambda r: r["value_basis"] == "DERIVED_PER_M2", "m2derived")):
        for r in rows:
            if test(r):
                pick = (r, how)
                break
        if pick:
            break
    if not pick:
        out["notes"].append("no EPD value usable per m² (needs density or thickness that is not stated)" if (vrows or prows)
                            else "no EPD linked to this product")
        return out
    r, how = pick
    st, notes = _status(r, today)
    value = float(r["value"])
    if how == "m3":
        flags = _plausibility(value, c["density"].get(product_id))
        if flags:
            notes.extend(flags)
            st = "PRELIMINARY"
    if how == "m3":
        if not t:
            out["notes"].append("layer thickness unknown")
            return out
        kg = value * t / 1000.0
        method = f"{value:g} kg CO2e/m³ × {t:g} mm"
    else:
        kg = value
        method = f"{value:g} kg CO2e/m² at {var_t:g} mm" if var_t else f"{value:g} kg CO2e/m²"
        if how == "m2derived":
            method += " (dataset conversion per m²)"
        if t and var_t and abs(t - float(var_t)) > 0.5:
            kg = value * t / float(var_t)
            method += f" × {t:g}/{var_t:g} mm"
            notes.append("scaled to the layer thickness")
            st = "PRELIMINARY"
    out.update(kgco2e_m2=round(kg, 3), status=st, method=method, epd_reference=r.get("epd_reference") or "",
               source_url=c["srcurl"].get(r.get("source_id"), "") or "", record_id=r["env_record_id"],
               epd_valid_until=r.get("epd_valid_until") or "", product_name=c["names"].get(variant_id, ""),
               dataset_note=r.get("derivation_note") or "")
    out["notes"].extend(notes)
    return out


def layers_carbon(db_path: str, layers: list[dict], today: Optional[str] = None) -> dict:
    """layers: [{"variant_id": ..., "thickness_mm": ..., "label": ...}] -> wall result."""
    res = []
    for i, l in enumerate(layers):
        lc = layer_carbon(db_path, l.get("variant_id"), l.get("thickness_mm"), today)
        lc["label"] = l.get("label") or lc.get("product_name") or f"Layer {i + 1}"
        lc["layer_index"] = l.get("layer_index", i + 1)
        res.append(lc)
    covered = [x for x in res if x["kgco2e_m2"] is not None]
    n, k = len(res), len(covered)
    total = round(sum(x["kgco2e_m2"] for x in covered), 2) if covered else None
    if n and k == n:
        status = min((x["status"] for x in covered), key=lambda s: _RANK.get(s, 0))
        wall = total
    else:
        status, wall = "CANNOT VERIFY", None
    return {"indicator": "GWP-total", "module": "A1-A3", "unit": "kg CO2e/m²", "kgco2e_m2": wall, "status": status,
            "covered_layers": k, "total_layers": n, "covered_sum_kgco2e_m2": total, "layers": res,
            "rule": "Sum of layer EPD values (A1-A3). A wall total is given only when every layer has an EPD value. "
                    "GWP-total includes biogenic carbon, so timber and cork layers can be negative."}


def assembly_carbon(db_path: str, assembly_id: str, today: Optional[str] = None) -> Optional[dict]:
    con = _con(db_path)
    try:
        a = con.execute("SELECT assembly_id, assembly_name FROM assemblies WHERE assembly_id=?", (assembly_id,)).fetchone()
        if not a:
            return None
        ls = con.execute("SELECT layer_index, variant_id, material_description, thickness_mm FROM assembly_layers "
                         "WHERE assembly_id=? ORDER BY layer_index", (assembly_id,)).fetchall()
    finally:
        con.close()
    out = layers_carbon(db_path, [{"variant_id": l["variant_id"], "thickness_mm": l["thickness_mm"],
                                   "label": l["material_description"], "layer_index": l["layer_index"]} for l in ls], today)
    out["assembly_id"], out["assembly_name"] = a["assembly_id"], a["assembly_name"]
    return out


def coverage_table(db_path: str, today: Optional[str] = None) -> list[dict]:
    """One row per catalogue assembly: class, layers covered, carbon, status (for the companion)."""
    con = _con(db_path)
    try:
        asm = con.execute("SELECT assembly_id, assembly_class, assembly_name, total_thickness_mm FROM assemblies").fetchall()
        lay: dict[str, list] = {}
        for l in con.execute("SELECT assembly_id, layer_index, variant_id, material_description, thickness_mm "
                             "FROM assembly_layers ORDER BY assembly_id, layer_index"):
            lay.setdefault(l["assembly_id"], []).append({"variant_id": l["variant_id"], "thickness_mm": l["thickness_mm"],
                                                         "label": l["material_description"], "layer_index": l["layer_index"]})
    finally:
        con.close()
    rows = []
    for a in asm:
        r = layers_carbon(db_path, lay.get(a["assembly_id"], []), today)
        rows.append({"assembly_id": a["assembly_id"], "assembly_class": a["assembly_class"], "assembly_name": a["assembly_name"],
                     "total_thickness_mm": a["total_thickness_mm"], "layers": r["total_layers"], "covered": r["covered_layers"],
                     "gwp_a1a3_kgco2e_m2": r["kgco2e_m2"], "status": r["status"]})
    return rows


def insulations_with_epd(db_path: str, today: Optional[str] = None) -> list[dict]:
    """Catalogue insulation products (λ ≤ 0.065 W/(m·K)) whose EPD is declared per m³, so the carbon of any
    thickness is value × thickness. For the Live Design Explorer's catalogue chips. One row per EPD + λ."""
    today = today or date.today().isoformat()
    con = _con(db_path)
    try:
        rows = con.execute(
            "SELECT p.product_id, p.product_name, m.manufacturer_name, mf.family_name, e.value, e.declared_unit, "
            "e.verification_status, e.epd_reference, e.epd_valid_until, e.source_id, s.source_url, e.derivation_note, "
            "(SELECT t.numeric_value FROM technical_properties t WHERE t.product_id = p.product_id AND "
            "  t.property_name = 'thermal_conductivity' AND t.numeric_value IS NOT NULL ORDER BY t.property_record_id LIMIT 1) AS lam, "
            "(SELECT t.evidence_class FROM technical_properties t WHERE t.product_id = p.product_id AND "
            "  t.property_name = 'thermal_conductivity' AND t.numeric_value IS NOT NULL ORDER BY t.property_record_id LIMIT 1) AS lam_ev "
            "FROM environmental_properties e JOIN products p USING(product_id) "
            "LEFT JOIN manufacturers m ON m.manufacturer_id = p.manufacturer_id "
            "LEFT JOIN material_families mf ON mf.material_family_id = p.material_family_id "
            "LEFT JOIN sources s ON s.source_id = e.source_id "
            "WHERE e.indicator = 'GWP-total' AND e.module = 'A1-A3' AND e.value_basis = 'EPD_DECLARED_ORIGINAL_UNIT' "
            "AND e.value IS NOT NULL ORDER BY p.product_name").fetchall()
    finally:
        con.close()
    out, seen = [], set()
    for r in rows:
        if not _is_m3(r["declared_unit"]) or r["lam"] is None or not (0 < float(r["lam"]) <= 0.065):
            continue
        if r["product_id"] in seen:
            continue
        seen.add(r["product_id"])
        st, notes = _status(dict(r), today)
        flags = _plausibility(float(r["value"]), _load(db_path)["density"].get(r["product_id"]))
        if flags:
            notes, st = notes + flags, "PRELIMINARY"
        out.append({"product_id": r["product_id"], "product_name": r["product_name"], "manufacturer": r["manufacturer_name"] or "",
                    "family": r["family_name"] or "", "lambda_W_mK": float(r["lam"]), "lambda_evidence": r["lam_ev"] or "",
                    "gwp_a1a3_kgco2e_m3": float(r["value"]), "status": st, "notes": notes,
                    "epd_reference": r["epd_reference"] or "", "epd_valid_until": r["epd_valid_until"] or "",
                    "source_url": r["source_url"] or "", "dataset_note": r["derivation_note"] or ""})
    return out
