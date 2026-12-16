"""Build the Yoshino Gypsum partition-system dataset for SpecSynth AI v3.

Source: Yoshino Gypsum, "Yoshino Fire & Sound Partition Systems" (吉野耐火遮音システム),
Catalabo catalogue 434550000 (revision announced 2026-04-14), read on 2026-11-28:
  p.3  Sound systems lineup (遮音システム ラインナップ・用途)
  p.4  Fire systems lineup (耐火システム ラインナップ・用途)
  p.5  Board abbreviations and board make-up per series (面材の略記号 / 面材構成)
Cross-check: Tiger Board catalogue 434540000, pp.31-32 (layer drawings, insulation spec).

Values are transcribed by hand from page images. Each row keeps its catalogue page.

v1.1 (2026-12-14): + the exterior-wall catalogue "Tiger EX Progre / Tiger EX Hyper" (外壁下地用耐力面材), transcribed in
tiger_ex_exterior.py: 2 sheathing boards, 7 bearing-wall ratings, 132 certified exterior-wall systems. They go into new
keys (exterior_source, exterior_boards, bearing_walls, exterior_wall_systems), extra rows in yoshino_boards.csv and a new
yoshino_exterior_wall_systems.csv. Every partition system gets a new field "application" (interior partition), so a
tool can tell interior from exterior products. The existing 46 systems and 6 boards are not changed otherwise.
Run:  python -I build_yoshino_dataset.py   (writes JSON + CSV next to this file, then validates)
"""
import csv, json, pathlib, sys

OUT = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(OUT))
import tiger_ex_exterior as tex  # exterior catalogue (v1.1)

SOURCE = {
    "publisher": "Yoshino Gypsum Co., Ltd. (吉野石膏株式会社)",
    "catalogue": "Yoshino Fire & Sound Partition Systems (吉野耐火遮音システム)",
    "catalabo_id": "434550000",
    "catalabo_url": "https://www.catalabo.org/iportal/cv.do?c=434550000&v=CATALABO",
    "catalogue_revision_notice": "2026-04-14",
    "cross_check": "Tiger Board catalogue, Catalabo 434540000, pp.31-32",
    "transcribed": "2026-11-28",
    "method": "Manual transcription from catalogue page images (not an official Yoshino data feed)",
}

# ---- boards (p.5) -------------------------------------------------------------
# code: (name_ja, name_en, general_ja, general_en, jis, [(thickness, weight_kg_m2, noncombustible_no)])
BOARDS = {
    "TB":     ("タイガーボード", "Tiger Board", "せっこうボード", "gypsum board", "GB-R",
               [(9.5, 6.6, "QM-9828"), (12.5, 8.5, "NM-8619")]),
    "TBZ":    ("タイガーボード・タイプZ", "Tiger Board Type Z", "強化せっこうボード", "fire-resistant (reinforced) gypsum board", "GB-F",
               [(12.5, 9.8, "NM-8615"), (15, 11.7, "NM-8615"), (21, 16.4, "NM-8615")]),
    "TBZ-WR": ("タイガーボード・タイプZ-WR", "Tiger Board Type Z-WR", "強化せっこうボード", "fire-resistant gypsum board, water-resistant", "GB-F",
               [(12.5, 9.8, "NM-1498"), (15, 11.7, "NM-1498"), (21, 16.4, "NM-1498")]),
    "TSH":    ("タイガースーパーハード", "Tiger Super Hard", "普通硬質せっこうボード", "hard gypsum board", "GB-R-H",
               [(9.5, 11.6, "NM-9645")]),
    "THHC":   ("タイガーハイパーハードC", "Tiger Hyper Hard C", "普通硬質せっこうボード", "hard gypsum board", "GB-R-H",
               [(9.5, 9.7, "NM-1908")]),
    "TGR":    ("タイガーグラスロック", "Tiger Glass Rock", "—", "glass-mat gypsum board", None,
               [(8, 6.7, "NM-2286")]),
}

INSULATION = {
    "GW24": "Glass wool 24 kg/m³, 50 mm",
    "GW32": "Glass wool 32 kg/m³, 50 mm",
    "ACLEAR": "Aclear stud-core roll 14 kg/m³, 50 mm",
    None: "None",
}
STUDS = {"stag": "staggered (千鳥)", "shared": "shared (共通)", "shared_x2": "shared ×2 rows", "shared_x3": "shared ×3 rows",
         "shared_x4": "shared ×4 rows", "one_side": "one-sided (片側)", "both": "both sides (両側)", None: "not stated"}

USES = {
    "apt_hotel": ("集合住宅・ホテル", ["apartment", "hotel"]),
    "hotel_dorm": ("ホテル・寮・学校・病院", ["hotel", "dormitory", "school", "hospital"]),
    "studio": ("映画館・音楽スタジオ・機械室", ["cinema", "music studio", "plant room"]),
    "shaft": ("階段室・エレベーターシャフト・パイプスペース", ["stairwell", "lift shaft", "pipe space"]),
    "general": ("学校・事務所・病院・工場・倉庫", ["school", "office", "hospital", "factory", "warehouse"]),
    "factory": ("工場、倉庫", ["factory", "warehouse"]),
    "pipe": ("パイプスペース", ["pipe space"]),
}

# Variant suffix -> (ja, en, flags)
VARIANTS = {
    "":       ("", "", {}),
    "AC":     ("アクリア仕様", "Aclear spec", {}),
    "S":      ("-S(生活音対策)仕様", "-S living-noise spec (Sound Cut damping sheet)", {"damping_sheet": True}),
    "MS":     ("目透かし仕様", "reveal-joint spec", {"reveal_joint": True}),
    "B":      ("敷目板タイプ", "batten-board type", {"batten_board": True}),
    "B-AC":   ("敷目板タイプ アクリア仕様", "batten-board type, Aclear spec", {"batten_board": True}),
    "B-S":    ("敷目板タイプ-S(生活音対策)仕様", "batten-board type, -S living-noise spec", {"batten_board": True, "damping_sheet": True}),
    "B-MS":   ("敷目板タイプ 目透かし仕様", "batten-board type, reveal-joint spec", {"batten_board": True, "reveal_joint": True}),
}

# ---- sound systems (p.3), 1-hour fire-resistive + sound -------------------------
# (id, name_ja, name_en, variant, tld, ins, studs, thk, kg, fire_cert, sound_cert, page)
A2000 = dict(series="A-2000-WI / Super Wall A", face=("TSH", 9.5), base=("TBZ", 21), alt_base="TBZ-WR", use="apt_hotel")
S12 = dict(series="S12", face=("TBZ", 12.5), base=("TBZ", 12.5), alt_base="TBZ-WR", alt_face="TBZ-WR", use="hotel_dorm")
HWZ = dict(series="Hyper Wall Z", face=("THHC", 9.5), base=("TBZ", 12.5), alt_base="TBZ-WR", use="hotel_dorm")
DRM = dict(series="Tiger Dreamy", face=("TSH", 9.5), base=("TBZ", 21), alt_base="TBZ-WR", use="studio")

SOUND = [
    (A2000, "A2000-WI",        "A-2000・WI", "A-2000-WI", "",     56, "GW24",   "stag",   136, 62, "0473-1(2)", "0260", 7),
    (A2000, "A2000-WI-AC",     "A-2000・WI", "A-2000-WI", "AC",   56, "ACLEAR", "stag",   136, 62, "0473-1(2)", "0260", 7),
    (A2000, "A2000-WI-S",      "A-2000・WI", "A-2000-WI", "S",    57, "GW24",   "stag",   137, 63, "0473-1(2)", "0260", 8),
    (A2000, "A2000-WI-MS",     "A-2000・WI", "A-2000-WI", "MS",   56, "GW24",   "stag",   136, 62, "0473-1(2)", "0260", 8),
    (A2000, "A2000-WI-B",      "A-2000・WI", "A-2000-WI", "B",    55, "GW24",   "shared", 151, 64, "0473-1(2)", "0260", 9),
    (A2000, "A2000-WI-B-AC",   "A-2000・WI", "A-2000-WI", "B-AC", 55, "ACLEAR", "shared", 151, 64, "0473-1(2)", "0260", 9),
    (A2000, "A2000-WI-B-S",    "A-2000・WI", "A-2000-WI", "B-S",  56, "GW24",   "shared", 152, 64, "0473-1(2)", "0260", 10),
    (A2000, "A2000-WI-B-MS",   "A-2000・WI", "A-2000-WI", "B-MS", 55, "GW24",   "shared", 151, 64, "0473-1(2)", "0260", 10),
    (A2000, "A2000-WI-60",     "A-2000・WI-60", "A-2000-WI-60", "",  61, "GW24", "stag",   161, 64, "0473-1(2)", "0260", 11),
    (A2000, "A2000-WI-B-60",   "A-2000・WI 敷目板タイプ-60", "A-2000-WI batten-board type -60", "", 60, "GW24", "shared", 186, 67, "0473-1(2)", "0261", 11),
    (A2000, "A2000-WII",       "A-2000・WII", "A-2000-WII", "",   61, "GW24",   "shared_x2", 200, 64, "0473-1(2)", "0261", 12),
    (A2000, "SWA-WII",         "スーパーウォールA・WII", "Super Wall A-WII", "", 54, None, "shared_x2", 200, 62, "0473-1(1)", "0261", 12),
    (A2000, "SWA-T",           "スーパーウォールA-T", "Super Wall A-T", "",  51, None,     "stag",   136, 61, "0473-1(1)", "0260", 13),

    (S12, "S12-WI",            "S12・WI", "S12-WI", "",     51, "GW24",   "stag",   125, 45, "0483(2)", "0173-1", 17),
    (S12, "S12-WI-AC",         "S12・WI", "S12-WI", "AC",   51, "ACLEAR", "stag",   125, 45, "0483(2)", "0173-1", 17),
    (S12, "S12-WI-S",          "S12・WI", "S12-WI", "S",    53, "GW24",   "stag",   126, 46, "0483(2)", "0173-1", 18),
    (S12, "S12-WI-MS",         "S12・WI", "S12-WI", "MS",   50, "GW24",   "stag",   125, 45, "0483(2)", "0185-1", 18),
    (S12, "S12-WI-B",          "S12・WI", "S12-WI", "B",    50, "GW24",   "shared", 140, 47, "0483(2)", "0173-1", 19),
    (S12, "S12-WI-B-AC",       "S12・WI", "S12-WI", "B-AC", 51, "ACLEAR", "shared", 140, 46, "0483(2)", "0173-1", 19),
    (S12, "S12-WI-B-S",        "S12・WI", "S12-WI", "B-S",  53, "GW24",   "shared", 141, 47, "0483(2)", "0173-1", 20),
    (S12, "S12-WI-B-MS",       "S12・WI", "S12-WI", "B-MS", 50, "GW24",   "shared", 140, 47, "0483(2)", "0185-1", 20),
    (S12, "S12-T",             "S12-T", "S12-T", "",        44, None,     "stag",   125, 44, "0483(1)", "0173-1", 21),

    (HWZ, "HWZ-WI",            "ハイパーウォールZ・WI", "Hyper Wall Z-WI", "",     52, "GW24",   "stag",   119, 45, "0473-1(2)", "0260", 23),
    (HWZ, "HWZ-WI-AC",         "ハイパーウォールZ・WI", "Hyper Wall Z-WI", "AC",   52, "ACLEAR", "stag",   119, 45, "0473-1(2)", "0260", 23),
    (HWZ, "HWZ-WI-S",          "ハイパーウォールZ・WI", "Hyper Wall Z-WI", "S",    54, "GW24",   "stag",   120, 46, "0473-1(2)", "0260", 24),
    (HWZ, "HWZ-WI-MS",         "ハイパーウォールZ・WI", "Hyper Wall Z-WI", "MS",   52, "GW24",   "stag",   119, 45, "0473-1(2)", "0260", 24),
    (HWZ, "HWZ-WI-B",          "ハイパーウォールZ・WI", "Hyper Wall Z-WI", "B",    52, "GW24",   "shared", 134, 47, "0473-1(2)", "0260", 25),
    (HWZ, "HWZ-WI-B-AC",       "ハイパーウォールZ・WI", "Hyper Wall Z-WI", "B-AC", 52, "ACLEAR", "shared", 134, 46, "0473-1(2)", "0260", 25),
    (HWZ, "HWZ-WI-B-S",        "ハイパーウォールZ・WI", "Hyper Wall Z-WI", "B-S",  53, "GW24",   "shared", 135, 47, "0473-1(2)", "0260", 26),
    (HWZ, "HWZ-WI-B-MS",       "ハイパーウォールZ・WI", "Hyper Wall Z-WI", "B-MS", 52, "GW24",   "shared", 134, 47, "0473-1(2)", "0260", 26),
    (HWZ, "HWZ-T",             "ハイパーウォールZ-T", "Hyper Wall Z-T", "",        44, None,     "stag",   119, 44, "0473-1(1)", "0260", 27),

    (DRM, "DREAMY-65",         "タイガードリーミィ・65", "Tiger Dreamy 65", "", 64, "GW32", "shared_x2", 271,   67,  "0473-1(2)", None, 31),
    (DRM, "DREAMY-75",         "タイガードリーミィ・75", "Tiger Dreamy 75", "", 76, "GW32", "shared_x3", 411.5, 101, "0473-1(2)", None, 31),
    (DRM, "DREAMY-80",         "タイガードリーミィ・80", "Tiger Dreamy 80", "", 80, "GW32", "shared_x4", 552,   136, "0473-1(2)", None, 32),
]

# ---- fire-only systems (p.4), 1-hour fire-resistive -------------------------------
# (id, name_ja, name_en, series, sides, face, base, thk, kg, fire_cert, page, use, reveal)
FIRE = [
    ("SWALL-ONE", "Sウォールワン", "S Wall One", "S Wall (one-sided)", "one_side", ("TBZ", 21), ("TBZ", 21), 107, 37, "0497", 33, "shaft", False),
    ("SWALL-90",  "Sウォール-90", "S Wall-90",   "S Wall (one-sided)", "one_side", ("TBZ", 21), ("TBZ", 21), 132, 37, "0516", 35, "shaft", False),
    ("S12-F",     "S12", "S12 (fire only)", "S12", "both", ("TBZ", 12.5), ("TBZ", 12.5), 115, 43, "0483(1)", 38, "general", False),
    ("S12-F-MS",  "S12 目透かし仕様", "S12 (fire only), reveal-joint spec", "S12", "both", ("TBZ", 12.5), ("TBZ", 12.5), 115, 43, "0483(1)", 38, "general", True),
    ("HWZ-F",     "ハイパーウォールZ", "Hyper Wall Z (fire only)", "Hyper Wall Z", "both", ("THHC", 9.5), ("TBZ", 12.5), 109, 43, "0473-1(1)", 39, "general", False),
    ("HWZ-F-MS",  "ハイパーウォールZ 目透かし仕様", "Hyper Wall Z (fire only), reveal-joint spec", "Hyper Wall Z", "both", ("THHC", 9.5), ("TBZ", 12.5), 109, 43, "0473-1(1)", 39, "general", True),
    ("SWA-F",     "スーパーウォールA", "Super Wall A (fire only)", "Super Wall A", "both", ("TSH", 9.5), ("TBZ", 21), 126, 60, "0473-1(1)", 40, "general", False),
    ("SWA-F-MS",  "スーパーウォールA 目透かし仕様", "Super Wall A (fire only), reveal-joint spec", "Super Wall A", "both", ("TSH", 9.5), ("TBZ", 21), 126, 60, "0473-1(1)", 40, "general", True),
    ("B15-F",     "B15", "B15", "B15", "both", ("TBZ", 15), ("TBZ", 15), 125, 51, "0483(1)", 41, "general", False),
    ("B15-F-MS",  "B15 目透かし仕様", "B15, reveal-joint spec", "B15", "both", ("TBZ", 15), ("TBZ", 15), 125, 51, "0483(1)", 41, "general", True),
    ("GR-1",      "GR-1", "GR-1", "GR", "both", ("TGR", 8), ("TBZ", 12.5), 106, 37, "0509(1)", 42, "factory", False),
    ("A60",       "A60", "A60 (21 TBZ × 3, no studs)", "A60", None, ("TBZ", 21), ("TBZ", 21), 63, 50, "0258-1", 42, "pipe", False),
]

TLD_CONCRETE = [(45, 120), (50, 180), (55, 260), (60, 500), (65, 900), (75, 3000), (80, 5000)]  # p.3


def board_weight(code, t):
    for th, kg, _ in BOARDS[code][5]:
        if th == t:
            return kg
    return None


def board_cert(code, t):
    for th, _, no in BOARDS[code][5]:
        if th == t:
            return no
    return None


def concrete_equiv(tld):
    best = None
    for k, v in TLD_CONCRETE:
        if tld is not None and tld >= k:
            best = v
    return best


def layer(code, t, role):
    return {"role": role, "board": code, "thickness_mm": t, "name_en": BOARDS[code][1],
            "noncombustible_cert": board_cert(code, t), "weight_kg_m2": board_weight(code, t)}


systems = []
for base, sid, nja, nen, var, tld, ins, studs, thk, kg, fcert, scert, page in SOUND:
    vja, ven, flags = VARIANTS[var]
    face, bs = base["face"], base["base"]
    systems.append({
        "id": sid,
        "family": "fire+sound",
        "series": base["series"],
        "name_ja": (nja + " " + vja).strip(),
        "name_en": (nen + (", " + ven if ven else "")).strip(),
        "sides": "both",
        "layers_each_side": [layer(*face, "face"), layer(*bs, "base")],
        "alt_base_board": base.get("alt_base"),
        "cavity_insulation": INSULATION[ins],
        "studs": STUDS[studs],
        "damping_sheet": flags.get("damping_sheet", False),
        "reveal_joint": flags.get("reveal_joint", False),
        "batten_board": flags.get("batten_board", False),
        "tld": tld,
        "field_d_estimate": tld - 10,
        "concrete_equiv_mm": concrete_equiv(tld),
        "min_thickness_mm": thk,
        "weight_kg_m2_approx": kg,
        "fire_rating": "1 h fire-resistive partition (非耐力壁)",
        "fire_cert": "FP060NP-" + fcert,
        "sound_cert": ("SOI-" + scert) if scert else None,
        "uses_ja": USES[base["use"]][0],
        "uses_en": USES[base["use"]][1],
        "catalogue_page": page,
        "lineup_page": 3,
        "notes": "Inner layers of Tiger Dreamy (multi-row studs) not transcribed." if base is DRM else None,
    })

for sid, nja, nen, series, sides, face, bs, thk, kg, fcert, page, use, reveal in FIRE:
    layers = [layer(*face, "face"), layer(*bs, "base")]
    if sid == "A60":
        layers = [layer("TBZ", 21, "layer"), layer("TBZ", 21, "layer"), layer("TBZ", 21, "layer")]
    systems.append({
        "id": sid,
        "family": "fire",
        "series": series,
        "name_ja": nja,
        "name_en": nen,
        "sides": {"one_side": "one-sided (boards on one side only)", "both": "both", None: "solid board wall"}[sides],
        "layers_each_side": layers,
        "alt_base_board": "TBZ-WR" if face[0] in ("TBZ", "TSH", "THHC") else None,
        "cavity_insulation": None,
        "studs": STUDS[sides] if sides else "none",
        "damping_sheet": False,
        "reveal_joint": reveal,
        "batten_board": False,
        "tld": None,
        "field_d_estimate": None,
        "concrete_equiv_mm": None,
        "min_thickness_mm": thk,
        "weight_kg_m2_approx": kg,
        "fire_rating": "1 h fire-resistive partition (非耐力壁)",
        "fire_cert": "FP060NP-" + fcert,
        "sound_cert": None,
        "uses_ja": USES[use][0],
        "uses_en": USES[use][1],
        "catalogue_page": page,
        "lineup_page": 4,
        "notes": "Sound performance not rated in the fire-only lineup." + (" Board code 'TBZ×2' read as two 21 mm TBZ layers on one side." if sides == "one_side" else ""),
    })

boards_out = [{"code": k, "name_ja": v[0], "name_en": v[1], "type_ja": v[2], "type_en": v[3], "jis": v[4],
               "sizes": [{"thickness_mm": t, "weight_kg_m2": kg, "noncombustible_cert": no} for t, kg, no in v[5]]}
              for k, v in BOARDS.items()]

# v1.1: every partition system says what it is for (Yoshino Fire & Sound Partition Systems = interior partitions)
for s in systems:
    s["application"] = "interior partition"
    s["use"] = "interior"

RATING_EN = {"fire_protection": "防火構造 (fire-protection structure, exterior wall; certificate PC030BE)",
             "quasi_fireproof_45": "45分準耐火構造 (45-min quasi-fire-resistant structure, exterior wall; certificate QF045BE)"}
METHOD_EN = {"cavity": "cavity insulation between studs (充てん断熱工法)",
             "cavity+external": "cavity + external insulation (付加断熱工法)"}
ex_names = {b["code"]: b["name_en"] for b in tex.EX_BOARDS}
exterior_systems = []
for x in tex.EX_SYSTEMS:
    exterior_systems.append({
        **x,
        "name_en": f"{ex_names[x['board']]} exterior wall, {x['finish_en']} ({x['id']})",
        "application": "exterior wall, timber frame (木造軸組外壁)", "use": "exterior",
        "rating_en": RATING_EN[x["rating"]], "insulation_method_en": METHOD_EN[x["insulation_method"]],
        "total_thickness_mm": None, "u_value_W_m2K": None,
        "evidence": f"{tex.SOURCE_EX['catalogue_id']} p.{x['detail_page']} ({x['detail_half']}), lineup PDF p.{x['lineup_pdf_page']}",
    })

dataset = {
    "schema": "specsynth.yoshino.partition_systems/1.1",
    "source": SOURCE,
    "field_d_rule": "Field D estimated as TLD - 10 (Yoshino's rule of thumb); confirm on site.",
    "tld_concrete_equivalence": [{"tld": k, "concrete_mm": v} for k, v in TLD_CONCRETE],
    "boards": boards_out,
    "systems": systems,
    # v1.1: exterior-wall catalogue (Tiger EX). Kept apart from "boards" / "systems" so the ver4 page (embed_in_ver4.py)
    # and the section drawings, which are made for interior partitions, stay as they were.
    "exterior_source": tex.SOURCE_EX,
    "exterior_boards": tex.EX_BOARDS,
    "bearing_walls": tex.BEARING_WALLS,
    "exterior_wall_systems": exterior_systems,
}

# ---- validation ------------------------------------------------------------------
errors, warnings = [], []
ids = [s["id"] for s in systems]
if len(ids) != len(set(ids)):
    errors.append("duplicate ids")
for s in systems:
    for L in s["layers_each_side"]:
        if L["weight_kg_m2"] is None:
            errors.append(f"{s['id']}: board {L['board']} {L['thickness_mm']} mm not in board table")
    if s["family"] == "fire+sound":
        if not (40 <= s["tld"] <= 80):
            errors.append(f"{s['id']}: TLD {s['tld']} out of range")
        if s["sound_cert"] is None and s["series"] != "Tiger Dreamy":
            errors.append(f"{s['id']}: missing sound cert")
        if s["series"] != "Tiger Dreamy":
            board_kg = 2 * sum(L["weight_kg_m2"] for L in s["layers_each_side"])
            rest = s["weight_kg_m2_approx"] - board_kg
            if not (2 <= rest <= 12):
                warnings.append(f"{s['id']}: weight {s['weight_kg_m2_approx']} vs boards {board_kg:.1f} (studs+insulation {rest:.1f})")
            boards_mm = 2 * sum(L["thickness_mm"] for L in s["layers_each_side"])
            cavity = s["min_thickness_mm"] - boards_mm
            if not (40 <= cavity <= 140):
                warnings.append(f"{s['id']}: implied cavity {cavity} mm")
            s["implied_cavity_mm"] = round(cavity, 1)
    if not s["fire_cert"].startswith("FP060NP-"):
        errors.append(f"{s['id']}: bad fire cert")

# v1.1 checks: exterior catalogue
ex_ids = [x["id"] for x in exterior_systems]
if len(ex_ids) != len(set(ex_ids)):
    errors.append("duplicate exterior system ids")
for b in tex.EX_BOARDS:
    r_calc = b["thickness_mm"] / 1000 / b["lambda_W_mK"]          # R = d / λ
    if abs(r_calc - b["thermal_resistance_m2K_W"]) / b["thermal_resistance_m2K_W"] > 0.05:
        errors.append(f"{b['code']}: R {b['thermal_resistance_m2K_W']} vs d/λ {r_calc:.4f} (more than 5 % apart)")
    if not (0.1 <= b["lambda_W_mK"] <= 0.4):
        errors.append(f"{b['code']}: λ {b['lambda_W_mK']} outside gypsum-board range 0.1-0.4 W/mK")
for w in tex.BEARING_WALLS:
    if w["board"] not in ex_names or not (1.0 <= w["wall_multiplier"] <= 5.0) or not w["cert"].startswith("FRM-"):
        errors.append(f"bearing wall {w}: bad board / multiplier / cert")
for x in exterior_systems:
    prefix = {"fire_protection": "PC030BE-", "quasi_fireproof_45": "QF045BE-"}[x["rating"]]
    if not x["certificates"]:
        errors.append(f"{x['id']}: no certificate")
    for c in x["certificates"]:
        if not c.startswith(prefix):
            errors.append(f"{x['id']}: certificate {c} does not match rating {x['rating']}")
    if not (20 <= x["detail_page"] <= 110):
        errors.append(f"{x['id']}: detail page {x['detail_page']} out of the catalogue's system pages")
    if x["board"] == "TEXP" and x["detail_page"] > 50 or x["board"] == "TEXH" and x["detail_page"] < 64:
        errors.append(f"{x['id']}: page {x['detail_page']} is in the other board's section")

(OUT / "yoshino_partition_systems.json").write_text(json.dumps(dataset, ensure_ascii=False, indent=2), encoding="utf-8")

cols = ["id", "family", "series", "name_en", "name_ja", "sides", "face_board", "base_board", "alt_base_board",
        "cavity_insulation", "studs", "damping_sheet", "reveal_joint", "batten_board", "tld", "field_d_estimate",
        "concrete_equiv_mm", "min_thickness_mm", "implied_cavity_mm", "weight_kg_m2_approx", "fire_cert", "sound_cert",
        "uses_en", "uses_ja", "catalogue_page", "lineup_page", "notes", "application"]
with open(OUT / "yoshino_partition_systems.csv", "w", newline="", encoding="utf-8-sig") as f:
    w = csv.DictWriter(f, fieldnames=cols)
    w.writeheader()
    for s in systems:
        row = {c: s.get(c) for c in cols}
        ls = s["layers_each_side"]
        row["face_board"] = f"{ls[0]['thickness_mm']} {ls[0]['board']}"
        row["base_board"] = f"{ls[1]['thickness_mm']} {ls[1]['board']}" if len(ls) > 1 else ""
        row["uses_en"] = "; ".join(s["uses_en"])
        w.writerow(row)

with open(OUT / "yoshino_boards.csv", "w", newline="", encoding="utf-8-sig") as f:
    w = csv.writer(f)
    # v1.1: columns added at the end; the 11 interior board rows keep their values (new columns blank / "interior")
    w.writerow(["code", "name_en", "name_ja", "type_en", "jis", "thickness_mm", "weight_kg_m2", "noncombustible_cert",
                "use", "lambda_W_mK", "thermal_resistance_m2K_W", "weight_kg_per_sheet", "fire_material_cert", "source", "page"])
    for b in boards_out:
        for z in b["sizes"]:
            w.writerow([b["code"], b["name_en"], b["name_ja"], b["type_en"], b["jis"], z["thickness_mm"], z["weight_kg_m2"], z["noncombustible_cert"],
                        "interior", "", "", "", "", SOURCE["catalabo_id"], 5])
    for b in tex.EX_BOARDS:
        w.writerow([b["code"], b["name_en"], b["name_ja"], b["material_en"], b["jis"] or "", b["thickness_mm"], "", "",
                    b["use"], b["lambda_W_mK"], b["thermal_resistance_m2K_W"], b["weight_kg_per_sheet"], b["fire_material_cert"],
                    tex.SOURCE_EX["catalogue_id"], b["page"]])

ex_cols = ["id", "board", "use", "application", "rating", "rating_en", "insulation_method", "finish_en", "finish_ja", "cladding_ja",
           "laying", "insulation_en", "interior_lining_en", "certificates", "total_thickness_mm", "u_value_W_m2K",
           "detail_page", "detail_half", "lineup_pdf_page", "evidence", "spec_ja"]
with open(OUT / "yoshino_exterior_wall_systems.csv", "w", newline="", encoding="utf-8-sig") as f:
    w = csv.DictWriter(f, fieldnames=ex_cols)
    w.writeheader()
    for x in exterior_systems:
        row = {c: x.get(c) for c in ex_cols}
        row["insulation_en"] = "; ".join(x["insulation_en"])
        row["certificates"] = "; ".join(x["certificates"])
        w.writerow(row)

fam = {}
for s in systems:
    fam[s["family"]] = fam.get(s["family"], 0) + 1
print(f"systems: {len(systems)} {fam} | boards: {len(boards_out)} ({sum(len(b['sizes']) for b in boards_out)} sizes)")
print(f"exterior (Tiger EX): boards {len(tex.EX_BOARDS)} | bearing walls {len(tex.BEARING_WALLS)} | exterior wall systems {len(exterior_systems)}")
for wmsg in warnings:
    print("WARN", wmsg)
for e in errors:
    print("ERROR", e)
sys.exit(1 if errors else 0)
