# 8. Post-Deployment Verification Checklist

Run through these checks after completing manual deployment to confirm security, functionality, and cost controls:

## 1. API Liveness & Database Connectivity
```bash
curl -i https://<your-api-fqdn>/api/health
```
- Verify HTTP `200 OK`, `"status": "Healthy"`, and `"database": "Connected"`.
- Confirm security headers (`X-Content-Type-Options: nosniff`, `X-Frame-Options: SAMEORIGIN`) are present.

## 2. CORS Boundary Check
```bash
curl -i -X OPTIONS https://<your-api-fqdn>/api/documents \
  -H "Origin: https://evil.example.com" \
  -H "Access-Control-Request-Method: POST"
```
- Confirm `Access-Control-Allow-Origin` is **NOT** returned for unauthorized origins, and **IS** returned when `Origin` matches your Cloudflare Pages URL.

## 3. Demo Mode & Secret Hygiene
1. Open your Cloudflare Pages URL in an incognito browser window and open DevTools → Network / Sources.
2. Confirm no API keys (`gsk_...`) or database strings appear anywhere in the JavaScript bundle or network responses.
3. Verify the 3 preloaded synthetic demo invoices appear on the Overview and Documents pages, clearly badged as `Demo` / `Recorded Demo Result`.
4. Attempt `DELETE` on a seeded demo invoice via `curl` and confirm `403 Forbidden`.

## 4. End-to-End Upload, Review & Export Smoke Test
1. Navigate to **Upload Documents** and upload a synthetic PDF or PNG invoice (e.g., from `experiment/dataset/documents/inv_01_northwind_usd.pdf`).
2. Confirm status transitions `Queued` → `Processing` → `Completed` (or `NeedsReview`).
3. Open **Review**, edit a field (e.g., `Payment / PO Reference`), click **Save Corrections**, and confirm:
   - The field badge changes from `AI Extracted` to `Human Corrected`.
   - The **Audit & Attempts** tab records the exact JSON before/after diff.
   - The **Immutable Raw AI JSON** tab retains the untouched original provider JSON.
4. Click **Export JSON** and **Export CSV** and verify both files download cleanly.

## 5. Scale-to-Zero & Billing Guardrail Check
1. Leave the application idle for 10–15 minutes and verify in **Azure Portal → Container Apps → Metrics (Replica Count)** that active replicas drop to `0`.
2. Verify `maxReplicas` is `1` and your `$1.00` Azure Cost Management budget alert is active.
