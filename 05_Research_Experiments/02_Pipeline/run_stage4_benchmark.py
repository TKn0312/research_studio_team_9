"""
SpecSynth AI — Group 3 Stage 4: ML Model Benchmarking

Experiment A:
  - Synthetic-only data (720 records, 80 assembly groups)
  - GroupKFold cross-validation (5 folds) by assembly_group
  - Compare Random Forest, XGBoost, CatBoost, and MLP
  - Compare full (7 features) and compact (5 features) sets

Experiment B:
  - Fit on synthetic records and evaluate separately on 77 ThermalEngine records
  - Shared features: insulation thickness and total thickness
  - Also run insulation-only ablation

All preprocessing is inside sklearn Pipelines to prevent fold leakage.
ThermalEngine data is never included in Experiment A training or CV.
"""
from pathlib import Path
import argparse, json, time, warnings
import numpy as np
import pandas as pd

from sklearn.base import clone
from sklearn.compose import TransformedTargetRegressor
from sklearn.impute import SimpleImputer
from sklearn.metrics import mean_absolute_error, mean_squared_error, r2_score
from sklearn.model_selection import GroupKFold
from sklearn.neural_network import MLPRegressor
from sklearn.pipeline import Pipeline
from sklearn.preprocessing import StandardScaler
from sklearn.ensemble import RandomForestRegressor
from sklearn.exceptions import ConvergenceWarning

TARGET="target_u_value_w_m2k"
GROUP="assembly_group"

FEATURE_SETS={
 "A_full": [
  "substrate_resistance_m2k_w","substrate_thickness_mm",
  "insulation_thickness_mm","insulation_lambda_w_mk",
  "lining_thickness_mm","lining_lambda_w_mk","total_thickness_mm"
 ],
 "A_compact": [
  "substrate_resistance_m2k_w","insulation_thickness_mm",
  "insulation_lambda_w_mk","lining_thickness_mm","lining_lambda_w_mk"
 ],
 "B_shared": ["insulation_thickness_mm","total_thickness_mm"],
 "B_insulation_only": ["insulation_thickness_mm"]
}

def build_models(seed):
    models={}
    models["RandomForest"]=Pipeline([
      ("imputer",SimpleImputer(strategy="median")),
      ("model",RandomForestRegressor(n_estimators=400,min_samples_leaf=1,
                                      random_state=seed,n_jobs=-1))
    ])
    # MLP benefits from scaled inputs. Imputation and scaling are fit within each fold.
    models["MLP"]=Pipeline([
      ("imputer",SimpleImputer(strategy="median")),
      ("scaler",StandardScaler()),
      ("model",MLPRegressor(hidden_layer_sizes=(64,32),activation="relu",
                            solver="adam",alpha=0.001,learning_rate_init=0.001,
                            max_iter=1500,early_stopping=True,
                            validation_fraction=0.15,n_iter_no_change=40,
                            random_state=seed))
    ])
    optional={}
    try:
        from xgboost import XGBRegressor
        models["XGBoost"]=Pipeline([
          ("imputer",SimpleImputer(strategy="median")),
          ("model",XGBRegressor(n_estimators=400,max_depth=4,learning_rate=0.04,
                                subsample=0.9,colsample_bytree=0.9,
                                objective="reg:squarederror",reg_lambda=1.0,
                                random_state=seed,n_jobs=4,verbosity=0))
        ])
    except Exception as e:
        optional["XGBoost"]=f"Unavailable: {e}"
    try:
        from catboost import CatBoostRegressor
        # CatBoost is kept outside sklearn Pipeline for compatibility with
        # some sklearn/CatBoost tag-version combinations. Selected feature
        # sets are complete, so no imputation is needed for these experiments.
        models["CatBoost"]=CatBoostRegressor(iterations=400,depth=5,learning_rate=0.04,
                                             loss_function="RMSE",verbose=False,
                                             random_seed=seed,allow_writing_files=False)
    except Exception as e:
        optional["CatBoost"]=f"Unavailable: {e}"
    return models,optional

def metrics(y_true,y_pred):
    return {
      "MAE":float(mean_absolute_error(y_true,y_pred)),
      "RMSE":float(np.sqrt(mean_squared_error(y_true,y_pred))),
      "R2":float(r2_score(y_true,y_pred)) if len(y_true)>1 else None
    }

def run_group_cv(df, features, set_name, output, seed):
    X=df[features].apply(pd.to_numeric,errors="coerce")
    y=pd.to_numeric(df[TARGET],errors="coerce")
    groups=df[GROUP].astype(str)
    if X.isna().all(axis=1).any():
        raise ValueError(f"{set_name}: rows with all feature values missing.")
    cv=GroupKFold(n_splits=5)
    models,optional=build_models(seed)
    fold_rows=[]; pred_rows=[]; summary_rows=[]
    for model_name, estimator in models.items():
        oof=np.full(len(df),np.nan)
        for fold,(tr,te) in enumerate(cv.split(X,y,groups),start=1):
            train_groups=set(groups.iloc[tr]); test_groups=set(groups.iloc[te])
            overlap=train_groups.intersection(test_groups)
            if overlap: raise RuntimeError(f"Group leakage detected: {overlap}")
            fitted=clone(estimator)
            start=time.perf_counter()
            with warnings.catch_warnings():
                warnings.simplefilter("ignore",ConvergenceWarning)
                fitted.fit(X.iloc[tr],y.iloc[tr])
            train_seconds=time.perf_counter()-start
            start=time.perf_counter()
            yp=fitted.predict(X.iloc[te])
            predict_seconds=time.perf_counter()-start
            oof[te]=yp
            m=metrics(y.iloc[te],yp)
            fold_rows.append({
              "experiment":set_name,"model":model_name,"fold":fold,
              "train_records":len(tr),"test_records":len(te),
              "train_groups":len(train_groups),"test_groups":len(test_groups),
              "group_overlap":len(overlap),**m,
              "fit_seconds":train_seconds,"predict_seconds":predict_seconds
            })
        overall=metrics(y,oof)
        summary_rows.append({
          "experiment":set_name,"model":model_name,
          "records":len(df),"assembly_groups":groups.nunique(),
          **overall,
          "mean_fold_MAE":float(pd.DataFrame([r for r in fold_rows if r["experiment"]==set_name and r["model"]==model_name])["MAE"].mean()),
          "std_fold_MAE":float(pd.DataFrame([r for r in fold_rows if r["experiment"]==set_name and r["model"]==model_name])["MAE"].std()),
          "mean_fold_RMSE":float(pd.DataFrame([r for r in fold_rows if r["experiment"]==set_name and r["model"]==model_name])["RMSE"].mean())
        })
        for i,yp in enumerate(oof):
            pred_rows.append({
              "experiment":set_name,"model":model_name,
              "record_id":df.iloc[i].get("record_id"),
              "assembly_group":groups.iloc[i],
              "data_class":df.iloc[i].get("data_class"),
              "actual_u_value":float(y.iloc[i]),
              "predicted_u_value":float(yp),
              "absolute_error":float(abs(y.iloc[i]-yp))
            })
    return fold_rows,pred_rows,summary_rows,optional

def run_cross_source(train_df,test_df,features,set_name,seed):
    Xtr=train_df[features].apply(pd.to_numeric,errors="coerce")
    ytr=pd.to_numeric(train_df[TARGET],errors="coerce")
    Xte=test_df[features].apply(pd.to_numeric,errors="coerce")
    yte=pd.to_numeric(test_df[TARGET],errors="coerce")
    if Xtr.isna().any().any() or Xte.isna().any().any():
        raise ValueError(f"{set_name}: shared-feature data unexpectedly contains missing values.")
    models,optional=build_models(seed)
    rows=[]; preds=[]
    for name,est in models.items():
        fitted=clone(est)
        start=time.perf_counter()
        with warnings.catch_warnings():
            warnings.simplefilter("ignore",ConvergenceWarning)
            fitted.fit(Xtr,ytr)
        fit_s=time.perf_counter()-start
        start=time.perf_counter()
        yp=fitted.predict(Xte)
        pred_s=time.perf_counter()-start
        rows.append({
          "experiment":set_name,"model":name,
          "train_records":len(train_df),"train_groups":train_df[GROUP].nunique(),
          "evaluation_records":len(test_df),"evaluation_groups":test_df[GROUP].nunique(),
          **metrics(yte,yp),"fit_seconds":fit_s,"predict_seconds":pred_s
        })
        for i,val in enumerate(yp):
            preds.append({
              "experiment":set_name,"model":name,
              "record_id":test_df.iloc[i].get("record_id"),
              "assembly_group":test_df.iloc[i].get(GROUP),
              "actual_u_value":float(yte.iloc[i]),
              "predicted_u_value":float(val),
              "absolute_error":float(abs(yte.iloc[i]-val))
            })
    return rows,preds,optional

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument("--input-dir",default="../01_Input_Reference")
    ap.add_argument("--output-dir",default="../03_Output")
    ap.add_argument("--seed",type=int,default=42)
    args=ap.parse_args()
    here=Path(__file__).resolve().parent
    inp=(here/args.input_dir).resolve()
    out=(here/args.output_dir).resolve()
    out.mkdir(parents=True,exist_ok=True)

    files={
      "A_full":"experiment_A_synthetic_full_features.csv",
      "A_compact":"experiment_A_synthetic_compact_features.csv",
      "B_train":"experiment_B_synthetic_train_shared_features.csv",
      "B_test":"experiment_B_thermalengine_evaluation_shared_features.csv",
      "B_ab_train":"experiment_B_ablation_train_insulation_only.csv",
      "B_ab_test":"experiment_B_ablation_test_insulation_only.csv"
    }
    data={k:pd.read_csv(inp/v) for k,v in files.items()}
    fold_all=[]; pred_all=[]; summary_all=[]; optional_all={}
    for key in ["A_full","A_compact"]:
        features=FEATURE_SETS[key]
        folds,preds,summ,optional=run_group_cv(data[key],features,key,out,args.seed)
        fold_all.extend(folds); pred_all.extend(preds); summary_all.extend(summ)
        optional_all.update(optional)

    b_rows=[]; b_preds=[]
    for train_key,test_key,set_name,features in [
      ("B_train","B_test","B_cross_source_shared",FEATURE_SETS["B_shared"]),
      ("B_ab_train","B_ab_test","B_cross_source_insulation_only",FEATURE_SETS["B_insulation_only"])
    ]:
        rows,preds,optional=run_cross_source(data[train_key],data[test_key],features,set_name,args.seed)
        b_rows.extend(rows); b_preds.extend(preds); optional_all.update(optional)

    pd.DataFrame(fold_all).to_csv(out/"experiment_A_fold_metrics.csv",index=False)
    pd.DataFrame(summary_all).to_csv(out/"experiment_A_model_summary.csv",index=False)
    pd.DataFrame(pred_all).to_csv(out/"experiment_A_oof_predictions.csv",index=False)
    pd.DataFrame(b_rows).to_csv(out/"experiment_B_cross_source_metrics.csv",index=False)
    pd.DataFrame(b_preds).to_csv(out/"experiment_B_thermalengine_predictions.csv",index=False)

    # Compact JSON report
    report={
      "stage":"Group 3 Stage 4 — ML Model Benchmarking",
      "seed":args.seed,
      "experiment_A":{
        "method":"5-fold GroupKFold by assembly_group; all preprocessing inside fold pipelines.",
        "training_data":"Synthetic scenarios only.",
        "models_tested":sorted(set(r["model"] for r in summary_all)),
        "feature_sets":{"A_full":FEATURE_SETS["A_full"],"A_compact":FEATURE_SETS["A_compact"]},
        "results":summary_all,
        "group_leakage_check":"Each fold checks that train and test assembly groups do not overlap."
      },
      "experiment_B":{
        "method":"Fit on all synthetic training records; evaluate separately on ThermalEngine records.",
        "shared_features":FEATURE_SETS["B_shared"],
        "ablation_features":FEATURE_SETS["B_insulation_only"],
        "results":b_rows,
        "interpretation":"Cross-source transfer to deterministic ThermalEngine calculations; not measured real-world validation."
      },
      "optional_model_status":optional_all,
      "limitations":[
        "Synthetic labels are simulation outputs; strong scores do not establish real-world building performance.",
        "Experiment B has 77 evaluation records across only seven ThermalEngine groups; interpret metrics cautiously.",
        "Experiment B uses only two shared inputs (and one in ablation), so it is a deliberately constrained transfer test.",
        "MLP convergence and stochasticity can affect results; review warnings and repeat with additional seeds if needed.",
        "Model metrics are only comparable within the same experiment and feature set."
      ]
    }
    (out/"stage4_benchmark_report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps({
      "experiment_A_rows":len(data["A_full"]),
      "experiment_A_groups":data["A_full"][GROUP].nunique(),
      "experiment_A_models":sorted(set(r["model"] for r in summary_all)),
      "experiment_A_feature_sets":["A_full","A_compact"],
      "experiment_B_train_rows":len(data["B_train"]),
      "experiment_B_evaluation_rows":len(data["B_test"]),
      "experiment_B_evaluation_groups":data["B_test"][GROUP].nunique(),
      "output_dir":str(out)
    },indent=2))

if __name__=="__main__": main()
