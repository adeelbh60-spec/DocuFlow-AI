# 4. Object Storage Configuration

DocuFlow AI abstracts all binary file operations behind `IDocumentStorage` (`src/DocuFlow.Application/Abstractions/Interfaces.cs`):
- `SaveAsync(string safeFileName, Stream content, CancellationToken ct)`
- `OpenReadAsync(string storagePath, CancellationToken ct)`
- `ExistsAsync(string storagePath, CancellationToken ct)`
- `DeleteAsync(string storagePath, CancellationToken ct)`

## Option A: Local / Container Ephemeral Storage (Zero-Setup Portfolio Demo Default)
By default, `LocalDocumentStorage` stores uploaded files outside the web root in `/app/uploads` using UUID filenames (`{Guid:N}.{ext}`):
- **Local Docker Compose:** Backed by the named persistent Docker volume `docuflow_uploads:/app/uploads`.
- **Azure Container Apps Demo Mode (`maxReplicas: 1`):** Temporary demo uploads live in `/app/uploads` and are automatically cleaned up after 24 hours (`TempDocumentRetentionHours: 24`), while seeded synthetic demo invoices are automatically regenerated on startup if absent.

## Option B: Supabase Object Storage (Free Tier: 1 GB Storage, 5 GB Egress)
If you want uploaded files to persist across container revisions/scale-to-zero restarts in the cloud:

1. Open your Supabase project → **SQL Editor**.
2. Review and execute `infra/supabase/storage_policies.sql`:
   - Creates a **private** bucket named `docuflow-documents`.
   - Enforces a `10 MB` file size limit and restricts MIME types to `application/pdf`, `image/png`, and `image/jpeg`.
   - Grants access exclusively to the backend `service_role` key (never expose the `service_role` key to the browser!).
3. Implement an `IDocumentStorage` adapter calling the Supabase Storage S3-compatible endpoint (`https://<project-ref>.supabase.co/storage/v1/s3`) or REST API using backend-only environment secrets (`Storage__Provider=Supabase`, `Storage__Bucket=docuflow-documents`, `Storage__ServiceRoleKey=...`).
