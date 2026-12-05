"""Embed the Yoshino dataset into the SpecSynth.AI.ver4 page (between /*YOSHINO-START*/ and /*YOSHINO-END*/).

Run after build_yoshino_dataset.py whenever the dataset changes:
    python -I embed_in_ver4.py
"""
import json, pathlib, re

HERE = pathlib.Path(__file__).resolve().parent
PAGE = HERE.parents[1] / "SpecSynthAI.ver4" / "SpecSynthAI_ver4.html"
data = json.loads((HERE / "yoshino_partition_systems.json").read_text(encoding="utf-8"))

def stud_key(s):
    s = s or "none"
    if s.startswith("staggered"): return ["stag", 1]
    if s.startswith("one-sided"): return ["one", 1]
    if s.startswith("both sides") or s.startswith("shared (共通)"): return ["common", 1]
    m = re.match(r"shared ×(\d) rows", s)
    if m: return ["common", int(m.group(1))]
    return ["none", 0]

systems = []
for s in data["systems"]:
    kind, rows = stud_key(s["studs"])
    systems.append({
        "id": s["id"], "fam": s["family"], "series": s["series"], "en": s["name_en"], "ja": s["name_ja"],
        "sides": s["sides"], "layers": [[L["board"], L["thickness_mm"], L["role"]] for L in s["layers_each_side"]],
        "altBase": s.get("alt_base_board"), "ins": s["cavity_insulation"], "studs": s["studs"],
        "studKind": kind, "studRows": rows,
        "damp": s["damping_sheet"], "ms": s["reveal_joint"], "bat": s["batten_board"],
        "tld": s["tld"], "fieldD": s["field_d_estimate"], "conc": s["concrete_equiv_mm"],
        "thk": s["min_thickness_mm"], "kg": s["weight_kg_m2_approx"], "cav": s.get("implied_cavity_mm"),
        "fireRating": s["fire_rating"], "fire": s["fire_cert"], "sound": s["sound_cert"],
        "usesJa": s["uses_ja"], "uses": s["uses_en"], "pg": s["catalogue_page"], "lineupPg": s["lineup_page"],
        "notes": s.get("notes"),
    })
boards = [{"code": b["code"], "en": b["name_en"], "ja": b["name_ja"], "type": b["type_en"], "jis": b["jis"],
           "sizes": [[z["thickness_mm"], z["weight_kg_m2"], z["noncombustible_cert"]] for z in b["sizes"]]}
          for b in data["boards"]]
payload = json.dumps({"source": data["source"], "fieldDRule": data["field_d_rule"],
                      "boards": boards, "systems": systems}, ensure_ascii=False, separators=(",", ":"))

html = PAGE.read_text(encoding="utf-8")
new, n = re.subn(r"/\*YOSHINO-START\*/.*?/\*YOSHINO-END\*/",
                 lambda m: "/*YOSHINO-START*/" + payload + "/*YOSHINO-END*/", html, flags=re.S)
if n != 1:
    raise SystemExit("marker not found exactly once in " + str(PAGE))
PAGE.write_text(new, encoding="utf-8")
print(f"embedded {len(systems)} systems, {len(boards)} boards ({len(payload)//1024} KB) into {PAGE.name}")
