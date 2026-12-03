import json
import unittest
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "02_Scripts"))
import run_catalogue_discrete_optimisation as engine

DATA = ROOT / "01_Input_Data"

def request(objectives):
    return {
        "request_id": "TEST-CATALOGUE-001",
        "execution": {"mode": engine.MODE},
        "baseline_assembly": {
            "assembly_id": "TEST-WALL",
            "assembly_name": "Test wall",
            "replaceable_layer_order": 2,
            "layers": [
                {"layer_order": 1, "material_name": "Brick", "thickness_mm": 100, "thermal_conductivity_w_mk": 0.77},
                {"layer_order": 2, "material_name": "Existing insulation", "thickness_mm": 80, "thermal_conductivity_w_mk": 0.04},
                {"layer_order": 3, "material_name": "Board", "thickness_mm": 15, "thermal_conductivity_w_mk": 0.25}
            ]
        },
        "optimisation": {
            "objectives": objectives,
            "constraints": {
                "maximum_wall_thickness_mm": 1000,
                "minimum_insulation_thickness_mm": 1,
                "maximum_insulation_thickness_mm": 500
            }
        }
    }

class CatalogueEngineTests(unittest.TestCase):
    def test_thermal_only_reads_thermal_pool(self):
        result = engine.evaluate(request(["minimise_u_value"]), DATA)
        self.assertEqual(result["status"], "success")
        self.assertEqual(result["summary"]["candidate_count"], 296)
        self.assertGreater(result["summary"]["pareto_solution_count"], 0)
        self.assertFalse(result["provenance"]["synthetic_carbon_or_cost_used"])

    def test_carbon_pool_is_evidence_filtered(self):
        result = engine.evaluate(request(["minimise_u_value", "minimise_carbon"]), DATA)
        self.assertEqual(result["summary"]["candidate_count"], 55)
        self.assertTrue(all(x["carbon"]["evidence_id"] for x in result["pareto_solutions"]))

    def test_cost_pool_preserves_currency(self):
        result = engine.evaluate(request(["minimise_u_value", "minimise_cost"]), DATA)
        self.assertEqual(result["summary"]["candidate_count"], 3)
        self.assertTrue(all(x["cost"]["currency"] == "GBP" for x in result["pareto_solutions"]))

    def test_carbon_and_cost_combination_rejected(self):
        with self.assertRaisesRegex(ValueError, "zero insulation variants"):
            engine.evaluate(request(["minimise_u_value", "minimise_carbon", "minimise_cost"]), DATA)

    def test_missing_fixed_layer_conductivity_rejected(self):
        req = request(["minimise_u_value"])
        req["baseline_assembly"]["layers"][0]["thermal_conductivity_w_mk"] = None
        with self.assertRaisesRegex(ValueError, "No value will be fabricated"):
            engine.evaluate(req, DATA)

    def test_variant_thickness_is_declared_not_free(self):
        result = engine.evaluate(request(["minimise_u_value"]), DATA)
        self.assertFalse(result["provenance"]["declared_variant_thickness_is_free_variable"])
        self.assertTrue(all(x["thickness_mm"] > 0 for x in result["pareto_solutions"]))

if __name__ == "__main__":
    unittest.main()
