import sqlite3
from pathlib import Path

DB = Path(r"D:\02_LEARNING\02_Masters_IAAC_AI_Architecture\10-Term_01\03-Research Studio\SpecSynth_AI\02_RevitPlugin\SpecSynthAI\SpecSynthAI\Data\Catalogue\SpecSynth_Production_Catalogue_v3.0.1_CONSOLIDATED.sqlite")

if not DB.exists():
    raise FileNotFoundError(f"Database not found: {DB}")

con = sqlite3.connect(f"file:{DB}?mode=ro", uri=True)
con.row_factory = sqlite3.Row

def show(title, sql):
    print(f"\n{'=' * 70}\n{title}\n{'=' * 70}")
    for row in con.execute(sql):
        print(dict(row))

print("DATABASE:", DB)
print("SIZE:", DB.stat().st_size, "bytes")

show("INTEGRITY CHECK", "PRAGMA integrity_check")
show("FOREIGN KEY CHECK", "PRAGMA foreign_key_check")

show(
    "SCHEMA VERSION",
    "SELECT * FROM schema_info"
)

show(
    "TECHNICAL PROPERTY NAMES AND LEVELS",
    """
    SELECT property_name, property_level,
           COUNT(*) AS records
    FROM technical_properties
    WHERE valid_to IS NULL AND superseded_by IS NULL
    GROUP BY property_name, property_level
    ORDER BY property_name, property_level
    """
)

show(
    "PROPERTY VERIFICATION STATUSES",
    """
    SELECT property_name, verification_status,
           COUNT(*) AS records
    FROM technical_properties
    WHERE valid_to IS NULL AND superseded_by IS NULL
    GROUP BY property_name, verification_status
    ORDER BY property_name, verification_status
    """
)

show(
    "VARIANT STATUS COUNTS",
    """
    SELECT variant_status, COUNT(*) AS records
    FROM product_variants
    GROUP BY variant_status
    ORDER BY variant_status
    """
)

show(
    "PRODUCT DATA STATUS COUNTS",
    """
    SELECT data_status, COUNT(*) AS records
    FROM products
    GROUP BY data_status
    ORDER BY data_status
    """
)

show(
    "VARIANT-OWNED THICKNESS PROPERTIES",
    """
    SELECT property_name, property_value, numeric_value,
           unit, verification_status, property_record_id
    FROM technical_properties
    WHERE property_level = 'VARIANT'
      AND LOWER(property_name) LIKE '%thickness%'
    LIMIT 30
    """
)

show(
    "VARIANT-OWNED THERMAL CONDUCTIVITY",
    """
    SELECT property_name, property_value, numeric_value,
           unit, verification_status, evidence_class,
           property_record_id
    FROM technical_properties
    WHERE property_level = 'VARIANT'
      AND (
          LOWER(property_name) LIKE '%conductivity%'
          OR LOWER(property_name) LIKE '%lambda%'
      )
    LIMIT 30
    """
)

show(
    "EVIDENCE LINK COUNTS",
    """
    SELECT link_basis, verification_status,
           COUNT(*) AS links
    FROM property_source_links
    GROUP BY link_basis, verification_status
    ORDER BY link_basis, verification_status
    """
)

con.close()
print("\nAUDIT FINISHED — database opened read-only.")