# DocuFlow AI — System Architecture & Engineering Decisions

## 1. High-Level Architecture

![DocuFlow AI System Architecture](./architecture-diagram.png)

DocuFlow AI is designed as a **Modular Monolith following Clean Architecture** principles. It separates core financial document domain rules from persistence, file storage, and multimodal LLM provider implementations while avoiding premature microservice operational overhead.

```mermaid
flowchart LR
    subgraph Client["React 19 + TypeScript SaaS Frontend"]
        UI["Dashboard / Upload / Split-Screen Review / Analytics"]
    end

    subgraph API["ASP.NET Core (.NET 10) Web API"]
        MW["Rate Limiter + Exception Handler + Security Headers"]
        CTRL["Documents & Dashboard Controllers"]
    end

    subgraph App["Application Layer"]
        UC["Use Cases (Upload, Process, Review, Retry, Export)"]
        VAL["FluentValidation Boundary Validators"]
    end

    subgraph Domain["Domain Layer"]
        ENT["Document / ExtractionResult / Invoice / ExtractionJob"]
        BIZ["InvoiceBusinessValidator (Deterministic Math & Date Rules)"]
    end

    subgraph Infra["Infrastructure Layer"]
        WK["ExtractionWorkerService (BackgroundService)"]
        PDF["PdfPig + PDFtoImage + SkiaSharp Pipeline"]
        AI["AdaptiveProvider -> Groq (qwen/qwen3.8-27b) / RecordedDemo"]
        STORE["LocalDocumentStorage (Path-Safe UUID Storage)"]
        DB[("PostgreSQL 17 (EF Core + FOR UPDATE SKIP LOCKED)")]
    end

    UI -->|"HTTPS REST / JSON & Multipart"| MW --> CTRL --> UC
    UC --> VAL
    UC --> ENT
    UC --> BIZ
    UC --> STORE
    UC --> DB
    WK -->|"Polls & Atomically Claims Jobs"| DB
    WK --> UC
    UC --> PDF
    UC --> AI
```

---

## 2. Layer Responsibilities

| Layer | Project | Responsibilities | Dependencies |
| :--- | :--- | :--- | :--- |
| **Domain** | `DocuFlow.Domain` | Core entities (`Document`, `Invoice`, `InvoiceLineItem`, `ExtractionResult`, `ExtractionJob`, `ProcessingAttempt`, `AuditEntry`), enums, value objects (`PartyInfo`), and deterministic financial reconciliation rules (`InvoiceBusinessValidator`). | None (Zero infrastructure dependencies) |
| **Application** | `DocuFlow.Application` | Business workflows (`UploadDocumentUseCase`, `ProcessDocumentUseCase`, `ReviewExtractionUseCase`, `RetryExtractionUseCase`, `ExportExtractionUseCase`, etc.), DTOs, FluentValidation boundary validators, and provider abstractions (`IDocumentExtractionProvider`, `IDocumentStorage`, `IExtractionQueue`). | `DocuFlow.Domain` |
| **Infrastructure** | `DocuFlow.Infrastructure` | EF Core `DocuFlowDbContext`, PostgreSQL repositories, `PostgresExtractionQueue` (`FOR UPDATE SKIP LOCKED`), `LocalDocumentStorage`, `DocumentContentExtractor` (`PdfPig`, `PDFtoImage`, `SkiaSharp`), `GroqExtractionProvider`, `RecordedDemoExtractionProvider`, `ExtractionWorkerService`, and `DemoDatabaseSeeder`. | `DocuFlow.Application` |
| **Presentation / API** | `DocuFlow.Api` | REST controllers, RFC 7807 `ProblemDetails` global exception handler, per-IP fixed-window rate limiting, restricted CORS, OpenTelemetry instrumentation, OpenAPI generation, and health probes. | `DocuFlow.Application`, `DocuFlow.Infrastructure` |
| **Web UI** | `src/web` | Commercial SaaS SPA built with React 19, TypeScript, Vite 8, Tailwind CSS v4, shadcn/ui patterns, TanStack Query, React Hook Form + Zod, and Recharts. | REST API (`/api/*`) |

---

## 3. Multimodal AI Extraction & Validation Pipeline

```mermaid
sequenceDiagram
    participant U as User / Browser
    participant API as DocumentsController
    participant ST as IDocumentStorage
    participant DB as PostgreSQL
    participant W as ExtractionWorkerService
    participant CE as DocumentContentExtractor
    participant AI as Groq (qwen/qwen3.8-27b) / Demo
    participant BV as InvoiceBusinessValidator

    U->>API: POST /api/documents (PDF/PNG/JPG)
    API->>CE: Validate magic bytes, dimensions & PDF page count (<=5)
    API->>ST: Save outside web root using UUID filename
    API->>DB: Insert Document (Queued) + AuditEntry + ExtractionJob
    API-->>U: 201 Created (Document ID, Status=Queued)

    loop Background Polling
        W->>DB: Claim job via SELECT ... FOR UPDATE SKIP LOCKED
        W->>ST: OpenReadAsync(StoragePath)
        W->>CE: Extract layout-ordered PDF text & render PNG page image(s)
        W->>AI: Structured JSON extraction (untrusted data boundary)
        AI-->>W: ExtractedInvoiceSchema + token telemetry
        W->>BV: Reconcile line items, subtotal, tax, dates & duplicates
        W->>DB: Persist RawAiResponseJson, Invoice, ValidationFindings, ProcessingAttempt
    end

    U->>API: PATCH /api/documents/{id}/extraction (Human Corrections)
    API->>BV: Re-validate corrected Invoice (preserving RawAiResponseJson)
    API->>DB: Update Invoice + CorrectedFields + AuditEntry diff
```

### Key Pipeline Properties
1. **Digital vs. Scanned PDF Routing:** `DocumentContentExtractor` extracts layout-preserving horizontal text lines using `UglyToad.PdfPig` word bounding boxes. If embedded text is sparse (`< 40` non-whitespace characters), it rasterizes up to 3 pages at 150 DPI via `PDFtoImage` + `SkiaSharp` (capped at `1600px` max dimension) for multimodal vision extraction.
2. **Untrusted LLM Output:** Raw AI JSON is stored immutably in `ExtractionResult.RawAiResponseJson`. `InvoiceBusinessValidator` independently checks arithmetic (`qty * unit_price`, `sum(line_items) == subtotal`, `subtotal + tax - discount == total` within `±0.05` rounding tolerance), ISO dates, currency codes, and cross-document duplicate `(Supplier, InvoiceNumber)` keys.
3. **Human-in-the-Loop Auditability:** Human edits update the active `Invoice` fields, append modified field paths to `CorrectedFields`, and record before/after JSON diffs in `AuditEntry` without overwriting `RawAiResponseJson`.

---

## 4. Durable Background Processing

- Jobs are persisted in PostgreSQL (`extraction_jobs` table) inside the upload workflow rather than an ephemeral in-memory `Channel<T>`.
- Workers claim jobs atomically using PostgreSQL row-level locking (`SELECT * FROM extraction_jobs WHERE "Status" = 'Pending' AND "NextAttemptAt" <= now ORDER BY "NextAttemptAt" FOR UPDATE SKIP LOCKED LIMIT 1`).
- Transient failures schedule exponential backoff retries up to `MaxRetryAttempts` (default `3`).
- `ReclaimStaleJobsAsync` recovers jobs left in `Processing` beyond `StaleJobTimeoutMinutes` (default `5 min`) after a container restart or scale-to-zero event.
- Because application use cases depend strictly on `IExtractionQueue`, Azure Service Bus can be introduced later without modifying domain or application logic.

---

## 5. Architecture Decision Records (ADRs)

### ADR-001: Modular Monolith over Microservices
- **Context:** DocuFlow AI requires clean separation of domain, AI extraction, background workers, and HTTP APIs while running within a zero-budget student constraint.
- **Decision:** Build a single deployable ASP.NET Core modular monolith hosting `ExtractionWorkerService` in-process, backed by Clean Architecture project boundaries.
- **Consequences:** Zero inter-service network tax, single Azure Container App deployment unit, simple local Docker Compose execution, and clean interfaces ready to split out dedicated worker replicas if throughput demands grow.

### ADR-002: PostgreSQL `FOR UPDATE SKIP LOCKED` Queue over In-Memory Channels
- **Context:** Document extraction takes 1–8 seconds and must survive container restarts or scale-to-zero transitions without losing uploaded jobs or requiring a paid message broker.
- **Decision:** Implement `PostgresExtractionQueue` backed by `extraction_jobs` with `FOR UPDATE SKIP LOCKED` and stale-lock reclamation behind `IExtractionQueue`.
- **Consequences:** Full durability using the existing PostgreSQL instance at $0 extra infrastructure cost, with clean swap compatibility for Azure Service Bus.

### ADR-003: Multimodal `qwen/qwen3.8-27b` on Groq with Explicit `max_completion_tokens` Cap
- **Context:** Invoices arrive as both digital PDFs and scanned images. Live testing on Groq's free `on_demand` tier showed `qwen/qwen3.8-27b` enforces a `1,000` Output Tokens Per Minute (OTPM) budget and estimates `1,307` tokens if `max_completion_tokens` is left unset.
- **Decision:** Use `qwen/qwen3.8-27b` with `response_format: {"type": "json_object"}`, `temperature: 0`, and `max_completion_tokens: 800`, paired with `AdaptiveDocumentExtractionProvider` and `RecordedDemoExtractionProvider` fallback.
- **Consequences:** Native multimodal vision + structured JSON output works reliably within Groq's free-tier OTPM window, while Demo Mode guarantees 100% uptime when offline or quota-limited.

### ADR-004: Permissively Licensed PDF & Graphics Stack (`PdfPig` + `PDFtoImage` + `SkiaSharp`)
- **Context:** Many .NET PDF/imaging libraries carry commercial AGPL or revenue-restricted split licenses.
- **Decision:** Use `UglyToad.PdfPig` (Apache-2.0) for PDF parsing/text/generation and `PDFtoImage` + `SkiaSharp` (MIT) with `SkiaSharp.NativeAssets.Linux.NoDependencies` for cross-platform Linux Docker rasterization.
- **Consequences:** 100% permissive open-source licensing suitable for commercial SaaS portfolios and Linux containers.

### ADR-005: Separate Immutable Raw AI Payload from Active Invoice & Validation Findings
- **Context:** Silent post-processing or human edits that overwrite raw LLM responses make accuracy auditing and error diagnosis impossible.
- **Decision:** Persist raw LLM JSON in `ExtractionResult.RawAiResponseJson`, store deterministic rule outputs in `ValidationFindings`, and track human edits explicitly in `CorrectedFields` + `AuditEntries`.
- **Consequences:** Complete enterprise audit trail and honest separation between AI extraction output and human review corrections.
