# 2. Backend Deployment to Azure Container Apps (Consumption)

The backend (`DocuFlow.Api`) runs on **Azure Container Apps Consumption** using the Bicep template in `infra/azure/main.bicep`.

## Cost & Spending Guardrails Built into `infra/azure/main.bicep`

- **Consumption Workload Profile:** Uses Azure's monthly free grant (180,000 vCPU-seconds, 360,000 GiB-seconds, 2M HTTP requests).
- **Scale-to-Zero (`minReplicas: 0`):** Accrues zero compute vCPU/GiB-seconds when idle.
- **Hard Single-Replica Ceiling (`maxReplicas: 1`):** Prevents unexpected horizontal auto-scaling under traffic spikes.
- **Minimal Container Footprint:** `0.5 vCPU` and `1.0 GiB` memory.
- **Log Analytics Daily Cap:** `dailyQuotaGb: 0.15` (150 MB/day) keeps ingestion safely within Azure Monitor's 5 GB/month free allowance.

> [!NOTE]
> **Scale-to-Zero & Durable Jobs:** Because jobs are persisted in PostgreSQL (`extraction_jobs`), while a user's browser polls `/api/documents/{id}` after uploading, the container remains active until processing finishes (~2–7s). If a container ever scales down mid-job, `ReclaimStaleJobsAsync` automatically reclaims and completes the job on the next wake-up.

## Step 1: Build & Push Image to GitHub Container Registry (GHCR)

```bash
# Authenticate Docker to GHCR using a GitHub Personal Access Token (write:packages)
echo "$GHCR_PAT" | docker login ghcr.io -u YOUR_GITHUB_USERNAME --password-stdin

# Build production image from repository root
docker build -f src/DocuFlow.Api/Dockerfile -t ghcr.io/YOUR_GITHUB_USERNAME/docuflow-api:v1.0.0 -t ghcr.io/YOUR_GITHUB_USERNAME/docuflow-api:latest .

# Push image
docker push ghcr.io/YOUR_GITHUB_USERNAME/docuflow-api:v1.0.0
docker push ghcr.io/YOUR_GITHUB_USERNAME/docuflow-api:latest
```

*(If your GHCR package is private, either set package visibility to Public for a public portfolio repo or pass GHCR registry credentials in Container Apps.)*

## Step 2: Set an Azure Cost Alert First

Before creating any Azure resource, open **Azure Portal → Cost Management + Billing → Budgets** and configure a budget alert at **$1.00** (or against your Azure for Students credit threshold).

## Step 3: Deploy `infra/azure/main.bicep` Manually

```bash
az login
az group create --name rg-docuflow-ai --location westeurope

# Preview changes first (What-If) without provisioning
az deployment group what-if \
  --resource-group rg-docuflow-ai \
  --template-file infra/azure/main.bicep \
  --parameters containerImage="ghcr.io/YOUR_GITHUB_USERNAME/docuflow-api:latest" \
               allowedCorsOrigin="https://docuflow-ai.pages.dev" \
               databaseConnectionString="$SUPABASE_DB_CONNECTION_STRING" \
               groqApiKey="$GROQ_API_KEY"

# Apply deployment when satisfied with What-If preview
az deployment group create \
  --resource-group rg-docuflow-ai \
  --template-file infra/azure/main.bicep \
  --parameters containerImage="ghcr.io/YOUR_GITHUB_USERNAME/docuflow-api:latest" \
               allowedCorsOrigin="https://docuflow-ai.pages.dev" \
               databaseConnectionString="$SUPABASE_DB_CONNECTION_STRING" \
               groqApiKey="$GROQ_API_KEY"
```

Record the `apiFqdn` output returned by the deployment command for your Cloudflare Pages `VITE_API_BASE_URL` variable.
