import os
import re
import json
import time
import sqlite3
from pathlib import Path
from typing import Any, Literal, Optional

import chromadb
import requests
from pydantic import BaseModel, Field

from storage import ResilientEmbeddingFunction
from indexer import get_available_models


BASE_DIR = Path(__file__).resolve().parent
V3_DB_DEFAULT = str(BASE_DIR / "SpecSynth_Production_Catalogue_v3.0.sqlite")
CLUSTERS_DB_DEFAULT = str(BASE_DIR / "assembly_clusters.sqlite")
CHROMA_V3_DIR = str(BASE_DIR / "chroma_db_v3")
CHROMA_V3_COLLECTION = "v3_assemblies"


class V3RoutePlan(BaseModel):
    route: Literal["relational", "semantic", "hybrid"] = Field(
        description=(
            "'relational' for numeric/parametric filters (thickness, U-value, TLD, mass, fire resistance, manufacturer); "
            "'semantic' for conceptual/application/material descriptions (e.g. 'hotel party wall' or 'wood fibre external wall'); "
            "'hybrid' when combining parametric constraints with conceptual/application criteria."
        )
    )
    reasoning: str = Field(description="Brief explanation of why this retrieval route was chosen.")
    max_thickness_mm: Optional[float] = Field(default=None)
    min_thickness_mm: Optional[float] = Field(default=None)
    max_u_value: Optional[float] = Field(default=None)
    min_tld: Optional[float] = Field(default=None)
    max_mass_kg_m2: Optional[float] = Field(default=None)
    fire_resistance_contains: Optional[str] = Field(default=None)
    manufacturer_contains: Optional[str] = Field(default=None)
    assembly_class: Optional[str] = Field(default=None)
    semantic_query: Optional[str] = Field(default=None)


def _call_gemini(prompt: str, api_key: str, json_mode: bool = False, temperature: float = 0.0) -> str:
    models = get_available_models(api_key)
    priority = ["gemini-2.0-flash", "gemini-2.5-flash", "gemini-1.5-flash", "gemini-1.5-pro"]
    cascade = [m for m in priority if m in models] + [m for m in models if m not in priority]

    gen_cfg: dict[str, Any] = {"temperature": temperature}
    if json_mode:
        gen_cfg["responseMimeType"] = "application/json"

    payload = {"contents": [{"parts": [{"text": prompt}]}], "generationConfig": gen_cfg}
    headers = {"Content-Type": "application/json", "Connection": "close"}

    last_err: Optional[Exception] = None
    for model in cascade[:5]:
        url = f"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={api_key}"
        try:
            with requests.Session() as sess:
                res = sess.post(url, headers=headers, json=payload, timeout=(8, 25))
            if res.status_code == 200:
                txt = res.json()["candidates"][0]["content"]["parts"][0]["text"].strip()
                if json_mode:
                    if txt.startswith("```json"):
                        txt = txt.split("```json")[1].split("```")[0].strip()
                    elif txt.startswith("```"):
                        txt = txt.split("```")[1].split("```")[0].strip()
                return txt
            elif res.status_code == 429:
                last_err = Exception(f"HTTP 429 ({model})")
                continue
            else:
                last_err = Exception(f"HTTP {res.status_code} ({model}): {res.text[:200]}")
        except Exception as err:
            last_err = err
            continue
    if last_err:
        raise last_err
    raise RuntimeError("No Gemini models available.")


def heuristic_v3_plan(user_query: str) -> V3RoutePlan:
    q = user_query.strip()
    ql = q.lower()

    max_thk = min_thk = max_u = min_tld = max_mass = None
    fire_str = None

    m_thk = re.search(r"(?:thickness|thick|under|<=|max)\s*(?:<=|<|under|below|max)?\s*(\d+(?:\.\d+)?)\s*mm", ql)
    if m_thk:
        max_thk = float(m_thk.group(1))
    m_min_thk = re.search(r"(?:thickness|thick)\s*(?:>=|>|at least|min|over|above)\s*(\d+(?:\.\d+)?)\s*mm", ql)
    if m_min_thk:
        min_thk = float(m_min_thk.group(1))

    m_u = re.search(r"(?:u[\s_-]?value)\s*(?:<=|<|under|below|max)?\s*(\d+(?:\.\d+)?)", ql)
    if m_u:
        max_u = float(m_u.group(1))

    m_tld = re.search(r"(?:tld|sound|acoustic|db)\s*(?:>=|>|at least|min|above|over)?\s*(\d+(?:\.\d+)?)", ql)
    if m_tld:
        min_tld = float(m_tld.group(1))

    m_mass = re.search(r"(?:weight|mass)\s*(?:<=|<|under|below|max)?\s*(\d+(?:\.\d+)?)", ql)
    if m_mass:
        max_mass = float(m_mass.group(1))

    if re.search(r"\b(1\s*hour|60\s*min|fire[\s-]*rated|耐火)\b", ql):
        fire_str = "1 hour"

    has_numeric = any(x is not None for x in (max_thk, min_thk, max_u, min_tld, max_mass, fire_str))
    semantic_words = [
        "hotel", "apartment", "hospital", "school", "studio", "cinema", "shaft", "stairwell",
        "wood", "gypsum", "pir", "mineral wool", "glass wool", "stone wool", "external",
        "party wall", "partition", "timber", "brick", "concrete", "yoshino", "kingspan", "steico",
    ]
    has_sem = any(w in ql for w in semantic_words)

    if has_numeric and has_sem:
        route: Literal["relational", "semantic", "hybrid"] = "hybrid"
    elif has_numeric:
        route = "relational"
    else:
        route = "semantic"

    return V3RoutePlan(
        route=route,
        reasoning="Parsed parametric wall constraints and/or conceptual application context.",
        max_thickness_mm=max_thk,
        min_thickness_mm=min_thk,
        max_u_value=max_u,
        min_tld=min_tld,
        max_mass_kg_m2=max_mass,
        fire_resistance_contains=fire_str,
        semantic_query=q,
    )


class V3CatalogueEngine:
    """
    Read-only query & RAG engine over `SpecSynth_Production_Catalogue_v3.0.sqlite` + ChromaDB.
    """

    def __init__(
        self,
        db_path: str = V3_DB_DEFAULT,
        clusters_db_path: str = CLUSTERS_DB_DEFAULT,
        chroma_dir: str = CHROMA_V3_DIR,
        api_key: Optional[str] = None,
    ):
        self.db_path = db_path
        self.clusters_db_path = clusters_db_path
        self.chroma_dir = chroma_dir
        self.api_key = api_key or os.environ.get("GEMINI_API_KEY") or os.environ.get("GOOGLE_API_KEY")
        self.embedding_fn = ResilientEmbeddingFunction(api_key=self.api_key)
        self.client = chromadb.PersistentClient(path=self.chroma_dir)
        self.collection = self.client.get_or_create_collection(
            name=CHROMA_V3_COLLECTION,
            embedding_function=self.embedding_fn,
            metadata={"hnsw:space": "cosine"},
        )

    def _connect_ro(self) -> sqlite3.Connection:
        uri = f"file:{Path(self.db_path).as_posix()}?mode=ro"
        conn = sqlite3.connect(uri, uri=True)
        conn.row_factory = sqlite3.Row
        return conn

    def get_stats(self) -> dict[str, Any]:
        with self._connect_ro() as conn:
            assemblies_cnt = conn.execute("SELECT COUNT(*) FROM assemblies").fetchone()[0]
            products_cnt = conn.execute("SELECT COUNT(*) FROM products").fetchone()[0]
            variants_cnt = conn.execute("SELECT COUNT(*) FROM product_variants").fetchone()[0]
            mfg_cnt = conn.execute("SELECT COUNT(*) FROM manufacturers").fetchone()[0]
        return {
            "assemblies": int(assemblies_cnt),
            "products": int(products_cnt),
            "variants": int(variants_cnt),
            "manufacturers": int(mfg_cnt),
            "chroma_chunks": int(self.collection.count()),
            "db_path": self.db_path,
        }

    def fetch_all_assemblies_summary(self) -> list[dict[str, Any]]:
        """
        Loads all assemblies joined with manufacturer name and pivoted performance metrics.
        """
        with self._connect_ro() as conn:
            rows = conn.execute(
                """
                SELECT
                    a.assembly_id,
                    a.assembly_class,
                    a.assembly_name,
                    a.manufacturer_id,
                    m.manufacturer_name,
                    a.system_reference,
                    a.application,
                    a.description,
                    a.total_thickness_mm,
                    a.framing,
                    a.data_status,
                    a.notes
                FROM assemblies a
                LEFT JOIN manufacturers m ON a.manufacturer_id = m.manufacturer_id
                ORDER BY a.assembly_id ASC
                """
            ).fetchall()

            perf_rows = conn.execute(
                """
                SELECT assembly_id, metric, value, value_text, unit, value_type
                FROM assembly_performance
                """
            ).fetchall()

        perf_by_asm: dict[str, dict[str, Any]] = {}
        for pr in perf_rows:
            aid = pr["assembly_id"]
            bucket = perf_by_asm.setdefault(aid, {})
            metric = pr["metric"]
            val = pr["value"]
            val_txt = pr["value_text"]
            if metric == "U_value" and "u_value_W_m2K" not in bucket:
                bucket["u_value_W_m2K"] = val
            elif metric == "R_total" and "r_total_m2K_W" not in bucket:
                bucket["r_total_m2K_W"] = val
            elif metric == "sound_TLD" and "sound_tld_dB" not in bucket:
                bucket["sound_tld_dB"] = val
            elif metric == "sound_Rw_C_Ctr" and "sound_rw" not in bucket:
                bucket["sound_rw"] = val_txt or (str(val) if val is not None else None)
            elif metric == "mass_per_area" and "mass_kg_m2" not in bucket:
                bucket["mass_kg_m2"] = val
            elif metric == "fire_resistance" and "fire_resistance" not in bucket:
                bucket["fire_resistance"] = val_txt or (str(val) if val is not None else None)
            elif metric == "reaction_to_fire" and "reaction_to_fire" not in bucket:
                bucket["reaction_to_fire"] = val_txt or (str(val) if val is not None else None)

        cluster_by_asm: dict[str, dict[str, Any]] = {}
        if os.path.exists(self.clusters_db_path):
            with sqlite3.connect(self.clusters_db_path) as cconn:
                cconn.row_factory = sqlite3.Row
                for cr in cconn.execute(
                    "SELECT assembly_id, cluster_id, cluster_label, pca_1, pca_2 FROM assembly_clusters"
                ).fetchall():
                    cluster_by_asm[cr["assembly_id"]] = dict(cr)

        results: list[dict[str, Any]] = []
        for r in rows:
            d = dict(r)
            p = perf_by_asm.get(d["assembly_id"], {})
            c = cluster_by_asm.get(d["assembly_id"], {})
            d["u_value_W_m2K"] = p.get("u_value_W_m2K")
            d["r_total_m2K_W"] = p.get("r_total_m2K_W")
            d["sound_tld_dB"] = p.get("sound_tld_dB")
            d["sound_rw"] = p.get("sound_rw")
            d["mass_kg_m2"] = p.get("mass_kg_m2")
            d["fire_resistance"] = p.get("fire_resistance")
            d["reaction_to_fire"] = p.get("reaction_to_fire")
            d["cluster_id"] = c.get("cluster_id")
            d["cluster_label"] = c.get("cluster_label")
            d["pca_1"] = c.get("pca_1")
            d["pca_2"] = c.get("pca_2")
            results.append(d)
        return results

    def get_clusters(self) -> list[dict[str, Any]]:
        if not os.path.exists(self.clusters_db_path):
            return []
        with sqlite3.connect(self.clusters_db_path) as cconn:
            cconn.row_factory = sqlite3.Row
            return [
                dict(r)
                for r in cconn.execute(
                    "SELECT * FROM cluster_profiles ORDER BY cluster_id ASC"
                ).fetchall()
            ]

    def ensure_chroma_indexed(self, batch_size: int = 500) -> int:
        """
        Indexes all v3.0 assemblies into ChromaDB if not already indexed.
        Returns the total count of indexed assembly documents.
        """
        existing = self.collection.count()
        if existing >= 4000:
            return existing

        assemblies = self.fetch_all_assemblies_summary()
        if not assemblies:
            return 0

        docs: list[str] = []
        ids: list[str] = []
        metas: list[dict[str, Any]] = []

        for a in assemblies:
            aid = a["assembly_id"]
            text = (
                f"Assembly: {a.get('assembly_name') or aid} ({aid}) | "
                f"Cluster: [C{a.get('cluster_id')}] {a.get('cluster_label') or ''} | "
                f"Class: {a.get('assembly_class') or ''} | "
                f"Manufacturer: {a.get('manufacturer_name') or 'Generic/Computed'} | "
                f"Application: {a.get('application') or ''} | "
                f"Description: {a.get('description') or ''} | "
                f"Thickness: {a.get('total_thickness_mm')} mm | "
                f"U-value: {a.get('u_value_W_m2K')} | "
                f"Sound TLD: {a.get('sound_tld_dB')} | "
                f"Fire: {a.get('fire_resistance') or ''} | "
                f"Notes: {a.get('notes') or ''}"
            )
            ids.append(aid)
            docs.append(text)
            metas.append(
                {
                    "assembly_id": aid,
                    "assembly_class": a.get("assembly_class") or "",
                    "manufacturer": a.get("manufacturer_name") or "",
                    "data_status": a.get("data_status") or "",
                }
            )

        for start in range(0, len(ids), batch_size):
            end = start + batch_size
            self.collection.upsert(
                ids=ids[start:end],
                documents=docs[start:end],
                metadatas=metas[start:end],
            )
        return self.collection.count()

    def get_assembly_detail(self, assembly_id: str) -> Optional[dict[str, Any]]:
        with self._connect_ro() as conn:
            row = conn.execute(
                """
                SELECT a.*, m.manufacturer_name
                FROM assemblies a
                LEFT JOIN manufacturers m ON a.manufacturer_id = m.manufacturer_id
                WHERE a.assembly_id = ?
                """,
                (assembly_id,),
            ).fetchone()
            if not row:
                return None
            layers = conn.execute(
                "SELECT * FROM assembly_layers WHERE assembly_id = ? ORDER BY layer_index ASC",
                (assembly_id,),
            ).fetchall()
            perf = conn.execute(
                "SELECT * FROM assembly_performance WHERE assembly_id = ?",
                (assembly_id,),
            ).fetchall()
        d = dict(row)
        d["layers"] = [dict(l) for l in layers]
        d["performance"] = [dict(p) for p in perf]
        return d

    def plan_route(self, user_query: str, api_key: Optional[str] = None) -> V3RoutePlan:
        active_key = api_key or self.api_key
        if not active_key:
            return heuristic_v3_plan(user_query)

        schema_json = json.dumps(V3RoutePlan.model_json_schema(), indent=2)
        prompt = f"""
        Extract structured wall-assembly search constraints from this architect's query for SpecSynth v3.0.
        Return ONLY valid JSON matching:
        {schema_json}

        Rules:
        - Use 'relational' if purely numeric/parametric (thickness, U-value, TLD, mass, fire resistance).
        - Use 'semantic' if purely conceptual/application/material (e.g. 'wood fibre partition for schools').
        - Use 'hybrid' if both parametric limits and conceptual/material keywords are present.
        - Always set semantic_query to a clean descriptive search phrase.

        QUERY: {user_query}
        """
        try:
            raw = _call_gemini(prompt, api_key=active_key, json_mode=True, temperature=0.0)
            plan = V3RoutePlan.model_validate_json(raw)
            if not plan.semantic_query:
                plan.semantic_query = user_query
            return plan
        except Exception:
            return heuristic_v3_plan(user_query)

    def query(
        self,
        user_query: str,
        api_key: Optional[str] = None,
        top_k: int = 12,
    ) -> dict[str, Any]:
        self.ensure_chroma_indexed()
        active_key = api_key or self.api_key
        plan = self.plan_route(user_query, api_key=active_key)

        all_assemblies = self.fetch_all_assemblies_summary()
        by_id = {a["assembly_id"]: a for a in all_assemblies}

        # 1. Parametric filter over v3.0 assemblies
        filtered_ids: set[str] = set()
        has_parametric = any(
            x is not None
            for x in (
                plan.max_thickness_mm,
                plan.min_thickness_mm,
                plan.max_u_value,
                plan.min_tld,
                plan.max_mass_kg_m2,
                plan.fire_resistance_contains,
                plan.manufacturer_contains,
                plan.assembly_class,
            )
        )
        if has_parametric:
            for a in all_assemblies:
                if plan.max_thickness_mm is not None:
                    if a.get("total_thickness_mm") is None or a["total_thickness_mm"] > plan.max_thickness_mm:
                        continue
                if plan.min_thickness_mm is not None:
                    if a.get("total_thickness_mm") is None or a["total_thickness_mm"] < plan.min_thickness_mm:
                        continue
                if plan.max_u_value is not None:
                    if a.get("u_value_W_m2K") is None or a["u_value_W_m2K"] > plan.max_u_value:
                        continue
                if plan.min_tld is not None:
                    if a.get("sound_tld_dB") is None or a["sound_tld_dB"] < plan.min_tld:
                        continue
                if plan.max_mass_kg_m2 is not None:
                    if a.get("mass_kg_m2") is None or a["mass_kg_m2"] > plan.max_mass_kg_m2:
                        continue
                if plan.fire_resistance_contains:
                    fr = str(a.get("fire_resistance") or "").lower()
                    if plan.fire_resistance_contains.lower() not in fr:
                        continue
                if plan.manufacturer_contains:
                    mfg = str(a.get("manufacturer_name") or "").lower()
                    if plan.manufacturer_contains.lower() not in mfg:
                        continue
                if plan.assembly_class:
                    if str(a.get("assembly_class") or "").upper() != plan.assembly_class.upper():
                        continue
                filtered_ids.add(a["assembly_id"])

        # 2. Semantic ranking via ChromaDB
        sem_q = plan.semantic_query or user_query
        n_fetch = min(max(top_k * 5, 50), max(1, self.collection.count()))
        chroma_res = self.collection.query(query_texts=[sem_q], n_results=n_fetch)
        c_ids = (chroma_res.get("ids") or [[]])[0]
        c_dists = (chroma_res.get("distances") or [[]])[0]

        matched_walls: list[dict[str, Any]] = []
        seen: set[str] = set()

        if has_parametric:
            # Rank filtered SQL matches by semantic order first, then remaining filtered matches
            for cid, dist in zip(c_ids, c_dists):
                if cid in filtered_ids and cid not in seen:
                    seen.add(cid)
                    item = dict(by_id[cid])
                    item["similarity"] = round(max(0.0, 1.0 - float(dist)), 4)
                    matched_walls.append(item)
                    if len(matched_walls) >= top_k:
                        break
            if len(matched_walls) < top_k:
                for aid in filtered_ids:
                    if aid not in seen:
                        seen.add(aid)
                        matched_walls.append(dict(by_id[aid]))
                        if len(matched_walls) >= top_k:
                            break
        else:
            for cid, dist in zip(c_ids, c_dists):
                if cid in by_id and cid not in seen:
                    seen.add(cid)
                    item = dict(by_id[cid])
                    item["similarity"] = round(max(0.0, 1.0 - float(dist)), 4)
                    matched_walls.append(item)
                    if len(matched_walls) >= top_k:
                        break

        # 3. Synthesize concise answer
        if not matched_walls:
            answer = "No matching wall assemblies found in SpecSynth v3.0 for those constraints."
        elif active_key:
            compact = [
                {
                    "assembly_id": w["assembly_id"],
                    "assembly_name": w["assembly_name"],
                    "manufacturer": w.get("manufacturer_name"),
                    "total_thickness_mm": w.get("total_thickness_mm"),
                    "u_value_W_m2K": w.get("u_value_W_m2K"),
                    "sound_tld_dB": w.get("sound_tld_dB"),
                    "fire_resistance": w.get("fire_resistance"),
                    "data_status": w.get("data_status"),
                }
                for w in matched_walls[:8]
            ]
            try:
                answer = _call_gemini(
                    f"Summarize the top matching SpecSynth v3.0 wall assemblies for '{user_query}' concisely (cite assembly_id, thickness, U-value, TLD, fire rating):\n{json.dumps(compact, indent=2)}",
                    api_key=active_key,
                    json_mode=False,
                    temperature=0.1,
                )
            except Exception:
                answer = self._format_local_summary(matched_walls, plan.route)
        else:
            answer = self._format_local_summary(matched_walls, plan.route)

        return {
            "query": user_query,
            "route": plan.route,
            "routing_reasoning": plan.reasoning,
            "total_filtered": len(filtered_ids) if has_parametric else len(matched_walls),
            "count": len(matched_walls),
            "answer": answer,
            "assemblies": matched_walls,
        }

    @staticmethod
    def _format_local_summary(walls: list[dict[str, Any]], route: str) -> str:
        lines = [f"Found {len(walls)} matching assembly(s) via {route.upper()} search:"]
        for w in walls[:5]:
            thk = f"{w['total_thickness_mm']} mm" if w.get("total_thickness_mm") is not None else "N/A"
            uval = f"U={w['u_value_W_m2K']}" if w.get("u_value_W_m2K") is not None else "U=N/A"
            tld = f"TLD={w['sound_tld_dB']} dB" if w.get("sound_tld_dB") is not None else ""
            fire = w.get("fire_resistance") or ""
            extras = ", ".join(p for p in [thk, uval, tld, fire] if p)
            lines.append(f"• {w['assembly_name']} [{w['assembly_id']}] — {extras}")
        return "\n".join(lines)
