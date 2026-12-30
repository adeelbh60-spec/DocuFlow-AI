# DocuFlow AI — Intelligent Financial Document Processing SaaS

**DocuFlow AI** is an enterprise-grade intelligent document processing (IDP) platform built with **.NET 10 (ASP.NET Core Clean Architecture)**, **PostgreSQL**, **React 19 + TypeScript**, and **Multimodal Vision LLMs (`qwen/qwen3.8-27b` on Groq)**.

Businesses receive invoices, receipts, and purchase orders in diverse digital PDF and scanned image formats. Manual accounting data entry is slow and error-prone, while naive LLM wrappers silently trust hallucinated numbers. **DocuFlow AI** solves both problems by combining **multimodal structured AI extraction** with a **deterministic financial reconciliation engine**, **durable PostgreSQL background jobs**, and a **split-screen human-in-the-loop review workspace**.

---

## Key Features

- **Multimodal Document Ingestion:** Drag-and-drop upload for **PDF** (up to 5 pages), **PNG**, and **JPG/JPEG** (up to 10 MB) with magic-byte binary inspection, SHA-256 duplicate detection, and path-safe UUID storage outside the web root.
- **Hybrid PDF & Vision Pipeline:** Extracts layout-preserving horizontal lines from digital PDFs via `PdfPig` and rasterizes scanned/low-text PDF pages via `PDFtoImage` + `SkiaSharp` for multimodal vision inference.
- **Provider-Independent AI Engine:** Clean `IDocumentExtractionProvider` abstraction featuring `GroqExtractionProvider` (`qwen/qwen3.8-27b` with structured `json_object` output, rate-limit handling, and bounded JSON repair retries) plus `RecordedDemoExtractionProvider` for zero-cost offline/demo resilience.
- **Deterministic Business Validation Engine:** Independently reconciles `quantity × unit_price`, `sum(line_items) == subtotal`, and `subtotal + tax - discount == total` (with `±0.05` rounding tolerance), validates ISO 8601 dates and ISO 4217 currencies, and flags duplicate `(Supplier, InvoiceNumber)` pairs without ever silently overwriting raw AI outputs.
- **Durable Background Job Queue:** PostgreSQL-backed `extraction_jobs` queue using atomic `SELECT ... FOR UPDATE SKIP LOCKED` claiming, configurable worker concurrency, exponential retry backoff, and stale-lock recovery across restarts.
- **Split-Screen Human Review Workspace:** Interactive original PDF/image viewer (zoom, page navigation, download) paired with a React Hook Form + Zod editor that visually distinguishes **AI Extracted** vs. **Human Corrected** fields and records field-level JSON audit diffs while preserving the immutable raw AI JSON.
- **JSON & Formula-Safe CSV Export:** One-click accounting export with RFC-4180 escaping and spreadsheet formula-injection neutralization.
- **Ground-Truth AI Benchmarking Suite:** 12-invoice multi-currency PDF + PNG ground-truth dataset (`experiment/`) measuring **95.4% overall field accuracy** and **100.0% monetary reconciliation accuracy** on live Groq `qwen/qwen3.8-27b` vs. `73.1%` on a deterministic PDF-text baseline, visualized directly in the **AI Analytics** UI.

---

## System Architecture

![DocuFlow AI System Architecture](./docs/architecture-diagram.png)

```mermaid
flowchart LR
    UI["React 19 + Tailwind + shadcn/ui SPA"] -->|"REST / Multipart"| API["ASP.NET Core 10 API"]
    API --> APP["Application Use Cases & FluentValidation"]
    APP --> DOM["Domain Entities & Deterministic Invoice Validator"]
    APP --> DB[("PostgreSQL 17 (EF Core)")]
    APP --> FS["LocalDocumentStorage (UUID Storage)"]
    WK["Durable BackgroundService Worker"] -->|"FOR UPDATE SKIP LOCKED"| DB
    WK --> APP
    APP --> PIPE["PdfPig + PDFtoImage + SkiaSharp"]
    APP --> GROQ["Groq Multimodal API (qwen/qwen3.8-27b) / Recorded Demo"]
```

Detailed architectural diagrams and Architecture Decision Records (ADRs) are documented in [`docs/architecture.md`](./docs/architecture.md).

---

## Interface Tour

| Workspace View | Capabilities |
| :--- | :--- |
| **Operations Overview (`/`)** | Real-time KPIs (Processed, Approved, Needs Review, Failed), transparent Demo Mode disclosure banner, 7-day Recharts throughput chart, latency/token telemetry, and recent documents table. |
| **Upload Documents (`/upload`)** | Multi-file drag-and-drop uploader with client & magic-byte server validation, upload progress bars, and live background worker status polling. |
| **Documents Table (`/documents`)** | Searchable, filterable, sortable enterprise data table with pagination, duplicate/demo/human-edited badges, CSV export, retry, and delete controls. |
| **Split-Screen Review (`/documents/:id`)** | Left-pane zoomable PDF/image viewer + Right-pane editable invoice form, deterministic validation findings banner, `AI Extracted` vs `Human Corrected` tags, Audit Diff tab, and Immutable Raw AI JSON inspector. |
| **Processing History (`/history`)** | Execution telemetry across all processing attempts: timestamps, provider, model, duration (`ms`), token usage, and retry history. |
| **AI Analytics (`/analytics`)** | Separates operational processing success rate, validation clean rate, and measured ground-truth field-level benchmark accuracy charts. |

---

## Technology Stack

- **Backend:** C#, .NET 10, ASP.NET Core Web API, Entity Framework Core 10, PostgreSQL 17 (`Npgsql`), FluentValidation, `UglyToad.PdfPig`, `PDFtoImage`, `SkiaSharp`, `BackgroundService`, OpenAPI, OpenTelemetry.
- **Frontend:** React 19, TypeScript 6, Vite 8, Tailwind CSS v4, shadcn/ui patterns, React Router, TanStack Query, React Hook Form, Zod, Recharts, Lucide Icons.
- **AI & Evaluation:** Groq API (`qwen/qwen3.8-27b`), Python 3.12 ground-truth dataset generator & evaluator (`experiment/`).
- **Testing & DevOps:** xUnit + `WebApplicationFactory` integration tests, Vitest + React Testing Library, Playwright E2E specs, Docker & Docker Compose, GitHub Actions CI, Azure Container Apps Bicep (`minReplicas: 0`, `maxReplicas: 1`), Cloudflare Pages config.

---

## Quick Start (Docker Compose — Recommended)

### 1. Configure Environment
```bash
cp .env.example .env
```
- **Zero-Cost Demo Mode (No API Key Required):** Leave `GROQ_API_KEY` blank in `.env`. DocuFlow AI seeds 3 realistic synthetic PDF/PNG invoices with recorded extraction results and processes new uploads using its deterministic demo fallback.
- **Live Multimodal AI Mode:** Set `GROQ_API_KEY=gsk_...` in `.env` using a free Groq developer key to enable live `qwen/qwen3.8-27b` extraction (protected by a configurable daily quota of 25 live calls/day).

### 2. Launch the Complete Stack
```bash
docker compose up -d --build
```
- **Web SaaS Application:** http://localhost:3000
- **Backend Health Probe:** http://localhost:5000/api/health
- **OpenAPI JSON Spec:** http://localhost:5000/openapi/v1.json

### 3. Stop or Inspect Logs
```bash
docker compose logs -f
docker compose down   # Preserves PostgreSQL data & uploaded files in Docker volumes
```

---

## Local Development Without Docker

### Backend (.NET 10 + PostgreSQL)
```bash
dotnet restore DocuFlow.slnx
dotnet build DocuFlow.slnx
dotnet run --project src/DocuFlow.Api/DocuFlow.Api.csproj
```

### Frontend (Node 22+ / Vite)
```bash
cd src/web
npm install
npm run dev   # Starts http://localhost:5173 proxying /api -> http://localhost:5000
```

---

## Running Automated Tests & Benchmarks

```bash
# Backend unit, pipeline & full HTTP/SQLite integration tests (no Groq API key required)
dotnet test DocuFlow.slnx

# Frontend Vitest component tests, ESLint & production TypeScript bundle verification
cd src/web && npm run lint && npm run test && npm run build

# Playwright end-to-end browser workflow tests (against running stack on port 3000)
cd src/web && npx playwright test

# AI ground-truth dataset generation & evaluation (offline baseline or live Groq)
python3 experiment/generate_dataset.py
python3 experiment/evaluate.py --skip-live
```

---

## Documentation Index

- [System Architecture & ADRs](./docs/architecture.md)
- [REST API Reference](./docs/api.md)
- [Security, Prompt-Injection Defense & Privacy](./docs/security.md)
- [AI Evaluation & Ground-Truth Benchmarking](./docs/benchmarking.md)
- [Local & Cloud Deployment Master Guide](./docs/deployment.md)
  - [01 — Cloudflare Pages Frontend Deployment](./docs/deployment/01-cloudflare-pages-frontend.md)
  - [02 — Azure Container Apps Backend Deployment](./docs/deployment/02-azure-container-apps-backend.md)
  - [03 — Supabase PostgreSQL Configuration](./docs/deployment/03-supabase-postgresql.md)
  - [04 — Document File Storage (Local / Ephemeral)](./docs/deployment/04-object-storage.md)
  - [05 — Environment Variables & Secrets](./docs/deployment/05-environment-variables-and-secrets.md)
  - [06 — Domain & DNS Configuration](./docs/deployment/06-domain-and-dns.md)
  - [07 — Production Database Migrations](./docs/deployment/07-production-database-migrations.md)
  - [08 — Post-Deployment Verification](./docs/deployment/08-post-deployment-verification.md)
