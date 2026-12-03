"""Replays the team's saved Revit requests through run_optimisation.py + the rebuilt engine and
compares with the saved results (tests/fixtures, copied unchanged from 04_Integration/output).

Run:  python -m unittest discover -s tests -v      (from 05_Research_Experiments)
Standard library only.
"""
import json
import math
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
FIXTURES = Path(__file__).resolve().parent / "fixtures"
ADAPTER = ROOT / "04_Integration" / "run_optimisation.py"

# Report fields that must match the saved runs exactly.
REPORT_KEYS = [
    "population", "requested_population", "generations", "seed", "decision_space_combinations",
    "feasible_decision_space_combinations", "exhaustive_reference_pareto_solutions",
    "nsga_front_matches_exhaustive_reference", "thermal_evaluator", "optimised_layer",
    "replaceable_layer_order", "effective_max_insulation_thickness_mm", "fixed_revit_layers",
    "candidate_material_catalogue_status", "out_of_domain_candidate_count",
]
NUMERIC_SOLUTION_KEYS = [
    "u_value_W_m2K", "carbon_kgCO2e_m2", "cost_eur_m2", "wall_thickness_mm",
    "fixed_layer_resistance_m2k_w", "candidate_insulation_resistance_m2k_w",
    "total_resistance_m2k_w", "insulation_lambda_w_mk", "priority_score",
]
EXACT_SOLUTION_KEYS = [
    "material_id", "material_label", "thickness_mm", "feasible", "model_out_of_domain",
    "optimised_layer_name", "replaceable_layer_order", "carbon_cost_status", "priority_rank", "pareto_rank",
]


def run_adapter(request_path: Path) -> dict:
    with tempfile.TemporaryDirectory() as tmp:
        result_path = Path(tmp) / "result.json"
        proc = subprocess.run([sys.executable, str(ADAPTER), "--request", str(request_path),
                               "--result", str(result_path)], capture_output=True, text=True, timeout=300)
        if proc.returncode != 0:
            raise AssertionError(proc.stderr)
        return json.loads(result_path.read_text(encoding="utf-8"))


class ReplaySavedRuns(unittest.TestCase):
    def test_fixtures_present(self):
        self.assertGreaterEqual(len(list(FIXTURES.glob("result_*.json"))), 10)

    def test_replay_matches_saved_results(self):
        for saved_path in sorted(FIXTURES.glob("result_*.json")):
            rid = saved_path.name[len("result_"):-len(".json")]
            with self.subTest(request=rid):
                saved = json.loads(saved_path.read_text(encoding="utf-8"))
                new = run_adapter(FIXTURES / f"request_{rid}.json")
                self.assertEqual(new["status"], saved["status"])
                if saved["status"] != "success":
                    self.assertEqual(new["message"], saved["message"])
                    continue
                for key in ("candidate_count", "pareto_solution_count", "exhaustive_reference_pareto_count",
                            "matches_exhaustive_reference", "priority_ranked", "replaceable_layer_order"):
                    if key in saved["summary"]:  # older adapter versions wrote fewer summary keys
                        self.assertEqual(new["summary"][key], saved["summary"][key], key)
                old_rep = saved["provenance"]["stage910_report"]
                new_rep = new["provenance"]["stage910_report"]
                for key in (k for k in REPORT_KEYS if k in old_rep):
                    self.assertEqual(new_rep[key], old_rep[key], key)
                self.assertEqual(len(new["solutions"]), len(saved["solutions"]))
                # Saved runs from two earlier engine versions (21 Nov 14:04-14:38) had no ranking or a
                # 0-100 "higher is better" score. For those only the Pareto set and values are compared.
                s0 = saved["solutions"][0]
                current_format = "priority_rank" in s0 and 0 <= s0.get("priority_score", -1) <= 1
                key_of = lambda s: (s["material_id"], s["thickness_mm"])
                pairs = (zip(new["solutions"], saved["solutions"]) if current_format else
                         zip(sorted(new["solutions"], key=key_of), sorted(saved["solutions"], key=key_of)))
                exact = EXACT_SOLUTION_KEYS if current_format else [k for k in EXACT_SOLUTION_KEYS if "rank" not in k]
                numeric = NUMERIC_SOLUTION_KEYS if current_format else [k for k in NUMERIC_SOLUTION_KEYS if k != "priority_score"]
                for a, b in pairs:
                    for key in (k for k in exact if k in b):
                        self.assertEqual(a[key], b[key], f"{key_of(b)} {key}")
                    for key in (k for k in numeric if k in b):
                        self.assertTrue(math.isclose(a[key], b[key], rel_tol=1e-9, abs_tol=1e-12),
                                        f"{key_of(b)} {key}: {a[key]} vs {b[key]}")
                    if current_format:
                        for k, v in b["priority_components"].items():
                            self.assertTrue(math.isclose(a["priority_components"][k], v, abs_tol=1e-9))


class EngineBehaviour(unittest.TestCase):
    def setUp(self):
        self.request = json.loads(next(FIXTURES.glob("request_*1249639*.json"), None).read_text()
                                  if next(FIXTURES.glob("request_*1249639*.json"), None) else
                                  sorted(FIXTURES.glob("request_*.json"))[-1].read_text(encoding="utf-8"))
        sys.path.insert(0, str(ROOT / "02_Pipeline"))
        import run_stage7_2_surrogate_nsga2 as engine
        self.engine = engine

    def test_all_solutions_respect_hard_constraints(self):
        out = self.engine.main(request=json.loads(json.dumps(self.request)), output_dir=None)
        c = self.request["optimisation"]["constraints"]
        for s in out["solutions"]:
            self.assertLessEqual(s["wall_thickness_mm"], c["maximum_wall_thickness_mm"] + 1e-9)
            self.assertGreaterEqual(s["thickness_mm"], c["minimum_insulation_thickness_mm"])
            self.assertEqual((s["thickness_mm"] - c["minimum_insulation_thickness_mm"]) % c["thickness_step_mm"], 0)

    def test_u_value_matches_manual_layer_sum(self):
        out = self.engine.main(request=json.loads(json.dumps(self.request)), output_dir=None)
        s = out["solutions"][0]
        manual = 1 / (0.13 + 0.04 + s["fixed_layer_resistance_m2k_w"] + (s["thickness_mm"] / 1000) / s["insulation_lambda_w_mk"])
        self.assertAlmostEqual(s["u_value_W_m2K"], manual, places=12)

    def test_single_objective_front(self):
        req = json.loads(json.dumps(self.request))
        req["optimisation"]["objectives"] = ["minimise_u_value"]
        out = self.engine.main(request=req, output_dir=None)
        self.assertEqual(len(out["solutions"]), 1)  # lowest U-value only
        self.assertEqual(list(out["report"]["priority_weights"]), ["u_value_W_m2K"])

    def test_weights_do_not_change_pareto_set(self):
        a = json.loads(json.dumps(self.request))
        b = json.loads(json.dumps(self.request))
        b["optimisation"]["priority_weights"] = {"minimise_u_value": 0.1, "minimise_carbon": 0.1, "minimise_cost": 0.8}
        ka = {(s["material_id"], s["thickness_mm"]) for s in self.engine.main(request=a)["solutions"]}
        kb = {(s["material_id"], s["thickness_mm"]) for s in self.engine.main(request=b)["solutions"]}
        self.assertEqual(ka, kb)


if __name__ == "__main__":
    unittest.main(verbosity=2)
