# DocuFlow AI — REST API Reference

Base URL (local Docker Compose):
- Via Web Reverse Proxy: `http://localhost:3000/api`
- Direct API Container: `http://localhost:5000/api`
- OpenAPI Specification JSON: `GET /openapi/v1.json`

All error responses adhere to **RFC 7807 `ProblemDetails`** (`application/problem+json`).

---

## 1. Health

### `GET /api/health`
Checks API liveness, PostgreSQL connectivity, and active AI provider state.

**Response `200 OK`:**
```json
{
  "status": "Healthy",
  "database": "Connected",
  "aiProvider": "Groq",
  "liveAiConfigured": true,
  "model": "qwen/qwen3.8-27b",
  "timestamp": "2026-03-20T12:00:00Z"
}
```

---

## 2. Documents

### `POST /api/documents`
Uploads a PDF, PNG, or JPG/JPEG document (`multipart/form-data`, field name `file`), validates magic bytes and page limits, calculates SHA-256 hash, detects duplicate uploads, and enqueues an asynchronous extraction job.

**Request Example:**
```bash
curl -X POST http://localhost:5000/api/documents \
  -F "file=@./invoice.pdf"
```

**Response `201 Created`:**
```json
{
  "id": "8e8a4f2c-2b51-4e64-9a40-1b2c3d4e5f60",
  "originalFileName": "invoice.pdf",
  "contentType": "application/pdf",
  "fileSizeBytes": 48215,
  "pageCount": 1,
  "status": "Queued",
  "isDuplicate": false,
  "duplicateOfDocumentId": null,
  "createdAt": "2026-03-20T12:01:05Z"
}
```

**Error Codes:**
- `400 Bad Request`: Empty file, > 10 MB, malformed/encrypted PDF, or > 5 PDF pages.
- `415 Unsupported Media Type`: File content magic bytes do not match PDF, PNG, or JPEG.
- `429 Too Many Requests`: Per-IP upload rate limit exceeded.

---

### `GET /api/documents`
Lists documents with pagination, search, status/type filtering, and sorting.

**Query Parameters:**
- `page` (int, default `1`)
- `pageSize` (int, `1..100`, default `15`)
- `search` (string, matches filename, supplier, customer, or invoice number)
- `status` (`Queued`, `Processing`, `Completed`, `NeedsReview`, `Approved`, `Failed`)
- `documentType` (`Invoice`, `Receipt`, `PurchaseOrder`, `Other`)
- `sortBy` (`createdAt`, `fileName`, `status`, `totalAmount`, `supplierName`, `invoiceNumber`)
- `sortDirection` (`asc` or `desc`, default `desc`)

**Response `200 OK`:**
```json
{
  "items": [
    {
      "id": "8e8a4f2c-2b51-4e64-9a40-1b2c3d4e5f60",
      "originalFileName": "demo-northwind-cloud-inv-2026-104.pdf",
      "contentType": "application/pdf",
      "fileSizeBytes": 1824,
      "pageCount": 1,
      "documentType": "Invoice",
      "status": "Completed",
      "supplierName": "Northwind Cloud Infrastructure Inc.",
      "invoiceNumber": "INV-2026-104",
      "currency": "USD",
      "totalAmount": 2695.00,
      "validationOutcome": "Valid",
      "warningCount": 0,
      "errorCount": 0,
      "isDuplicate": false,
      "isDemoDocument": true,
      "isRecordedResult": true,
      "hasHumanCorrections": false,
      "createdAt": "2026-03-20T06:00:00Z",
      "processedAt": "2026-03-20T06:00:02Z"
    }
  ],
  "page": 1,
  "pageSize": 15,
  "totalCount": 3,
  "totalPages": 1
}
```

---

### `GET /api/documents/{id}`
Returns full document metadata, structured extraction result, validation findings, processing attempts, and audit log.

### `GET /api/documents/{id}/file?download=false`
Streams the original PDF or image with HTTP Range support (`enableRangeProcessing: true`) and `X-Content-Type-Options: nosniff`. Pass `download=true` to trigger a browser attachment download.

### `POST /api/documents/{id}/retry`
Re-queues a document for extraction (`202 Accepted`). Returns `409 Conflict` if the document is already `Queued` or `Processing`.

### `DELETE /api/documents/{id}`
Deletes a document, its stored file, and associated database records (`204 No Content`). Seeded demo documents return `403 Forbidden` when `DemoMode:ProtectSeededDocumentsFromDeletion` is active.

---

## 3. Extraction & Human Review

### `GET /api/documents/{id}/extraction`
Retrieves the structured `ExtractionResultDto` for a processed document.

### `PATCH /api/documents/{id}/extraction`
Saves human corrections and optionally approves the extraction. Preserves `rawAiResponseJson` unchanged, tracks field-level edits in `correctedFields`, re-runs deterministic business validation, and appends an `AuditEntry` containing a JSON before/after diff.

**Request Body:**
```json
{
  "documentType": "Invoice",
  "invoiceNumber": "ALP-8891",
  "invoiceDate": "2026-03-12",
  "dueDate": "2026-04-11",
  "supplier": {
    "name": "Alpine Precision Tooling AG",
    "address": "Bahnhofstrasse 42, 8001 Zurich",
    "taxId": "CHE-114.892.301",
    "email": "billing@alpinetooling.example"
  },
  "customer": {
    "name": "Vanguard Manufacturing Ltd.",
    "address": "14 Industrial Park Rd, Birmingham, UK",
    "taxId": "GB772190411"
  },
  "currency": "EUR",
  "lineItems": [
    {
      "description": "CNC Carbide End Mill Set (12mm)",
      "quantity": 6,
      "unitPrice": 300.00,
      "taxRate": 8.0,
      "taxAmount": 144.00,
      "total": 1800.00
    }
  ],
  "subtotal": 1800.00,
  "taxAmount": 144.00,
  "discount": 0.00,
  "total": 1944.00,
  "paymentTerms": "Net 30",
  "paymentReference": "PO-4410",
  "reviewNotes": "Corrected OCR stated total from 2150.00 to reconciled 1944.00.",
  "approve": true
}
```

---

## 4. Export

### `GET /api/documents/{id}/export?format=json`
### `GET /api/documents/{id}/export?format=csv`
Exports the structured invoice header and line items as formatted JSON or RFC-4180 CSV (with spreadsheet formula-injection neutralization).

---

## 5. Dashboard, Processing History & Analytics

- `GET /api/dashboard/summary` — KPI counts, live system status & daily quota banner, 7-day activity series, and recent documents.
- `GET /api/processing-history?page=1&pageSize=20` — Paginated attempt telemetry across all documents.
- `GET /api/analytics` — Operational extraction success rate, deterministic validation pass rate, latency, token consumption, per-model breakdown, top validation findings, and ground-truth benchmark results.

---

## 6. Error Response Format (RFC 7807)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation Failed",
  "status": 400,
  "detail": "PDF has 9 pages, exceeding the configured maximum of 5 pages.",
  "instance": "/api/documents",
  "errorCode": "validation_error",
  "traceId": "00-7d4b3f..."
}
```
