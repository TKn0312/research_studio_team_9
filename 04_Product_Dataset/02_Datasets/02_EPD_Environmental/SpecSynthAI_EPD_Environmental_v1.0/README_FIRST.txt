SpecSynth AI — EPD Environmental Dataset v1.0
=================================================

Partition: VERIFIED SOURCE EXTRACTION (EPD declarations)
Synthetic records: NONE
Products: 7
GWP-total records: 63 (7 products × 9 lifecycle modules)

Files
-----
1. epd_product_register_v1.0.csv
   Product identity, EPD reference, declared/functional unit, reference thickness,
   thermal resistance, geography and source file/page.

2. epd_environmental_impacts_gwp_total_v1.0.csv
   Long-format GWP-total values by EPD lifecycle module.

Data handling rules
-------------------
- Values are transcribed from the supplied EPD extracted text, not generated.
- No values have been converted to kg/kg, kg/m3, or common thickness.
- Each product's declared/functional unit is retained. Raw values across unlike
  units or different R-values must not be ranked directly.
- Module D is retained as a separate module and must not be silently summed
  into A1-A3 or the A-C life-cycle total.
- Zeroes are retained where the EPD table explicitly reports 0.00E+00.
- Blank metadata means not populated in this extraction; it does not mean absent
  from the original EPD.
- Some EPDs cover multiple products based on a representative product. Check
  exact product coverage before linking an EPD record to a catalogue variant.
- This is a first-pass extracted dataset. Before production use, conduct a
  second-person/manual PDF verification of every value and metadata field.

Important comparability warning
-------------------------------
The dataset contains different declared/functional units:
- fixed thickness and R-value (e.g. 100 mm / R=3.3)
- fixed thickness and different R-value (e.g. 120 mm / R=3.4)
- functional unit at R=1 m2K/W (ROCKWOOL declarations)

Therefore, do not compare raw GWP-total values as though all records represented
the same quantity of insulation or the same thermal service. A fair comparison
requires a declared common functional performance and transparent EPD-specific
scaling rules, preserving the original values and calculated values separately.

Source/synthetic separation
---------------------------
This dataset contains source-derived EPD records only. Keep it separate from
synthetic archetypes, synthetic assembly scenarios, assumed costs and any
model-generated values.
