# 3. PostgreSQL Configuration Using Supabase Free

Supabase Free provides a managed PostgreSQL 17 database (500 MB storage limit, up to 2 active free projects). Note that free Supabase projects pause after 7 days of zero database activity and can be resumed from the Supabase dashboard.

## Step 1: Create Project
1. Sign in to **Supabase** and click **New Project** (ensure the **Free** plan `$0/month` is selected).
2. Choose a region geographically close to your Azure Container Apps region (e.g., West Europe or US East) to minimize database round-trip latency.
3. Generate a strong database password and store it securely in a password manager.

## Step 2: Obtain Npgsql Connection Strings
Open **Project Settings → Database → Connection String**:

1. **For Runtime Application (`ConnectionStrings__DefaultConnection`):**
   Use the **Session Pooler (port `5432` on `*.pooler.supabase.com`)** or **Direct IPv4/IPv6** connection string formatted for Npgsql with SSL required:
   ```text
   Host=aws-0-<region>.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.<project-ref>;Password=<your-db-password>;SSL Mode=Require;Trust Server Certificate=true
   ```
   > [!IMPORTANT]
   > Prefer **Session Mode (port `5432`)** over Transaction Mode (`6543`) so PostgreSQL prepared statements and `FOR UPDATE SKIP LOCKED` transactions work seamlessly with Npgsql.

2. **For Manual EF Core Migrations (`dotnet ef database update`):**
   Use the Session Pooler (`5432`) or Direct database connection string from your workstation (see [07-production-database-migrations.md](./07-production-database-migrations.md)).

## Step 3: Monitor Storage Capacity
- Free tier database space is capped at **500 MB** (switches to read-only at 95%).
- Because DocuFlow AI stores binary PDFs/images in `IDocumentStorage` rather than PostgreSQL `bytea` columns, and automatically purges temporary demo uploads after 24 hours (`DocumentProcessing__TempDocumentRetentionHours=24`), metadata rows consume less than a few kilobytes per invoice.
