"""
SpecSynth AI — Group 3 Stage 7.1: Reusable Model Export
Trains final reusable models on the complete synthetic training datasets.
This is a deployment/export fit, NOT a new held-out performance evaluation.
"""
from pathlib import Path
import json
import joblib
import numpy as np
import pandas as pd
from sklearn.pipeline import Pipeline
from sklearn.impute import SimpleImputer
from sklearn.ensemble import RandomForestRegressor
from xgboost import XGBRegressor

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
INPUT = ROOT / "01_Input_Reference"
OUTPUT = ROOT / "03_Output"
MODELS = OUTPUT / "models"
METADATA = OUTPUT / "metadata"
TARGET = "target_u_value_w_m2k"

FEATURES = {
    "xgboost_A_compact": [
        "substrate_resistance_m2k_w",
        "insulation_thickness_mm",
        "insulation_lambda_w_mk",
        "lining_thickness_mm",
        "lining_lambda_w_mk"
    ],
    "random_forest_B_shared": [
        "insulation_thickness_mm",
        "total_thickness_mm"
    ]
}

def main():
    MODELS.mkdir(parents=True, exist_ok=True)
    METADATA.mkdir(parents=True, exist_ok=True)

    datasets = {
        "xgboost_A_compact": INPUT / "experiment_A_synthetic_compact_features.csv",
        "random_forest_B_shared": INPUT / "experiment_B_synthetic_train_shared_features.csv"
    }
    estimators = {
        "xgboost_A_compact": Pipeline([
            ("imputer", SimpleImputer(strategy="median")),
            ("model", XGBRegressor(
                n_estimators=400, max_depth=4, learning_rate=0.04,
                subsample=0.9, colsample_bytree=0.9,
                objective="reg:squarederror", reg_lambda=1.0,
                random_state=42, n_jobs=4, verbosity=0
            ))
        ]),
        "random_forest_B_shared": Pipeline([
            ("imputer", SimpleImputer(strategy="median")),
            ("model", RandomForestRegressor(
                n_estimators=400, min_samples_leaf=1,
                random_state=42, n_jobs=-1
            ))
        ])
    }

    report = {
        "stage": "Group 3 Stage 7.1 — Reusable Model Export",
        "purpose": "Fit final reusable model artifacts on the complete designated synthetic training datasets.",
        "warning": "Training-set predictions are smoke tests only; they are not held-out performance metrics.",
        "models": {}
    }

    for name, path in datasets.items():
        df = pd.read_csv(path)
        features = FEATURES[name]
        missing = [c for c in features + [TARGET] if c not in df.columns]
        if missing:
            raise ValueError(f"{name}: missing required columns: {missing}")

        X = df[features].apply(pd.to_numeric, errors="coerce")
        y = pd.to_numeric(df[TARGET], errors="coerce")
        valid = y.notna() & X.notna().any(axis=1)
        X, y = X.loc[valid], y.loc[valid]
        if len(X) == 0:
            raise ValueError(f"{name}: no eligible training records.")

        estimator = estimators[name]
        estimator.fit(X, y)

        model_path = MODELS / f"{name}.joblib"
        joblib.dump(estimator, model_path)

        # Reload from disk and verify the artifact accepts the expected feature frame.
        reloaded = joblib.load(model_path)
        sample = X.head(min(5, len(X)))
        predictions = reloaded.predict(sample)
        if len(predictions) != len(sample) or not np.isfinite(predictions).all():
            raise RuntimeError(f"{name}: reload/prediction smoke test failed.")

        metadata = {
            "model_name": name,
            "model_file": model_path.name,
            "model_type": "XGBRegressor inside sklearn Pipeline" if name.startswith("xgboost") else "RandomForestRegressor inside sklearn Pipeline",
            "feature_names_in_order": features,
            "target": TARGET,
            "training_records": int(len(X)),
            "training_groups": int(df.loc[valid, "assembly_group"].nunique()) if "assembly_group" in df.columns else None,
            "training_data_scope": "Synthetic training dataset",
            "random_seed": 42,
            "preprocessing": "SimpleImputer(strategy='median') fitted on the complete training data",
            "smoke_test": {
                "reloaded_successfully": True,
                "sample_rows_predicted": int(len(sample)),
                "predictions_finite": True
            },
            "performance_note": "Do not interpret in-sample smoke-test predictions as validation performance. Refer to Stage 4/5 held-out results."
        }
        (METADATA / f"{name}_metadata.json").write_text(json.dumps(metadata, indent=2), encoding="utf-8")
        report["models"][name] = metadata

    (OUTPUT / "stage7_1_model_export_report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report, indent=2))

if __name__ == "__main__":
    main()
