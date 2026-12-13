"""Manufacturer document of one catalogue product (ver2, 2026-12-13). Read-only.

For the Fix dialog's "Best options" list (user: "for the list, when clicking, show the pdf catalogue information"):
the catalogue optimiser's options carry a product_id; this returns that product's source documents from the
production catalogue (sources linked to its technical properties via property_source_links), most-cited first.
"""

from __future__ import annotations

import sqlite3
from pathlib import Path

_Q = """
SELECT s.source_id, s.source_name, s.source_type, s.source_url, s.document_title, s.issuing_organisation,
       s.url_check_status, COUNT(*) AS n
FROM technical_properties t
JOIN property_source_links l ON l.property_record_id = t.property_record_id
JOIN sources s ON s.source_id = l.source_id
WHERE t.product_id = ? OR t.variant_id IN (SELECT variant_id FROM product_variants WHERE product_id = ?)
GROUP BY s.source_id
ORDER BY n DESC
"""


def product_source(db: str, product_id: str) -> dict | None:
    con = sqlite3.connect(f"file:{Path(db).as_posix()}?mode=ro", uri=True)
    try:
        p = con.execute("SELECT p.product_id, p.product_name, p.data_status, m.manufacturer_name FROM products p "
                        "LEFT JOIN manufacturers m ON m.manufacturer_id = p.manufacturer_id WHERE p.product_id = ?",
                        (product_id,)).fetchone()
        if p is None:
            return None
        rows = con.execute(_Q, (product_id, product_id)).fetchall()
    finally:
        con.close()
    return {
        "product_id": p[0], "product_name": p[1] or p[0], "data_status": p[2] or "", "manufacturer": p[3] or "",
        "sources": [{"source_id": r[0], "source_name": r[1] or "", "source_type": r[2] or "", "source_url": r[3] or "",
                     "document_title": r[4] or "", "issued_by": r[5] or "", "url_check_status": r[6] or "",
                     "properties_cited": r[7]} for r in rows],
    }
