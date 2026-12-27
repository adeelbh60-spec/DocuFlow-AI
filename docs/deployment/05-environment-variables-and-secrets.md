# 5. Environment Variables and Secrets Reference

Never commit secrets to Git, Dockerfiles, or frontend `VITE_*` variables.

## Backend (`DocuFlow.Api`)

| Variable | Required | Default | Description |
| :--- | :---: | :--- | :--- |
| `ConnectionStrings__DefaultConnection` | **Yes** | Local dev Postgres | Npgsql PostgreSQL connection string (`SSL Mode=Require` in cloud). Store as an Azure Container Apps Secret. |
| `Database__ApplyMigrationsOnStartup` | No | `true` (local) | Set to `false` in cloud production and apply migrations explicitly during releases. |
| `Groq__ApiKey` *(or `GROQ_API_KEY`)* | No | *(empty)* | Server-side Groq API key. If omitted, the app runs safely in zero-cost Recorded Demo Mode. |
| `Groq__Model` | No | `qwen/qwen3.8-27b` | Vision + structured JSON capable Groq model identifier. |
| `Groq__BaseUrl` | No | `https://api.groq.com/openai/v1/` | Groq OpenAI-compatible API base URL. |
| `Groq__TimeoutSeconds` | No | `45` | Upstream HTTP request timeout. |
| `DemoMode__Enabled` | No | `true` | Enables portfolio Demo Mode guardrails and temporary file expiration. |
| `DemoMode__SeedSampleDocuments` | No | `true` | Seeds 3 synthetic demo invoices when the database is empty. |
| `DemoMode__DailyLiveInferenceQuota` | No | `25` | Hard daily limit on live Groq API calls in Demo Mode before falling back to recorded results. |
| `DemoMode__ProtectSeededDocumentsFromDeletion` | No | `true` | Prevents anonymous public visitors from deleting the 3 preloaded sample documents. |
| `DocumentProcessing__MaxUploadSizeBytes` | No | `10485760` | Maximum file upload size (`10 MB`). |
| `DocumentProcessing__MaxPdfPages` | No | `5` | Maximum page count accepted for uploaded PDFs. |
| `DocumentProcessing__TempDocumentRetentionHours` | No | `24` | Hours before user-uploaded demo documents are automatically deleted. |
| `DocumentProcessing__StorageRootPath` | No | `uploads` | Filesystem directory outside web root used by `LocalDocumentStorage`. |
| `BackgroundWorker__MaxConcurrency` | No | `2` | Maximum concurrent background extraction tasks per API container. |
| `BackgroundWorker__MaxRetryAttempts` | No | `3` | Maximum job attempts before marking a document `Failed`. |
| `Cors__AllowedOrigins__0` | **Yes (Cloud)** | `http://localhost:5173` | Exact HTTPS origin of your Cloudflare Pages frontend. |
| `RateLimiting__ApiRequestsPerMinute` | No | `180` | Per-IP general API request rate limit per minute. |
| `RateLimiting__UploadsPerMinute` | No | `20` | Per-IP document upload & retry rate limit per minute. |

## Frontend (`src/web`)

| Variable | Required | Default | Description |
| :--- | :---: | :--- | :--- |
| `VITE_API_BASE_URL` | Cloud only | `""` (same-origin proxy) | Public HTTPS base URL of your deployed `DocuFlow.Api` (e.g. `https://docuflow-ai-api...azurecontainerapps.io`). |
