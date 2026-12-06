"""SpecSynth AI.ver2 - web product search ("Not in the catalogue? Search manufacturer websites"), 2026-12-05.

Used by the Workflow pane's Results step through two routes that api.py (ver2) registers:

POST /api/web-product-search  {"query": "...", "api_key": "...", "max_pages": 3}
    1. Gemini with Google Search grounding finds manufacturer pages / datasheet PDFs for the product.
    2. Each page is fetched (HTML read with BeautifulSoup; a PDF is sent to Gemini as a file).
    3. Gemini extracts only values written in the document: thermal conductivity, thickness, reaction-to-fire
       class and density, each with a verbatim quote.
    4. For HTML pages the quote is searched in the fetched text. A quote that is not found makes that value
       CANNOT VERIFY. PDF quotes cannot be checked here (no PDF text library in the backend) and say so.
    Every result is PARTIALLY_VERIFIED (web) at best, never verified: it is a lead for review, not catalogue data.

POST /api/web-product-stage   {"candidate": {...one search result...}}
    Puts one result into the team's existing staging store (staging_extractions.db, status NEEDS_REVIEW),
    the same place the PDF import uses. Nothing enters the catalogue.

No new packages: requests + bs4 are already in the team environment. Gemini is called by REST like indexer.py.
"""
from __future__ import annotations

import base64
import json
import re
import time
from datetime import date
from typing import Any, Optional
from urllib.parse import urlparse

import requests

STATUS_WEB = "PARTIALLY_VERIFIED (web)"
MAX_BYTES = 15 * 1024 * 1024
MAX_TEXT = 40000
UA = {"User-Agent": "Mozilla/5.0 (compatible; SpecSynthAI-research/1.0; product datasheet lookup)"}

# field -> (unit, plausible range or None). Ranges only flag values; they never change them.
FIELDS = {
    "lambda_W_mK": ("W/(m·K)", (0.005, 3.0)),
    "thickness_mm": ("mm", (1.0, 1000.0)),
    "density_kg_m3": ("kg/m³", (5.0, 3000.0)),
    "reaction_to_fire_euroclass": ("", None),
}

_PRIORITY = ["gemini-2.5-flash", "gemini-2.0-flash", "gemini-2.5-flash-lite", "gemini-2.0-flash-lite"]


def _models(api_key: str) -> list[str]:
    try:
        from indexer import get_available_models  # team file, unchanged
        found = get_available_models(api_key)
    except Exception:
        found = []
    order = [m for m in _PRIORITY if m in found] + [m for m in found if m not in _PRIORITY and "flash" in m]
    return order or list(_PRIORITY[:2])


def _gemini(api_key: str, payload: dict, timeout: int = 60) -> dict:
    """POST generateContent through the model cascade. Returns the raw JSON of the first model that answers."""
    last = "no Gemini model answered"
    for model in _models(api_key)[:4]:
        url = f"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={api_key}"
        for _ in range(2):
            try:
                res = requests.post(url, json=payload, timeout=(8, timeout), headers={"Connection": "close"})
            except Exception as exc:
                last = f"{model}: {exc}"
                break
            if res.status_code == 200:
                data = res.json()
                data["_model"] = model
                return data
            last = f"HTTP {res.status_code} ({model}): {res.text[:200]}"
            if res.status_code == 503:
                time.sleep(1)
                continue
            if res.status_code in (400, 401, 403) and "API key" in res.text:
                raise RuntimeError("The Gemini API key was refused: " + res.text[:200])
            break
    raise RuntimeError(last)


def _text_of(data: dict) -> str:
    try:
        parts = data["candidates"][0]["content"]["parts"]
        return "".join(p.get("text", "") for p in parts).strip()
    except Exception:
        return ""


def _json_from(text: str) -> Any:
    t = text.strip()
    m = re.search(r"```(?:json)?\s*(.*?)```", t, re.S)
    if m:
        t = m.group(1).strip()
    if not t.startswith(("{", "[")):
        m = re.search(r"(\{.*\}|\[.*\])", t, re.S)
        if m:
            t = m.group(1)
    return json.loads(t)


# ------------------------------------------------------------------ 1. find pages

def find_pages(query: str, api_key: str) -> tuple[list[dict], list[str], str]:
    """Returns (candidates from the model's answer, grounded source URLs, model name)."""
    prompt = (
        "Find the official manufacturer web page or technical datasheet (PDF) for this construction product: "
        f"\"{query}\".\nPrefer the manufacturer's own website and its datasheet / declaration of performance. "
        "Answer with JSON only, no other text: "
        '{"candidates":[{"product_name":"...","manufacturer":"...","url":"https://..."}]} with at most 5 items. '
        "Only give URLs you found in the search results."
    )
    data = _gemini(api_key, {"contents": [{"parts": [{"text": prompt}]}], "tools": [{"google_search": {}}],
                             "generationConfig": {"temperature": 0.0}})
    cands: list[dict] = []
    try:
        parsed = _json_from(_text_of(data))
        items = parsed.get("candidates", []) if isinstance(parsed, dict) else parsed
        for c in items or []:
            if isinstance(c, dict) and str(c.get("url", "")).startswith("http"):
                cands.append({"product_name": str(c.get("product_name") or ""), "manufacturer": str(c.get("manufacturer") or ""),
                              "url": str(c["url"])})
    except Exception:
        pass
    grounded: list[str] = []
    try:
        for ch in data["candidates"][0].get("groundingMetadata", {}).get("groundingChunks", []):
            uri = (ch.get("web") or {}).get("uri")
            if uri and uri not in grounded:
                grounded.append(uri)
    except Exception:
        pass
    return cands, grounded, data.get("_model", "")


# ------------------------------------------------------------------ 2. fetch

def fetch(url: str) -> dict:
    """Downloads one page into memory (nothing is saved). Returns kind html/pdf, final url, text or bytes."""
    r = requests.get(url, headers=UA, timeout=(8, 25), stream=True, allow_redirects=True)
    r.raise_for_status()
    buf = bytearray()
    for chunk in r.iter_content(65536):
        buf.extend(chunk)
        if len(buf) > MAX_BYTES:
            raise RuntimeError("page larger than 15 MB")
    body = bytes(buf)
    ctype = (r.headers.get("Content-Type") or "").lower()
    final = r.url
    if body[:5] == b"%PDF-" or "application/pdf" in ctype:
        return {"kind": "pdf", "url": final, "bytes": body}
    from bs4 import BeautifulSoup
    soup = BeautifulSoup(body, "html.parser")
    for tag in soup(["script", "style", "noscript", "svg"]):
        tag.decompose()
    title = soup.title.get_text(" ", strip=True) if soup.title else ""
    text = re.sub(r"\s+", " ", soup.get_text(" ", strip=True))
    return {"kind": "html", "url": final, "title": title, "text": text}


# ------------------------------------------------------------------ 3. extract

_EXTRACT = (
    "You read a construction product document from a manufacturer. Product searched: \"{query}\".\n"
    "Return JSON only: {{\"product_name\":\"...\",\"manufacturer\":\"...\",\"category\":\"...\",\"values\":[{{"
    "\"field\":\"lambda_W_mK|thickness_mm|density_kg_m3|reaction_to_fire_euroclass\",\"value\":<number, or text for the fire class>,"
    "\"unit\":\"...\",\"condition\":\"e.g. for 80-250 mm, or declared value\",\"quote\":\"verbatim text from the document\"}}]}}\n"
    "Rules: only values that are written in this document. The quote must be copied exactly (at most 200 characters) "
    "and must contain the value. Thermal conductivity in W/(m·K) (0.035, not 35 mW). If the document has several "
    "lambda values for thickness ranges, give one entry per range. If the document is not about this product, "
    "return \"values\": []. Category: one short phrase such as 'Thermal Insulation / Board'."
)


def extract(page: dict, query: str, api_key: str) -> dict:
    prompt = _EXTRACT.format(query=query.replace('"', "'"))
    if page["kind"] == "pdf":
        parts = [{"inline_data": {"mime_type": "application/pdf", "data": base64.b64encode(page["bytes"]).decode("ascii")}},
                 {"text": prompt}]
    else:
        parts = [{"text": prompt + "\n\nDOCUMENT (web page text):\n" + page["text"][:MAX_TEXT]}]
    data = _gemini(api_key, {"contents": [{"parts": parts}],
                             "generationConfig": {"responseMimeType": "application/json", "temperature": 0.0}}, timeout=90)
    out = _json_from(_text_of(data))
    return out if isinstance(out, dict) else {}


def _norm(s: str) -> str:
    s = (s or "").lower().replace(" ", " ").replace("λ", "lambda").replace(",", ".")
    s = re.sub(r"[‐-―]", "-", s)
    return re.sub(r"\s+", " ", s).strip()


def _num_in(value: Any, quote: str) -> bool:
    if isinstance(value, (int, float)):
        q = _norm(quote)
        for fmt in ("{:g}", "{:.3f}", "{:.2f}", "{:.1f}", "{:.0f}"):
            s = fmt.format(float(value))
            if s in q or s.lstrip("0") in q:
                return True
        return False
    return _norm(str(value)) in _norm(quote)


def check_values(raw: dict, page: dict) -> list[dict]:
    """Keeps known fields, tags each value with its quote check. Never edits a value."""
    out = []
    for v in raw.get("values") or []:
        if not isinstance(v, dict) or v.get("field") not in FIELDS:
            continue
        field = v["field"]
        unit, rng = FIELDS[field]
        value = v.get("value")
        if field != "reaction_to_fire_euroclass":
            try:
                value = float(str(value).replace(",", "."))
            except Exception:
                continue
        quote = str(v.get("quote") or "")[:300]
        notes = []
        if page["kind"] == "html":
            found = bool(quote) and _norm(quote) in _norm(page["text"])
            check = "quote found in the page" if found else "quote NOT found in the page"
        else:
            found = None
            check = "quote not machine-checked (PDF)"
        if quote and not _num_in(value, quote):
            notes.append("the value is not visible in the quote")
        if rng and isinstance(value, float) and not (rng[0] <= value <= rng[1]):
            notes.append(f"outside the usual range {rng[0]}-{rng[1]} {unit}")
        status = "CANNOT VERIFY" if (found is False or not quote or notes) else STATUS_WEB
        out.append({"field": field, "value": value, "unit": v.get("unit") or unit, "condition": str(v.get("condition") or ""),
                    "quote": quote, "quote_check": check, "notes": notes, "status": status})
    return out


# ------------------------------------------------------------------ public

def search(query: str, api_key: str, max_pages: int = 3) -> dict:
    query = (query or "").strip()
    if not query:
        raise ValueError("Type a product name first.")
    cands, grounded, model = find_pages(query, api_key)
    urls: list[tuple[str, dict]] = [(c["url"], c) for c in cands] + [(u, {}) for u in grounded]
    results, skipped, seen = [], [], set()
    for url, hint in urls:
        if len(results) >= max(1, min(int(max_pages or 3), 5)):
            break
        try:
            page = fetch(url)
        except Exception as exc:
            skipped.append({"url": url, "reason": f"could not open: {str(exc)[:120]}"})
            continue
        if page["url"] in seen:
            continue
        seen.add(page["url"])
        try:
            raw = extract(page, query, api_key)
        except Exception as exc:
            skipped.append({"url": page["url"], "reason": f"extraction failed: {str(exc)[:120]}"})
            continue
        values = check_values(raw, page)
        if not values:
            skipped.append({"url": page["url"], "reason": "no product values found on this page"})
            continue
        results.append({
            "product_name": str(raw.get("product_name") or hint.get("product_name") or query),
            "manufacturer": str(raw.get("manufacturer") or hint.get("manufacturer") or ""),
            "category": str(raw.get("category") or "Needs Review"),
            "url": page["url"], "domain": urlparse(page["url"]).netloc, "document_kind": page["kind"],
            "page_title": page.get("title", ""),
            "values": values,
            "status": STATUS_WEB,
            "accessed": date.today().isoformat(),
        })
    return {"query": query, "model": model, "results": results, "skipped": skipped, "status_rule":
            "Web values are at most PARTIALLY_VERIFIED. They are leads for review, not catalogue data."}


def stage(candidate: dict, staging_store) -> dict:
    """Writes one web result into the team staging store (NEEDS_REVIEW). Returns the store's record."""
    if not isinstance(candidate, dict) or not candidate.get("url") or not candidate.get("values"):
        raise ValueError("A search result with a URL and values is needed.")
    attrs: dict[str, Any] = {"_origin": "ver2 web product search", "_status": STATUS_WEB, "_source_url": candidate["url"]}
    for i, v in enumerate(candidate["values"]):
        attrs[f"{v.get('field')}#{i + 1}"] = {k: v.get(k) for k in ("value", "unit", "condition", "quote", "quote_check", "status", "notes")}
    citation = " | ".join(f"{v.get('field')}={v.get('value')} {v.get('unit', '')}: \"{v.get('quote', '')}\"" for v in candidate["values"])
    return staging_store.upsert_staged_product(
        product_name=str(candidate.get("product_name") or "Web product"),
        manufacturer=candidate.get("manufacturer") or None,
        model_number=None,
        category=str(candidate.get("category") or "Needs Review") or "Needs Review",
        product_type="web search result",
        attributes=attrs,
        source_file=str(candidate["url"]),
        source_citation=citation[:4000],
        source_access_date=str(candidate.get("accessed") or date.today().isoformat()),
        extraction_confidence=None,
        category_confidence=None,
    )
