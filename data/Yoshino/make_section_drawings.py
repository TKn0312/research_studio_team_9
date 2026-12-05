r"""Draw a horizontal section (plan detail) for every Yoshino partition system, from the transcribed dataset.

    python make_section_drawings.py

Reads  yoshino_partition_systems.json (the 46 systems digitised for SpecSynth.AI.ver4; not changed here).
Writes section_drawings\<id>.svg (one per system), section_drawings\index.json and section_drawings\index.html.

These are SpecSynth's own drawings made from the data. They are NOT copies of Yoshino's catalogue drawings
(the catalogue PDF does not allow copying content). Each drawing names the catalogue page to check against.

What is drawn to scale (across the wall thickness, mm):
  board layers on each side, the cavity (minimum wall thickness minus boards), insulation thickness when the
  dataset states it (e.g. "50 mm"), and the overall minimum wall thickness.
What is schematic (not in the dataset, so not invented):
  stud size, stud spacing, the length along the wall, batten-board strips, reveal-joint and damping-sheet symbols.
Checks (PASS / FAIL / CANNOT VERIFY): boards x sides + cavity = minimum wall thickness; and each drawing's
catalogue wall ID (ACT_V15_YG_...) exists in the SpecSynth catalogue with the same total thickness.

PNG copies (for the ver2 Workflow pane in Revit, which cannot show SVG) are made when PyMuPDF is installed, e.g.
    AppData\Local\Python\bin\python.exe make_section_drawings.py
"""
import json, os, re, html
from pathlib import Path

HERE = Path(__file__).resolve().parent
OUT = HERE / "section_drawings"

# Brand (dark only)
BG, BLUE, TEAL, RED, MUTED, TEXT = "#0A0A0B", "#4361EE", "#2EC4B6", "#FF5A6E", "#8892B0", "#E6E8F0"
BOARD_FILL = {"face": "#2A3358", "base": "#1B2140", "layer": "#1B2140"}
STUD = "#C9CEDF"
MONO = "'IBM Plex Mono', ui-monospace, monospace"
SANS = "Inter, 'Space Grotesk', system-ui, sans-serif"

W = 980                # svg width (px)
X0, LEN = 70, 600      # wall start x and drawn length (schematic)


def e(s):
    return html.escape(str(s), quote=True)


def board_label(layer):
    return f"{layer['board']} {layer['thickness_mm']:g}"


def insulation_mm(text):
    if not text or text.strip().lower() == "none":
        return None
    m = re.search(r"(\d+(?:\.\d+)?)\s*mm", text)
    return float(m.group(1)) if m else None


def stud_rows(studs):
    s = (studs or "").lower()
    if s.startswith("none"):
        return "none", 0
    if s.startswith("staggered"):
        return "staggered", 2
    m = re.search(r"×\s*(\d+)\s*rows", s)
    if m:
        return "rows", int(m.group(1))
    return "single", 1


def c_stud(x, y, w, depth, flip=False):
    """C-shaped steel stud seen in plan: web along the wall thickness (depth), flanges along the wall."""
    f = 7  # flange length px (schematic)
    if flip:
        return (f'<path d="M{x+f},{y} L{x},{y} L{x},{y+depth} L{x+f},{y+depth}" fill="none" stroke="{STUD}" stroke-width="2"/>')
    return (f'<path d="M{x-f},{y} L{x},{y} L{x},{y+depth} L{x-f},{y+depth}" fill="none" stroke="{STUD}" stroke-width="2"/>')


def zigzag(x1, x2, y, h, color, step=34):
    pts, up, x = [], True, x1
    while x <= x2:
        pts.append(f"{x:.1f},{y + (0 if up else h):.1f}")
        up = not up
        x += step / 2
    return f'<polyline points="{" ".join(pts)}" fill="none" stroke="{color}" stroke-width="1.4" opacity="0.9"/>'


def draw(sys_):
    layers = sys_["layers_each_side"]
    sides = sys_["sides"]
    one_sided = sides.startswith("one-sided")
    solid = sides.startswith("solid")
    boards_mm = sum(l["thickness_mm"] for l in layers)
    n_sides = 1 if (one_sided or solid) else 2
    total = float(sys_["min_thickness_mm"])
    cavity = 0.0 if solid else round(total - boards_mm * n_sides, 1)
    if sys_.get("implied_cavity_mm") is not None and not solid:
        cavity_check = abs(sys_["implied_cavity_mm"] - cavity) < 0.05
    else:
        cavity_check = None
    check = "PASS" if (cavity >= 0 and cavity_check in (True, None)) else "FAIL"
    if solid:
        check = "PASS" if abs(boards_mm - total) < 0.05 else "FAIL"

    scale = min(2.6, 430.0 / total)            # px per mm across the thickness
    top = 150
    y = top
    parts, notes = [], []

    def hline_label(yc, txt, color=MUTED):
        parts.append(f'<line x1="{X0+LEN+8}" y1="{yc:.1f}" x2="{X0+LEN+40}" y2="{yc:.1f}" stroke="{color}" stroke-width="0.8"/>'
                     f'<text x="{X0+LEN+46}" y="{yc+4:.1f}" fill="{color}" font-family="{MONO}" font-size="11">{e(txt)}</text>')

    def board_rect(layer, y, role):
        h = layer["thickness_mm"] * scale
        parts.append(f'<rect x="{X0}" y="{y:.1f}" width="{LEN}" height="{h:.1f}" fill="{BOARD_FILL.get(role, BOARD_FILL["base"])}" '
                     f'stroke="{BLUE}" stroke-width="1"/>')
        hline_label(y + h / 2, f"{board_label(layer)} mm  {layer.get('name_en','')}")
        return h

    # Side A boards: face (room side) first, then base
    side_a = list(layers)
    if solid:
        for l in side_a:
            y += board_rect(l, y, "layer")
    else:
        for l in side_a:
            y += board_rect(l, y, l["role"])
        if sys_.get("damping_sheet"):
            yd = top + side_a[0]["thickness_mm"] * scale
            parts.append(f'<line x1="{X0}" y1="{yd:.1f}" x2="{X0+LEN}" y2="{yd:.1f}" stroke="{RED}" stroke-width="2"/>')
            notes.append("Damping sheet (Sound Cut) between face and base board, both sides; symbol only.")
        cav_top = y
        cav_h = cavity * scale
        kind, n = stud_rows(sys_["studs"])
        parts.append(f'<rect x="{X0}" y="{cav_top:.1f}" width="{LEN}" height="{cav_h:.1f}" fill="#0F1220" stroke="none"/>')
        # Insulation
        ins = sys_.get("cavity_insulation")
        ins_mm = insulation_mm(ins)
        if "not transcribed" in (sys_.get("notes") or ""):
            parts.append(f'<rect x="{X0+4}" y="{cav_top+4:.1f}" width="{LEN-8}" height="{max(cav_h-8,2):.1f}" fill="none" '
                         f'stroke="{MUTED}" stroke-dasharray="6 5" stroke-width="1"/>'
                         f'<text x="{X0+LEN/2}" y="{cav_top+cav_h/2+4:.1f}" fill="{MUTED}" text-anchor="middle" '
                         f'font-family="{MONO}" font-size="12">INNER LAYERS NOT TRANSCRIBED - SEE CATALOGUE</text>')
        elif ins_mm:
            ih = ins_mm * scale
            iy = cav_top + (cav_h - ih) / 2
            parts.append(f'<rect x="{X0}" y="{iy:.1f}" width="{LEN}" height="{ih:.1f}" fill="#2EC4B6" opacity="0.08"/>')
            parts.append(zigzag(X0 + 4, X0 + LEN - 4, iy + 2, ih - 4, TEAL))
            hline_label(iy + ih / 2, f"{ins}", TEAL)
        else:
            hline_label(cav_top + cav_h / 2, f"cavity {cavity:g} mm, no insulation", MUTED)
        # Studs (schematic positions)
        if kind == "staggered":
            depth = cav_h * 0.82
            for i in range(4):
                x = X0 + 75 + i * 150
                parts.append(c_stud(x, cav_top if i % 2 == 0 else cav_top + cav_h - depth, 0, depth, flip=i % 2 == 1))
            stud_txt = "staggered studs (千鳥), schematic"
        elif kind == "rows":
            gap = cav_h * 0.06
            depth = (cav_h - gap * (n - 1)) / n
            for r in range(n):
                yr = cav_top + r * (depth + gap)
                for i in range(2):
                    parts.append(c_stud(X0 + 150 + i * 300, yr, 0, depth))
            stud_txt = f"{n} rows of studs, schematic"
        elif kind == "single":
            for i in range(2):
                parts.append(c_stud(X0 + 150 + i * 300, cav_top, 0, cav_h))
            stud_txt = ("studs on one side of the boards" if one_sided else "single row of studs") + ", schematic"
        else:
            stud_txt = "no studs"
        notes.append(f"Studs: {sys_['studs']} - drawn as {stud_txt}; size and spacing are not in the dataset.")
        y = cav_top + cav_h
        # Side B boards (mirror: base then face)
        if not one_sided:
            for l in reversed(side_a):
                y += board_rect(l, y, l["role"])
            if sys_.get("damping_sheet"):
                yd = y - side_a[0]["thickness_mm"] * scale
                parts.append(f'<line x1="{X0}" y1="{yd:.1f}" x2="{X0+LEN}" y2="{yd:.1f}" stroke="{RED}" stroke-width="2"/>')
        if sys_.get("batten_board"):
            for yy, sign in ((cav_top, 1), (y - (0 if one_sided else boards_mm * scale), -1)):
                for i in range(2):
                    xx = X0 + 220 + i * 300
                    hh = 5
                    parts.append(f'<rect x="{xx-25}" y="{(yy if sign>0 else yy-hh):.1f}" width="50" height="{hh}" fill="{BLUE}" opacity="0.7"/>')
            notes.append("Batten board (敷目板) strips behind board joints; symbol only.")
        if sys_.get("reveal_joint"):
            for yy in (top, y):
                parts.append(f'<path d="M{X0+380},{yy:.1f} l6,{(8 if yy==top else -8)} l6,{(-8 if yy==top else 8)}" fill="{BG}" stroke="{RED}" stroke-width="1.4"/>')
            notes.append("Reveal joint (目透かし) in the face board; symbol only.")

    bottom = y
    # Overall dimension (to scale)
    xd = X0 - 28
    parts.append(f'<line x1="{xd}" y1="{top}" x2="{xd}" y2="{bottom:.1f}" stroke="{TEXT}" stroke-width="1"/>'
                 f'<line x1="{xd-6}" y1="{top}" x2="{xd+6}" y2="{top}" stroke="{TEXT}"/>'
                 f'<line x1="{xd-6}" y1="{bottom:.1f}" x2="{xd+6}" y2="{bottom:.1f}" stroke="{TEXT}"/>'
                 f'<text x="{xd-8}" y="{(top+bottom)/2:.1f}" fill="{TEXT}" font-family="{MONO}" font-size="12" '
                 f'text-anchor="middle" transform="rotate(-90 {xd-8} {(top+bottom)/2:.1f})">{total:g} mm min.</text>')
    parts.append(f'<text x="{X0}" y="{top-10}" fill="{MUTED}" font-family="{MONO}" font-size="10">ROOM SIDE A</text>')
    parts.append(f'<text x="{X0}" y="{bottom+18:.1f}" fill="{MUTED}" font-family="{MONO}" font-size="10">'
                 f'{"STUD SIDE" if one_sided else "ROOM SIDE B"}</text>')

    if sys_.get("notes"):
        notes.append(sys_["notes"])
    tld = sys_.get("tld")
    head = [
        f'<text x="40" y="44" fill="{TEXT}" font-family="{SANS}" font-size="22" font-weight="600">{e(sys_["name_en"])}</text>',
        f'<text x="40" y="66" fill="{MUTED}" font-family="{SANS}" font-size="13">{e(sys_["name_ja"])} · {e(sys_["series"])}</text>',
        f'<text x="40" y="92" fill="{BLUE}" font-family="{MONO}" font-size="11">HORIZONTAL SECTION · {e(sys_["fire_rating"]).upper()}'
        + (f' · TLD {tld} dB' if tld else '') + '</text>',
        f'<text x="40" y="110" fill="{MUTED}" font-family="{MONO}" font-size="11">FIRE {e(sys_.get("fire_cert") or "-")}'
        + (f' · SOUND {e(sys_["sound_cert"])}' if sys_.get("sound_cert") else '') + '</text>',
    ]
    ny = bottom + 50
    foot = []
    for t in notes:
        foot.append(f'<text x="40" y="{ny:.1f}" fill="{MUTED}" font-family="{SANS}" font-size="12">• {e(t)}</text>')
        ny += 18
    ny += 8
    foot.append(f'<text x="40" y="{ny:.1f}" fill="{MUTED}" font-family="{MONO}" font-size="10">'
                f'DRAWN BY SPECSYNTH FROM TRANSCRIBED DATA - NOT A COPY OF THE YOSHINO DRAWING. THICKNESS TO SCALE, LENGTH SCHEMATIC.</text>')
    ny += 16
    foot.append(f'<text x="40" y="{ny:.1f}" fill="{MUTED}" font-family="{MONO}" font-size="10">'
                f'CHECK AGAINST: YOSHINO FIRE &amp; SOUND PARTITION SYSTEMS CATALOGUE P.{sys_["catalogue_page"]} · '
                f'THICKNESS CHECK {check}</text>')
    H = int(ny + 30)
    svg = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}">'
           f'<rect width="{W}" height="{H}" fill="{BG}"/>' + "".join(head) + "".join(parts) + "".join(foot) + "</svg>")
    return svg, check, cavity


CATALOGUE_DB = HERE.parents[2] / "dataset" / "SpecSynth_Production_Catalogue_v3.0" / "01_Master_Database" /     "SpecSynth_Production_Catalogue_v3.0.sqlite"


def catalogue_id(sid):
    """Dataset id -> SpecSynth catalogue assembly id (rule-based, checked against the catalogue below)."""
    special = {"GR-1": "FW_GR1", "A60": "FW_A60"}
    if sid in special:
        return "ACT_V15_YG_" + special[sid]
    tok = sid.split("-")
    ren = {"A2000": "A_2000", "HWZ": "HZ", "B": "SH", "MS": "RJ"}
    tok = [ren.get(t, t) for t in tok]
    if len(tok) > 1 and tok[1] == "F":                 # fire-only walls: S12-F -> FW_S12
        tok = ["FW", tok[0]] + tok[2:]
    return "ACT_V15_YG_" + "_".join(tok)


def check_catalogue(index):
    if not CATALOGUE_DB.exists():
        for i in index:
            i["catalogue_check"] = "CANNOT VERIFY"
        return "CANNOT VERIFY (catalogue database not found)"
    import sqlite3
    con = sqlite3.connect(f"file:{CATALOGUE_DB}?mode=ro", uri=True)
    rows = dict(con.execute("SELECT assembly_id, total_thickness_mm FROM assemblies WHERE assembly_id LIKE 'ACT_V15_YG_%'"))
    con.close()
    for i in index:
        cid = i["catalogue_assembly_id"]
        i["catalogue_check"] = ("PASS" if cid in rows and rows[cid] is not None
                                and abs(float(rows[cid]) - float(i["min_thickness_mm"])) < 0.05 else "FAIL")
    unused = set(rows) - {i["catalogue_assembly_id"] for i in index}
    n = sum(i["catalogue_check"] == "PASS" for i in index)
    return f"PASS {n} | FAIL {len(index) - n} | catalogue Yoshino walls without a drawing: {len(unused)}"


def write_pngs(index):
    try:
        import pymupdf
    except ImportError:
        return "skipped (PyMuPDF not installed in this Python)"
    for i in index:
        doc = pymupdf.open(OUT / i["file"])
        png = i["file"][:-4] + ".png"
        doc[0].get_pixmap(matrix=pymupdf.Matrix(1.5, 1.5)).save(OUT / png)
        doc.close()
        i["png"] = png
    return f"{len(index)} written"


def main():
    data = json.loads((HERE / "yoshino_partition_systems.json").read_text(encoding="utf-8"))
    OUT.mkdir(exist_ok=True)
    index, results = [], {"PASS": 0, "FAIL": 0}
    for s in data["systems"]:
        svg, check, cavity = draw(s)
        fn = f"{s['id']}.svg"
        (OUT / fn).write_text(svg, encoding="utf-8", newline="\n")
        results[check] += 1
        index.append({"id": s["id"], "catalogue_assembly_id": catalogue_id(s["id"]), "name_en": s["name_en"], "name_ja": s["name_ja"], "file": fn,
                      "catalogue_page": s["catalogue_page"], "min_thickness_mm": s["min_thickness_mm"],
                      "cavity_mm": cavity, "thickness_check": check,
                      "basis": "Drawn by SpecSynth from yoshino_partition_systems.json; not a copy of the catalogue drawing"})
    cat_result = check_catalogue(index)
    png_result = write_pngs(index)
    (OUT / "index.json").write_text(json.dumps({"source_dataset": "yoshino_partition_systems.json",
                                                "drawings": index}, ensure_ascii=False, indent=1),
                                    encoding="utf-8", newline="\n")
    cards = "".join(f'<figure><img src="{e(i["file"])}" alt="{e(i["name_en"])} section" loading="lazy">'
                    f'<figcaption>{e(i["id"])} · p.{i["catalogue_page"]} · {i["thickness_check"]}</figcaption></figure>'
                    for i in index)
    page = (f'<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>Yoshino section drawings (SpecSynth)</title>'
            f'<style>body{{background:{BG};color:{TEXT};font-family:{SANS};margin:32px}}h1{{font-family:\'Space Grotesk\',{SANS};font-weight:600}}'
            f'p{{color:{MUTED}}}.g{{display:grid;grid-template-columns:repeat(auto-fill,minmax(460px,1fr));gap:20px}}'
            f'figure{{margin:0;border:1px solid #1E2235;border-radius:10px;overflow:hidden}}img{{width:100%;display:block}}'
            f'figcaption{{font-family:{MONO};font-size:11px;color:{MUTED};padding:8px 12px;text-transform:uppercase}}</style></head>'
            f'<body><h1>Yoshino partition systems: section drawings</h1>'
            f'<p>{len(index)} drawings made by SpecSynth from the transcribed dataset (not copied from the catalogue). '
            f'Thickness to scale; stud size, spacing and wall length are schematic.</p><div class="g">{cards}</div></body></html>')
    (OUT / "index.html").write_text(page, encoding="utf-8", newline="\n")
    print(f"{len(index)} drawings written to {OUT}")
    print(f"thickness check: PASS {results['PASS']} | FAIL {results['FAIL']}")
    print(f"catalogue ID check: {cat_result}")
    print(f"PNG copies: {png_result}")
    for i in index:
        if i["thickness_check"] != "PASS":
            print("  FAIL", i["id"], i["min_thickness_mm"], i["cavity_mm"])


if __name__ == "__main__":
    main()
