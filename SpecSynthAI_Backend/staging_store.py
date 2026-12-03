import hashlib
import json
import sqlite3
from pathlib import Path
from typing import Any, Optional

import chromadb

from storage import ResilientEmbeddingFunction


BASE_DIR = Path(__file__).resolve().parent
STAGING_DB_DEFAULT = str(BASE_DIR / "staging_extractions.db")
STAGING_CHROMA_DEFAULT = str(BASE_DIR / "chroma_db_staging")
STAGING_COLLECTION = "staged_products"


class StagingStore:
    """
    Category-agnostic staging database for newly extracted PDF cutsheets.
    Separates raw extractions (`EXTRACTED` / `NEEDS_REVIEW`) from the
    authoritative v3.0 production catalogue.
    """

    def __init__(
        self,
        db_path: str = STAGING_DB_DEFAULT,
        chroma_path: str = STAGING_CHROMA_DEFAULT,
        api_key: Optional[str] = None,
    ):
        self.db_path = db_path
        self.chroma_path = chroma_path
        self._init_db()

        self.embedding_fn = ResilientEmbeddingFunction(api_key=api_key)
        self.client = chromadb.PersistentClient(path=self.chroma_path)
        self.collection = self.client.get_or_create_collection(
            name=STAGING_COLLECTION,
            embedding_function=self.embedding_fn,
            metadata={"hnsw:space": "cosine"},
        )

    def _connect(self) -> sqlite3.Connection:
        conn = sqlite3.connect(self.db_path)
        conn.row_factory = sqlite3.Row
        return conn

    def _init_db(self) -> None:
        with self._connect() as conn:
            conn.executescript(
                """
                CREATE TABLE IF NOT EXISTS staged_products (
                    id TEXT PRIMARY KEY,
                    product_name TEXT NOT NULL,
                    manufacturer TEXT,
                    model_number TEXT,
                    category TEXT NOT NULL,
                    product_type TEXT,
                    attributes_json TEXT NOT NULL,
                    source_file TEXT NOT NULL,
                    source_citation TEXT,
                    source_access_date TEXT,
                    extraction_confidence REAL,
                    category_confidence REAL,
                    verification_status TEXT NOT NULL DEFAULT 'NEEDS_REVIEW',
                    training_eligible INTEGER NOT NULL DEFAULT 0,
                    raw_markdown TEXT,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
                );

                CREATE INDEX IF NOT EXISTS idx_staged_cat ON staged_products(category);
                CREATE INDEX IF NOT EXISTS idx_staged_mfg ON staged_products(manufacturer);
                """
            )

    @staticmethod
    def make_dedup_id(manufacturer: Optional[str], model: Optional[str], product_name: str, source_file: str) -> str:
        """Stable deduplication key based on manufacturer + model/name + source filename."""
        key_str = "|".join(
            [
                (manufacturer or "unknown").strip().lower(),
                (model or product_name or "unknown").strip().lower(),
                Path(source_file).name.strip().lower(),
            ]
        )
        digest = hashlib.sha256(key_str.encode("utf-8")).hexdigest()[:12].upper()
        return f"STG_{digest}"

    def upsert_staged_product(
        self,
        product_name: str,
        manufacturer: Optional[str],
        model_number: Optional[str],
        category: str,
        product_type: Optional[str],
        attributes: dict[str, Any],
        source_file: str,
        source_citation: Optional[str],
        source_access_date: Optional[str],
        extraction_confidence: Optional[float],
        category_confidence: Optional[float],
        raw_markdown: Optional[str] = None,
    ) -> dict[str, Any]:
        if not category or not category.strip():
            raise ValueError("Category cannot be empty; uncertain categories must be marked 'Needs Review'.")

        stg_id = self.make_dedup_id(manufacturer, model_number, product_name, source_file)
        attr_json = json.dumps(attributes, ensure_ascii=False)
        status = "NEEDS_REVIEW"

        with self._connect() as conn:
            conn.execute(
                """
                INSERT INTO staged_products (
                    id, product_name, manufacturer, model_number, category, product_type,
                    attributes_json, source_file, source_citation, source_access_date,
                    extraction_confidence, category_confidence, verification_status,
                    training_eligible, raw_markdown
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, ?)
                ON CONFLICT(id) DO UPDATE SET
                    product_name = excluded.product_name,
                    manufacturer = excluded.manufacturer,
                    model_number = excluded.model_number,
                    category = excluded.category,
                    product_type = excluded.product_type,
                    attributes_json = excluded.attributes_json,
                    source_citation = excluded.source_citation,
                    source_access_date = excluded.source_access_date,
                    extraction_confidence = excluded.extraction_confidence,
                    category_confidence = excluded.category_confidence,
                    raw_markdown = excluded.raw_markdown,
                    created_at = CURRENT_TIMESTAMP
                """,
                (
                    stg_id,
                    product_name,
                    manufacturer,
                    model_number,
                    category,
                    product_type,
                    attr_json,
                    source_file,
                    source_citation,
                    source_access_date,
                    extraction_confidence,
                    category_confidence,
                    status,
                    raw_markdown,
                ),
            )

        embed_doc = (
            f"Product: {product_name} | Manufacturer: {manufacturer or 'Unknown'} | "
            f"Model: {model_number or 'N/A'} | Category: {category} | Type: {product_type or ''} | "
            f"Attributes: {attr_json[:1200]}"
        )
        self.collection.upsert(
            ids=[stg_id],
            documents=[embed_doc],
            metadatas=[
                {
                    "staged_id": stg_id,
                    "category": category,
                    "manufacturer": manufacturer or "",
                    "verification_status": status,
                }
            ],
        )

        return {
            "staged_id": stg_id,
            "product_name": product_name,
            "manufacturer": manufacturer,
            "model_number": model_number,
            "category": category,
            "product_type": product_type,
            "attributes": attributes,
            "source_file": source_file,
            "source_citation": source_citation,
            "verification_status": status,
        }

    def search_staged(self, query: str, category: Optional[str] = None, top_k: int = 5) -> list[dict[str, Any]]:
        total = self.collection.count()
        if total == 0 or not query.strip():
            return []

        kwargs: dict[str, Any] = {
            "query_texts": [query],
            "n_results": min(top_k, total),
        }
        if category:
            kwargs["where"] = {"category": category}

        try:
            res = self.collection.query(**kwargs)
        except Exception:
            return []

        ids = (res.get("ids") or [[]])[0]
        dists = (res.get("distances") or [[]])[0]
        if not ids:
            return []

        placeholders = ",".join("?" for _ in ids)
        with self._connect() as conn:
            rows = conn.execute(
                f"SELECT * FROM staged_products WHERE id IN ({placeholders})",
                tuple(ids),
            ).fetchall()
        by_id = {r["id"]: dict(r) for r in rows}

        hits = []
        for sid, dist in zip(ids, dists):
            if sid in by_id:
                row = by_id[sid]
                row.pop("raw_markdown", None)
                row["attributes"] = json.loads(row.pop("attributes_json", "{}"))
                row["similarity"] = round(max(0.0, 1.0 - float(dist)), 4)
                hits.append(row)
        return hits
