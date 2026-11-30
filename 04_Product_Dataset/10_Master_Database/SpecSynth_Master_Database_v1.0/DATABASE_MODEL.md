# Database model
The SQLite file is the queryable master store. JSON payload columns preserve source fields not yet promoted to typed columns.
Core relationships:
- products 1-to-many product_variants
- products/variants many-to-many sources through link tables
- EPD products and module records remain a separate preliminary partition
- actual manufacturer assemblies and synthetic scenarios remain distinct
- thermal_baseline is reference input; production ThermalEngine cross-checks must be recorded separately before relabelling.
