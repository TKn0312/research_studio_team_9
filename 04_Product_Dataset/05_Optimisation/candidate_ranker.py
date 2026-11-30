"""
SpecSynth material candidate ranker v1.0.0
Reads the verified open product dataset and ranks insulation variants for a
single insulation-layer decision. This is a deterministic baseline optimiser,
not a trained ML model.
"""
import argparse
import json
from pathlib import Path

def load_dataset(path):
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)

def property_value(product, key):
    item = product.get("properties", {}).get(key)
    return item.get("value") if isinstance(item, dict) else None

def rank_insulation(dataset, max_thickness_mm=None, allowed_fire_classes=None):
    allowed = set(allowed_fire_classes or [])
    results = []
    for product in dataset["products"]:
        lam = property_value(product, "thermal_conductivity_W_mK")
        fire = property_value(product, "reaction_to_fire")
        if not isinstance(lam, (int, float)) or lam <= 0:
            continue
        if allowed and fire not in allowed:
            continue
        for variant in product.get("variants", []):
            thickness = variant.get("thickness_mm")
            if not isinstance(thickness, (int, float)) or thickness <= 0:
                continue
            if max_thickness_mm is not None and thickness > max_thickness_mm:
                continue
            r_value = variant.get("thermal_resistance_m2K_W")
            r_source = variant.get("r_status", "not_supplied")
            if not isinstance(r_value, (int, float)) or r_value <= 0:
                r_value = (thickness / 1000.0) / lam
                r_source = "calculated_from_declared_lambda_and_variant_thickness"
            results.append({
                "product_id": product["product_id"],
                "variant_id": variant["variant_id"],
                "manufacturer": product["manufacturer"],
                "product_name": product["product_name"],
                "thickness_mm": thickness,
                "lambda_W_mK": lam,
                "R_m2K_W": round(r_value, 4),
                "R_source": r_source,
                "reaction_to_fire": fire,
                "ranking_basis": "highest insulation-layer R within thickness/fire constraints"
            })
    return sorted(results, key=lambda x: (-x["R_m2K_W"], x["thickness_mm"], x["product_id"]))

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dataset", default="../02_Datasets/Development/specsynth_verified_open_products_v1.0.0.json")
    parser.add_argument("--max-thickness-mm", type=float, default=120)
    parser.add_argument("--allowed-fire-classes", nargs="*", default=None)
    parser.add_argument("--top", type=int, default=10)
    args = parser.parse_args()
    data = load_dataset(Path(__file__).resolve().parent / args.dataset)
    ranked = rank_insulation(data, args.max_thickness_mm, args.allowed_fire_classes)
    print(json.dumps(ranked[:args.top], indent=2, ensure_ascii=False))

if __name__ == "__main__":
    main()
