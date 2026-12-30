# DocuFlow AI — Deployment Overview

DocuFlow AI runs completely locally via **Docker Compose** at zero cost and includes full, ready-to-use configurations for a zero-budget/free-tier cloud deployment across **Cloudflare Pages**, **Azure Container Apps (Consumption)**, and **Supabase PostgreSQL**.

> [!IMPORTANT]
> All external cloud deployments, DNS changes, secret provisioning, and remote database migrations are executed manually by the repository owner. No automatic cloud deployment runs from CI.

---

## 1. Local Deployment (Docker Compose)

### Prerequisites
- Docker Engine & Docker Compose v2+

### Quick Start
1. Copy the environment template:
   ```bash
   cp .env.example .env
   ```
2. *(Optional)* Add your free Groq API key (`GROQ_API_KEY=gsk_...`) to `.env` to enable live multimodal `qwen/qwen3.8-27b` extraction. If omitted, DocuFlow AI runs seamlessly in **Recorded Demo Mode**.
3. Start the full stack (PostgreSQL 17 + ASP.NET Core 10 API + React Nginx Web UI):
   ```bash
   docker compose up -d --build
   ```
4. Access the application:
   - **Web SaaS UI:** `http://localhost:3000`
   - **REST API Health:** `http://localhost:5000/api/health`
   - **OpenAPI Spec:** `http://localhost:5000/openapi/v1.json`

### Useful Operational Commands (`Makefile`)
| Action | Command | Equivalent |
| :--- | :--- | :--- |
| Start stack | `make up` | `docker compose up -d --build` |
| Stop stack (preserves DB & uploads volumes) | `make down` | `docker compose down` |
| Rebuild containers from scratch | `make rebuild` | `docker compose build --no-cache && docker compose up -d` |
| Tail container logs | `make logs` | `docker compose logs -f` |
| Run EF Core migrations locally | `make migrate` | `dotnet ef database update ...` |
| Run backend + frontend automated tests | `make test` | `dotnet test && npm --prefix src/web test` |

---

## 2. Verified Cloud Free-Tier Limits

Before deploying externally, note the verified free-tier allowances and hard caps designed into our templates:

| Service | Role | Free-Tier Allowance | Built-In Cost Guardrails |
| :--- | :--- | :--- | :--- |
| **Groq Free API** | Multimodal LLM (`qwen/qwen3.8-27b`) | Free developer rate-limited tier (`1,000` OTPM on `on_demand`) | `max_completion_tokens: 800`, `DailyLiveInferenceQuota: 25`, automatic fallback to `RecordedDemoExtractionProvider` |
| **Cloudflare Pages** | React SPA Hosting | Unlimited static requests & bandwidth; 500 builds/month; 25 MiB max file | Pure static Vite bundle (`src/web/dist`), zero paid Pages Functions required |
| **Azure Container Apps** | ASP.NET Core API + Worker | 180,000 vCPU-sec/mo, 360,000 GiB-sec/mo, 2M HTTP requests/mo | Bicep sets `minReplicas: 0` (scale-to-zero), `maxReplicas: 1` (hard ceiling), `0.5 vCPU / 1.0 GiB`, Log Analytics capped at `0.15 GB/day` |
| **Supabase Free** | Managed PostgreSQL | 500 MB PostgreSQL database, 5 GB egress | Automatic 24h demo upload cleanup (`TempDocumentRetentionHours: 24`) keeps DB well below limits; external cloud object storage is intentionally omitted for the public no-login demo |

---

## 3. Manual Cloud Deployment Guides

Follow these step-by-step guides in order when you are ready to publish your cloud portfolio deployment:

1. [PostgreSQL Configuration using Supabase](./deployment/03-supabase-postgresql.md)
2. [Document File Storage (Local / Ephemeral)](./deployment/04-object-storage.md)
3. [Environment Variables and Secrets Reference](./deployment/05-environment-variables-and-secrets.md)
4. [Production Database Migrations](./deployment/07-production-database-migrations.md)
5. [Backend Deployment to Azure Container Apps](./deployment/02-azure-container-apps-backend.md)
6. [Frontend Deployment to Cloudflare Pages](./deployment/01-cloudflare-pages-frontend.md)
7. [Domain and DNS Configuration](./deployment/06-domain-and-dns.md)
8. [Post-Deployment Verification Checklist](./deployment/08-post-deployment-verification.md)
