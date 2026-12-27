-- ============================================================================
-- DocuFlow AI — Optional Supabase Storage Private Bucket & RLS Policy Setup
-- Execute manually in the Supabase SQL Editor ONLY if migrating from local
-- container storage to Supabase Object Storage (Free Tier: 1 GB limit).
-- ============================================================================

insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values (
  'docuflow-documents',
  'docuflow-documents',
  false,
  10485760, -- 10 MB limit matching backend configuration
  array['application/pdf', 'image/png', 'image/jpeg']
)
on conflict (id) do nothing;

-- Deny direct anonymous browser access; all reads/writes occur server-side via the .NET API
create policy "Backend service role exclusive access"
on storage.objects
for all
to service_role
using (bucket_id = 'docuflow-documents')
with check (bucket_id = 'docuflow-documents');
