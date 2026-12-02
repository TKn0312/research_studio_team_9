# SpecSynth AI — Python RAG & Extraction Backend

Local REST service powering the **AI Spec Assistant** tab inside the `SpecSynthAI` Revit 2027 add-in.

## What It Provides
- **Read-Only v3.0 Catalogue Search (`POST /api/query`)**: Hybrid parametric (thickness, U-value, TLD, fire resistance) + ChromaDB semantic search over `SpecSynth_Production_Catalogue_v3.0.sqlite` (4,984 assemblies, 255 products, 2,206 variants).
- **Assembly Layer & Performance Details (`GET /api/assemblies/{assembly_id}`)**: Returns full layer-by-layer buildup and performance metrics.
- **PDF Cutsheet Extraction (`POST /api/ingest-pdf`)**: Parses new PDF cutsheets with IBM Docling + Google Gemini into `staging_extractions.db` without modifying the authoritative v3.0 database.

## Setup (if not using the pre-configured `.venv`)
```powershell
python -m venv .venv
.\.venv\Scripts\pip.exe install -r requirements.txt
```

## Running Standalone
The Revit **AI Spec Assistant** pane can launch `api.py` automatically via **Start AI Backend**, or you can start it manually:
```powershell
python api.py
```
The service listens on `http://127.0.0.1:8000` (`GET /health`).
