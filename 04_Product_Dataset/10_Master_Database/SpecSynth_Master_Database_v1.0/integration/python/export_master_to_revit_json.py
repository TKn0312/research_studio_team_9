#!/usr/bin/env python3
"""Export the SQLite master catalogue to the existing ProductDatabaseReader JSON contract.
This is additive: it does not edit the database or any existing SpecSynth files.
"""
from pathlib import Path
import argparse, json, sqlite3, sys

def load_raw(row):
    try:
        return json.loads(row["raw_json"])
    except Exception as exc:
        raise ValueError(f"Invalid raw_json for {row.get('product_id') or row.get('variant_id')}: {exc}")

def export(db_path: Path, out_dir: Path):
    if not db_path.is_file():
        raise FileNotFoundError(f"Master database not found: {db_path}")
    out_dir.mkdir(parents=True, exist_ok=True)
    con=sqlite3.connect(str(db_path))
    con.row_factory=sqlite3.Row
    try:
        meta=con.execute("SELECT version, release_status FROM dataset_release ORDER BY rowid DESC LIMIT 1").fetchone()
        if meta is None:
            raise ValueError("dataset_release has no release metadata")
        version=f"master-{meta['version']}"
        products=[load_raw(r) for r in con.execute("SELECT product_id, raw_json FROM products ORDER BY product_id")]
        variants=[load_raw(r) for r in con.execute("SELECT variant_id, raw_json FROM product_variants ORDER BY product_id, thickness_mm, variant_id")]
        sources=[load_raw(r) for r in con.execute("SELECT source_id, raw_json FROM sources ORDER BY source_id")]
        # Include source IDs on product and variant payloads using canonical relational links.
        p_links={}
        for r in con.execute("SELECT product_id, source_id FROM product_source_links ORDER BY product_id, source_id"):
            p_links.setdefault(r["product_id"],set()).add(r["source_id"])
        v_links={}
        for r in con.execute("SELECT variant_id, source_id FROM variant_source_links ORDER BY variant_id, source_id"):
            v_links.setdefault(r["variant_id"],set()).add(r["source_id"])
        for p in products:
            linked=sorted(p_links.get(p.get("product_id"),set()))
            existing=set(p.get("source_ids") or [])
            p["source_ids"]=sorted(existing.union(linked))
        for v in variants:
            linked=sorted(v_links.get(v.get("variant_id"),set()))
            existing=set(v.get("source_ids") or [])
            v["source_ids"]=sorted(existing.union(linked))
        metadata={
          "dataset_name":"SpecSynth Unified Master Catalogue",
          "dataset_version":version,
          "schema_version":"1.0.0",
          "release_status":meta["release_status"],
          "unit_system":"SI",
          "null_policy":"Unknown values remain null; never impute zero.",
          "source_database":"SpecSynth_Master_v1.0.sqlite"
        }
        payloads={
          "products.json":{"dataset_metadata":metadata,"products":products},
          "variants.json":{"dataset_metadata":metadata,"variants":variants},
          "sources.json":{"dataset_metadata":metadata,"sources":sources}
        }
        for name,payload in payloads.items():
            target=out_dir/name
            target.write_text(json.dumps(payload,ensure_ascii=False,indent=2),encoding="utf-8")
        report={
          "status":"PASS",
          "dataset_version":version,
          "counts":{"products":len(products),"variants":len(variants),"sources":len(sources)},
          "files":list(payloads),
          "notes":[
            "Export preserves source raw_json fields and does not upgrade verification status.",
            "Preliminary EPD records and synthetic partitions are not exported as verified product catalogue records.",
            "The export is intended for the existing ProductDatabaseReader three-file overload."
          ]
        }
        (out_dir/"export_report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
        return report
    finally:
        con.close()

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument("--db",required=True,help="Path to SpecSynth_Master_v1.0.sqlite")
    ap.add_argument("--out",required=True,help="Output folder for products/variants/sources JSON")
    a=ap.parse_args()
    report=export(Path(a.db),Path(a.out))
    print(json.dumps(report,indent=2))
    if report["status"]!="PASS": return 1
    return 0

if __name__=="__main__":
    raise SystemExit(main())
