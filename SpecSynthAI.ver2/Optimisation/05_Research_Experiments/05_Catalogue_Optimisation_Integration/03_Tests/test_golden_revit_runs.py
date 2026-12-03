"""Replays every saved Revit catalogue run (03_Output/revit_runs) and the example request through the
rebuilt engine and compares each field with the result the original engine wrote.

Known, intended difference: catalogue.dataset_version. The original engine wrote null although the
candidate files declare "master-1.0"; the rebuilt engine reports the declared value.
"""
import json
import math
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "02_Scripts"))
import run_catalogue_discrete_optimisation as engine  # noqa: E402

RUNS = ROOT / "03_Output" / "revit_runs"
DATA = ROOT / "01_Input_Data"
IGNORED_PATHS = {"catalogue.dataset_version"}


def diff(expected, actual, path=""):
    if path in IGNORED_PATHS:
        return []
    if isinstance(expected, dict) and isinstance(actual, dict):
        out = []
        for key in sorted(set(expected) | set(actual)):
            sub = f"{path}.{key}" if path else key
            if key not in expected or key not in actual:
                if sub not in IGNORED_PATHS:
                    out.append(f"{sub}: key only in {'actual' if key in actual else 'expected'}")
                continue
            out += diff(expected[key], actual[key], sub)
        return out
    if isinstance(expected, list) and isinstance(actual, list):
        if len(expected) != len(actual):
            return [f"{path}: length {len(expected)} != {len(actual)}"]
        out = []
        for i, (e, a) in enumerate(zip(expected, actual)):
            out += diff(e, a, f"{path}[{i}]")
        return out
    if isinstance(expected, float) or isinstance(actual, float):
        if isinstance(expected, (int, float)) and isinstance(actual, (int, float)) \
                and math.isclose(expected, actual, rel_tol=1e-12, abs_tol=1e-12):
            return []
    return [] if expected == actual else [f"{path}: {expected!r} != {actual!r}"]


def strip_baseline(result):
    result = json.loads(json.dumps(result))
    result["message"] = ("Catalogue-backed discrete variant evaluation completed using exact finite-set "
                         "Pareto filtering.")
    for key in ("baseline_u_value_w_m2k", "baseline_u_value_source", "baseline_improving_variant_count",
                "baseline_comparison_available"):
        result["summary"].pop(key, None)
        result["assembly"].pop(key, None)
    result["provenance"].pop("candidate_thermal_performance_compared_with_existing_baseline", None)
    for item in result["pareto_solutions"]:
        item.pop("baseline_comparison", None)
    return result


def cases():
    for result_path in sorted(RUNS.glob("result_*.json")):
        request_path = RUNS / result_path.name.replace("result_", "request_", 1)
        yield result_path.stem, request_path, result_path
    yield "example_thermal", ROOT / "05_Tests" / "example_request_thermal.json", ROOT / "03_Output" / "example_result_thermal.json"


class GoldenRevitRuns(unittest.TestCase):
    def test_every_saved_run_is_reproduced(self):
        count = 0
        for name, request_path, result_path in cases():
            with self.subTest(run=name):
                request = json.loads(request_path.read_text(encoding="utf-8"))
                expected = json.loads(result_path.read_text(encoding="utf-8"))
                actual = engine.evaluate(request, DATA)
                if "baseline_comparison_available" not in expected["summary"]:
                    # Written by the original engine before it added the baseline comparison
                    # (run SSAI-CAT-20261122-121354-383); compare without those additions.
                    actual = strip_baseline(actual)
                problems = diff(expected, actual)
                self.assertEqual(problems, [], f"{name}: {len(problems)} differences, first: {problems[:5]}")
                self.assertEqual(actual["catalogue"]["dataset_version"], "master-1.0")
            count += 1
        self.assertGreaterEqual(count, 15)


if __name__ == "__main__":
    unittest.main()
