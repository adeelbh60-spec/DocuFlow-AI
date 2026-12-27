# 6. Domain and DNS Configuration (Optional)

You can run your public portfolio completely free on the default provider subdomains (`https://docuflow-ai.pages.dev` and `https://docuflow-ai-api.<region>.azurecontainerapps.io`) without purchasing a custom domain.

If you already own a custom domain managed in Cloudflare DNS (e.g., `example.com`), follow these steps:

## 1. Frontend Subdomain (`docuflow.example.com`)
1. In **Cloudflare Dashboard → Workers & Pages → `docuflow-ai` → Custom domains**, click **Set up a custom domain**.
2. Enter `docuflow.example.com`.
3. Cloudflare automatically creates the `CNAME` record pointing to `docuflow-ai.pages.dev` and issues a free Universal SSL certificate.

## 2. Backend API Subdomain (`api.docuflow.example.com`)
1. In **Azure Portal → Container Apps → `docuflow-ai-api` → Custom domains**, click **Add custom domain**.
2. Choose **Managed certificate (Free)** and enter `api.docuflow.example.com`.
3. Azure displays two DNS records to add in Cloudflare DNS (**DNS Only / Grey Cloud** initially during validation):
   - `TXT` record: `asuid.api.docuflow` → `<verification-id>`
   - `CNAME` record: `api.docuflow` → `docuflow-ai-api.<region>.azurecontainerapps.io`
4. Click **Validate** and **Add** in Azure Portal to bind the free managed TLS certificate.

## 3. Update Cross-Origin Configuration
1. Update Cloudflare Pages `VITE_API_BASE_URL` to `https://api.docuflow.example.com` and trigger a redeploy.
2. Update Azure Container Apps `Cors__AllowedOrigins__0` to `https://docuflow.example.com`.
