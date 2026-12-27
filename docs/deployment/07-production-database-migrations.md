# 7. Production Database Migrations

In production (`infra/azure/main.bicep`), `Database__ApplyMigrationsOnStartup` is set to `false` so schema changes are controlled explicitly and safely before rolling out a new container image.

## Option A: Generate & Inspect an Idempotent SQL Script (Recommended for Production)

Generating an idempotent SQL script lets you review every DDL statement before executing it against Supabase PostgreSQL:

```bash
# Restore local dotnet-ef manifest tool
dotnet tool restore

# Generate idempotent migration SQL script
dotnet ef migrations script \
  --idempotent \
  --project src/DocuFlow.Infrastructure/DocuFlow.Infrastructure.csproj \
  --startup-project src/DocuFlow.Api/DocuFlow.Api.csproj \
  --output artifacts/migrations.sql
```

Inspect `artifacts/migrations.sql`, then apply it via `psql` or the **Supabase SQL Editor**:

```bash
psql "$SUPABASE_DB_URI" -f artifacts/migrations.sql
```

## Option B: Apply Directly via `dotnet ef database update`

From your local workstation (never inside CI without manual approval gates):

```bash
dotnet tool restore

ConnectionStrings__DefaultConnection="Host=aws-0-<region>.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.<ref>;Password=<password>;SSL Mode=Require;Trust Server Certificate=true" \
dotnet ef database update \
  --project src/DocuFlow.Infrastructure/DocuFlow.Infrastructure.csproj \
  --startup-project src/DocuFlow.Api/DocuFlow.Api.csproj
```

## Schema Tables Created by `InitialCreate`
- `documents` (indexes on `FileHashSha256`, `Status`, `DocumentType`, `CreatedAt`, `ExpiresAt`)
- `extraction_results` (unique index on `DocumentId`)
- `invoices` (unique index on `ExtractionResultId`, indexes on `InvoiceNumber` and `supplier_name`)
- `invoice_line_items` (composite index on `(InvoiceId, LineNumber)`)
- `validation_findings` (indexes on `ExtractionResultId`, `RuleCode`)
- `extraction_jobs` (composite index on `(Status, NextAttemptAt)` for `FOR UPDATE SKIP LOCKED`)
- `processing_attempts` (indexes on `(DocumentId, StartedAt)` and `StartedAt`)
- `audit_entries` (composite index on `(DocumentId, CreatedAt)`)
