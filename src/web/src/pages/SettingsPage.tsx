import { useQuery } from '@tanstack/react-query'
import { Lock, Server, ShieldCheck, Sparkles } from 'lucide-react'
import { api } from '../lib/api'
import { Badge, Card, CardContent, CardDescription, CardHeader, CardTitle } from '../components/ui/primitives'

export function SettingsPage() {
  const { data: summary } = useQuery({
    queryKey: ['dashboard-summary'],
    queryFn: api.getDashboardSummary,
  })

  const sys = summary?.systemStatus

  return (
    <div className="mx-auto max-w-4xl space-y-6">
      <div>
        <h1 className="text-2xl font-bold tracking-tight text-slate-900">Workspace & Engine Settings</h1>
        <p className="mt-1 text-sm text-slate-500">
          Read-only runtime configuration, security boundaries, and zero-budget Demo Mode guardrails.
        </p>
      </div>

      <div className="grid gap-6 md:grid-cols-2">
        <Card>
          <CardHeader>
            <div className="flex items-center gap-2">
              <Sparkles className="h-4 w-4 text-indigo-600" />
              <CardTitle>AI Extraction Provider</CardTitle>
            </div>
            <CardDescription>Server-side provider abstraction (API keys never leave the backend)</CardDescription>
          </CardHeader>
          <CardContent className="space-y-3 text-xs">
            <div className="flex justify-between border-b border-slate-100 pb-2">
              <span className="text-slate-500">Active Provider</span>
              <span className="font-semibold text-slate-900">{sys?.configuredProvider ?? 'Loading...'}</span>
            </div>
            <div className="flex justify-between border-b border-slate-100 pb-2">
              <span className="text-slate-500">Configured Model</span>
              <span className="font-mono text-indigo-700">{sys?.configuredModel ?? 'qwen/qwen3.8-27b'}</span>
            </div>
            <div className="flex justify-between">
              <span className="text-slate-500">Live API Credentials</span>
              {sys?.liveAiConfigured ? (
                <Badge variant="success">Configured Server-Side</Badge>
              ) : (
                <Badge variant="warning">Using Recorded Demo Fallback</Badge>
              )}
            </div>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <div className="flex items-center gap-2">
              <Server className="h-4 w-4 text-indigo-600" />
              <CardTitle>Upload & Demo Guardrails</CardTitle>
            </div>
            <CardDescription>Cost-control and abuse-prevention limits</CardDescription>
          </CardHeader>
          <CardContent className="space-y-3 text-xs">
            <div className="flex justify-between border-b border-slate-100 pb-2">
              <span className="text-slate-500">Maximum File Upload Size</span>
              <span className="font-semibold text-slate-900">{sys?.maxUploadSizeMb ?? 10} MB</span>
            </div>
            <div className="flex justify-between border-b border-slate-100 pb-2">
              <span className="text-slate-500">Maximum PDF Pages</span>
              <span className="font-semibold text-slate-900">{sys?.maxPdfPages ?? 5} pages</span>
            </div>
            <div className="flex justify-between">
              <span className="text-slate-500">Daily Live Inference Quota</span>
              <span className="font-semibold text-slate-900">
                {sys?.dailyLiveUsed ?? 0} / {sys?.dailyLiveQuota ?? 25} used today
              </span>
            </div>
          </CardContent>
        </Card>
      </div>

      <Card>
        <CardHeader>
          <div className="flex items-center gap-2">
            <ShieldCheck className="h-4 w-4 text-emerald-600" />
            <CardTitle>Security & Multi-Tenant Production Notes</CardTitle>
          </div>
          <CardDescription>Defense-in-depth controls implemented in DocuFlow AI</CardDescription>
        </CardHeader>
        <CardContent className="space-y-3 text-xs text-slate-600 leading-relaxed">
          <p className="flex items-start gap-2">
            <Lock className="mt-0.5 h-3.5 w-3.5 shrink-0 text-slate-500" />
            <span>
              <strong>Public Demo Isolation:</strong> Administrative mutations are disabled for anonymous visitors,
              seeded synthetic sample documents are protected from deletion, and user-uploaded demo files are
              automatically purged after their retention window expires.
            </span>
          </p>
          <p className="flex items-start gap-2">
            <Lock className="mt-0.5 h-3.5 w-3.5 shrink-0 text-slate-500" />
            <span>
              <strong>Untrusted Document Handling:</strong> Uploaded files are verified via magic-byte headers (PDF, PNG,
              JPEG), stored outside the web root with UUID server filenames, and wrapped in strict prompt-injection
              data boundaries during LLM extraction.
            </span>
          </p>
          <p className="flex items-start gap-2">
            <Lock className="mt-0.5 h-3.5 w-3.5 shrink-0 text-slate-500" />
            <span>
              <strong>Enterprise Auth Readiness:</strong> Backend use cases depend on the <code>ICurrentUser</code>{' '}
              boundary so Entra ID / Auth0 / Supabase JWT authentication and tenant-scoped row-level isolation can be
              enabled for multi-tenant production deployments without refactoring application logic.
            </span>
          </p>
        </CardContent>
      </Card>
    </div>
  )
}
