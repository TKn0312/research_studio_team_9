# Method

- Decision variables: one of four illustrative insulation archetypes and thickness from 40 to 240 mm in 10 mm steps.
- Constraint: 150 mm base + insulation thickness + 15 mm lining <= 300 mm, so feasible thicknesses are 40–130 mm.
- Objectives: minimise U-value, illustrative embodied carbon and illustrative cost.
- NSGA-II: non-dominated sorting, crowding distance, tournament selection using rank/crowding, crossover/mutation, and elitist selection from parents plus offspring.
- Duplicate decision vectors are removed before environmental selection.
- Because the design space is small and discrete, an exhaustive enumeration is also performed. This acts as a reference Pareto front against which the evolutionary search is checked.

The simplified U-value calculation is for teaching only and is not a replacement for SpecSynth ThermalEngine.
