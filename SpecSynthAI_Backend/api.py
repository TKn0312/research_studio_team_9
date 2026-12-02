import os
import base64
from pathlib import Path

from starlette.applications import Starlette
from starlette.middleware.cors import CORSMiddleware
from starlette.requests import Request
from starlette.responses import JSONResponse
from starlette.routing import Route

from v3_engine import V3CatalogueEngine
from storage import StorageManager
from indexer import SpecIndexer


BASE_DIR = Path(__file__).resolve().parent
v3_engine = V3CatalogueEngine()
staging_storage = StorageManager(
    db_path=str(BASE_DIR / "staging_extractions.db"),
    chroma_path=str(BASE_DIR / "chroma_db_staging"),
)
staging_indexer = SpecIndexer(storage=staging_storage)


async def health(request: Request) -> JSONResponse:
    return JSONResponse({"status": "ok", "v3_stats": v3_engine.get_stats()})


async def query_v3(request: Request) -> JSONResponse:
    try:
        body = await request.json()
    except Exception:
        return JSONResponse({"error": "Invalid JSON body."}, status_code=400)

    user_q = (body.get("query") or "").strip()
    if not user_q:
        return JSONResponse({"error": "Missing 'query' field."}, status_code=400)

    api_key = (body.get("api_key") or "").strip() or os.environ.get("GEMINI_API_KEY")
    top_k = int(body.get("top_k") or 12)
    result = v3_engine.query(user_q, api_key=api_key, top_k=top_k)
    return JSONResponse(result)


async def list_clusters(request: Request) -> JSONResponse:
    return JSONResponse({"clusters": v3_engine.get_clusters()})


async def get_assembly(request: Request) -> JSONResponse:
    aid = request.path_params["assembly_id"]
    detail = v3_engine.get_assembly_detail(aid)
    if not detail:
        return JSONResponse({"error": f"Assembly '{aid}' not found."}, status_code=404)
    return JSONResponse(detail)


async def ingest_pdf_endpoint(request: Request) -> JSONResponse:
    try:
        body = await request.json()
    except Exception:
        return JSONResponse({"error": "Invalid JSON body."}, status_code=400)

    filename = (body.get("filename") or "cutsheet.pdf").strip()
    b64_data = body.get("pdf_base64") or ""
    api_key = (body.get("api_key") or "").strip() or os.environ.get("GEMINI_API_KEY")
    extract_images = bool(body.get("extract_images", False))

    if not b64_data:
        return JSONResponse({"error": "Missing 'pdf_base64'."}, status_code=400)
    if not api_key:
        return JSONResponse({"error": "Google AI Studio API Key is required for PDF extraction."}, status_code=400)

    try:
        pdf_bytes = base64.b64decode(b64_data)
        res = staging_indexer.ingest_pdf(
            pdf_source=pdf_bytes,
            source_name=filename,
            api_key=api_key,
            extract_images=extract_images,
        )
        return JSONResponse({"status": "ok", "extracted": res})
    except Exception as exc:
        return JSONResponse({"error": str(exc)}, status_code=500)


app = Starlette(
    routes=[
        Route("/health", health, methods=["GET"]),
        Route("/api/clusters", list_clusters, methods=["GET"]),
        Route("/api/query", query_v3, methods=["POST"]),
        Route("/api/assemblies/{assembly_id:str}", get_assembly, methods=["GET"]),
        Route("/api/ingest-pdf", ingest_pdf_endpoint, methods=["POST"]),
    ]
)

app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_methods=["*"],
    allow_headers=["*"],
)


if __name__ == "__main__":
    import uvicorn

    v3_engine.ensure_chroma_indexed()
    uvicorn.run(app, host="127.0.0.1", port=8000)
