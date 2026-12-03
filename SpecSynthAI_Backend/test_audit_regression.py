import os
import shutil
import tempfile
from starlette.testclient import TestClient

from staging_store import StagingStore
from v3_engine import V3CatalogueEngine
import api as v3_api


def run_regression_suite() -> None:
    tmp = tempfile.mkdtemp(prefix="specsynth_audit_reg_")
    try:
        stg = StagingStore(
            db_path=os.path.join(tmp, "stg.db"),
            chroma_path=os.path.join(tmp, "stg_chroma"),
        )
        eng = V3CatalogueEngine(staging_store=stg)
        eng.ensure_chroma_indexed()
        v3_api.staging_storage = stg
        v3_api.v3_engine = eng
        client = TestClient(v3_api.app)

        # T01: /health & exact ChromaDB index counts
        h = client.get("/health").json()
        assert h["status"] == "ok"
        assert h["v3_stats"]["assemblies"] == 4984
        assert h["v3_stats"]["products"] == 255
        assert h["v3_stats"]["chroma_chunks"] == 4984
        assert h["v3_stats"]["chroma_product_chunks"] == 255

        # T02: External wall insulation query
        t02 = client.post(
            "/api/query",
            json={"query": "high performance external wall insulation", "top_k": 5},
        ).json()
        assert t02["count"] == 5 and len(t02["assemblies"]) == 5
        assert "**" not in t02["answer"]

        # T03: Assembly detail with resolved readable layer material descriptions
        t03 = client.get(
            "/api/assemblies/CMP_V15_T3_MASONRY_EXTERNAL_INSULATION_C822BFF4D003"
        ).json()
        assert len(t03["layers"]) == 3
        assert all(l.get("material_description") for l in t03["layers"])

        # T05: Plumbing fixture query MUST return 0 wall assemblies & unsupported_category
        t05 = client.post(
            "/api/query",
            json={"query": "single handle faucet plumbing fixture", "top_k": 5},
        ).json()
        assert t05["route"] == "unsupported_category", f"Unexpected route: {t05['route']}"
        assert t05["count"] == 0 and len(t05["assemblies"]) == 0

        # Product-level search test
        tp = client.post(
            "/api/query",
            json={"query": "Kingspan Kooltherm lambda <= 0.025", "top_k": 5},
        ).json()
        assert tp["count"] >= 1
        assert tp["assemblies"][0]["assembly_class"] == "PRODUCT"

        # Staging deduplication + category isolation test for TOTO faucet
        s1 = stg.upsert_staged_product(
            product_name="GS Single-Handle Faucet",
            manufacturer="TOTO",
            model_number="TLG03301U",
            category="Plumbing Fixture",
            product_type="Single-handle lavatory faucet",
            attributes={"flow_rate_gpm": "1.2 GPM", "valve_cartridge_type": "Ceramic disc"},
            source_file="TOTO_Faucet.pdf",
            source_citation="Page 1",
            source_access_date="2026-12-03",
            extraction_confidence=0.95,
            category_confidence=0.98,
        )
        s2 = stg.upsert_staged_product(
            product_name="GS Single-Handle Faucet",
            manufacturer="TOTO",
            model_number="TLG03301U",
            category="Plumbing Fixture",
            product_type="Single-handle lavatory faucet",
            attributes={"flow_rate_gpm": "1.2 GPM", "valve_cartridge_type": "Ceramic disc"},
            source_file="TOTO_Faucet.pdf",
            source_citation="Page 1",
            source_access_date="2026-12-03",
            extraction_confidence=0.95,
            category_confidence=0.98,
        )
        assert s1["staged_id"] == s2["staged_id"]

        t05_stg = client.post(
            "/api/query",
            json={"query": "single handle faucet plumbing fixture", "top_k": 5},
        ).json()
        assert t05_stg["route"] == "staging_match" and t05_stg["count"] == 1
        assert t05_stg["assemblies"][0]["assembly_class"] == "STAGED_PLUMBING_FIXTURE"

        print(
            "ALL AUDIT REGRESSION TESTS PASSED:",
            {
                "T01_assemblies_indexed": h["v3_stats"]["chroma_chunks"],
                "T01_products_indexed": h["v3_stats"]["chroma_product_chunks"],
                "T02_count": t02["count"],
                "T03_layer1": t03["layers"][0]["material_description"],
                "T05_empty_route": t05["route"],
                "T05_staged_route": t05_stg["route"],
                "product_hits": tp["count"],
            },
        )
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    run_regression_suite()
