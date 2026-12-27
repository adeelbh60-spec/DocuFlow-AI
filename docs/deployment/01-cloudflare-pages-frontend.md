# 1. Frontend Deployment to Cloudflare Pages

Cloudflare Pages hosts the compiled Vite + React SPA (`src/web/dist`) on its global edge CDN at **$0 cost** (unlimited static requests and bandwidth, up to 500 builds/month).

## Prerequisites

- Your backend Azure Container App FQDN (e.g., `https://docuflow-ai-api.<region>.azurecontainerapps.io`).
- Your repository pushed to GitHub.

## Step-by-Step Instructions

1. Sign in to the **Cloudflare Dashboard** → **Workers & Pages** → **Create** → **Pages** → **Connect to Git**.
2. Select your `docuflow-ai` GitHub repository.
3. Configure the build settings:
   - **Project name:** `docuflow-ai`
   - **Production branch:** `main`
   - **Root directory (advanced):** `src/web`
   - **Build command:** `npm ci && npm run build`
   - **Build output directory:** `dist`
4. Add the following **Environment Variables** (under both Production and Preview):
   - `NODE_VERSION` = `22`
   - `VITE_API_BASE_URL` = `https://<your-aca-api-fqdn>` *(no trailing slash; never put `GROQ_API_KEY` here!)*
5. Click **Save and Deploy**.

## SPA Routing & Security Headers

The repository already includes:

- `src/web/public/_redirects` (`/* /index.html 200`) so React Router deep links (`/documents/:id`, `/analytics`, `/upload`) resolve cleanly on refresh.
- `src/web/public/_headers` (`X-Content-Type-Options: nosniff`, `X-Frame-Options: SAMEORIGIN`, `Referrer-Policy: strict-origin-when-cross-origin`).

## Updating Backend CORS

Once Cloudflare Pages assigns your URL (e.g., `https://docuflow-ai.pages.dev`), make sure `Cors__AllowedOrigins__0` on your Azure Container App matches that exact HTTPS origin.
