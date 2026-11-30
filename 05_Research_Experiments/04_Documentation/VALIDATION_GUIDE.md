# What Stage 5 checks

1. **Actual vs predicted:** points near the diagonal indicate predictions close to target values.
2. **Error distribution:** errors centred near zero indicate low systematic bias; a wide spread means less consistent predictions.
3. **Assembly-group errors:** shows whether performance is good across all ThermalEngine families or concentrated in a few.
4. **Fold reliability:** compares MAE across five folds. Large variation means performance depends on which groups were held out.
5. **Group overlap:** should be zero. Any overlap means an assembly group appeared in both train and test for that fold and needs investigation.

Error is defined as `predicted_u_value - actual_u_value`. Positive means overprediction; negative means underprediction.
