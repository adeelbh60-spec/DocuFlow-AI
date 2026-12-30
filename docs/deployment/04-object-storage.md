# 4. Document File Storage (Local / Ephemeral)

External cloud object storage (such as Supabase Storage or S3) was intentionally dropped for this deployment because DocuFlow AI runs as a **public-facing portfolio demo with no user login**. Keeping temporary uploads local to the API container avoids unnecessary cloud storage exposure, bucket policies, and egress overhead while preserving full upload, preview, and extraction functionality.

DocuFlow AI abstracts all binary file operations behind `IDocumentStorage` (`src/DocuFlow.Application/Abstractions/Interfaces.cs`):
- `SaveAsync(string safeFileName, Stream content, CancellationToken ct)`
- `OpenReadAsync(string storagePath, CancellationToken ct)`
- `ExistsAsync(string storagePath, CancellationToken ct)`
- `DeleteAsync(string storagePath, CancellationToken ct)`

## Active Storage Strategy: `LocalDocumentStorage`
`LocalDocumentStorage` stores uploaded files outside the web root in `/app/uploads` using server-generated UUID filenames (`{Guid:N}.{ext}`) and path-traversal containment checks:
- **Local Docker Compose:** Backed by the named Docker volume `docuflow_uploads:/app/uploads`.
- **Azure Container Apps Demo Mode (`maxReplicas: 1`):** Uploaded demo files live in container-local ephemeral storage (`/app/uploads`) and are automatically cleaned up after 24 hours (`TempDocumentRetentionHours: 24`). The 3 preloaded synthetic demo invoices are automatically regenerated on startup if absent.

> [!NOTE]
> If DocuFlow AI is later extended into an authenticated multi-tenant production SaaS, a private cloud object storage backend can be plugged cleanly into the existing `IDocumentStorage` interface alongside JWT authentication and tenant isolation.
