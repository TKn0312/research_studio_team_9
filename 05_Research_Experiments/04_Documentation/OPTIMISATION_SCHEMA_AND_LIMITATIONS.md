# Stage 6 data and optimisation logic

## Decision variables
- `material_idx`: selected insulation archetype.
- `thickness_mm`: insulation thickness (40–240 mm, 10 mm increments).

## Objective functions
- Minimise `u_value_W_m2K`.
- Minimise `carbon_kgCO2e_m2` (illustrative synthetic value).
- Minimise `cost_eur_m2` (illustrative synthetic value).

## Simplified thermal evaluator
The prototype uses:
`U = 1 / (R_substrate + thickness_m / lambda + R_lining + R_surface)`

This is only a teaching/demo calculation. It is not the production ThermalEngine and does not model every assembly detail, thermal bridge, climate condition, or boundary condition.

## Constraint
`wall_thickness_mm = 150 + insulation_thickness_mm + 15 <= 300`

## Algorithm
The script implements the core NSGA-II ideas:
- non-dominated sorting,
- crowding distance,
- tournament selection,
- crossover and mutation,
- elitist selection from parent + offspring populations.

## Interpretation
Do not select a single solution solely by the lowest U-value. Compare the Pareto solutions and make trade-offs explicit.
