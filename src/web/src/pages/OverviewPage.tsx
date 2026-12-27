import { Link, useNavigate } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import {
  AlertTriangle,
  ArrowRight,
  CheckCircle2,
  Clock,
  Cpu,
  FileText,
  Info,
  UploadCloud,
  XCircle,
} from 'lucide-react'
import {
  Bar,
  BarChart,
  CartesianGrid,
  Legend,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts'
import { api } from '../lib/api'
import { formatCurrency, formatDateTime } from '../lib/utils'
import { Badge, Button, Card, CardContent, CardDescription, CardHeader, CardTitle, StatusBadge } from '../components/ui/primitives'

export function OverviewPage() {
  const navigate = useNavigate()
  const { data: summary, isLoading, isError, error } = useQuery({
    queryKey: ['dashboard-summary'],
    queryFn: api.getDashboardSummary,
    refetchInterval: 6000,
  })

  if (isLoading) {
    return (
      <div className="space-y-6">
        <div className="h-8 w-64 animate-pulse rounded-lg bg-slate-200" />
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {[1, 2, 3, 4].map((i) => (
            <div key={i} className="h-28 animate-pulse rounded-xl bg-white border border-slate-200" />
          ))}
        </div>
      </div>
    )
  }

  if (isError || !summary) {
    return (
      <Card className="border-rose-200 bg-rose-50 p-6">
        <p className="text-sm font-semibold text-rose-800">Unable to load dashboard summary</p>
        <p className="mt-1 text-xs text-rose-700">{(error as Error)?.message ?? 'Backend API unreachable.'}</p>
      </Card>
    )
  }

  const kpis = [
    {
      label: 'Total Documents',
      value: summary.totalDocuments,
      sub: `${summary.liveExtractedDocumentsCount} live · ${summary.demoDocumentsCount} demo/recorded`,
      icon: FileText,
      iconBg: 'bg-indigo-50 text-indigo-600',
    },
    {
      label: 'Successful Extractions',
      value: summary.successfullyProcessedDocuments,
      sub: `${summary.approvedDocuments} human-approved`,
      icon: CheckCircle2,
      iconBg: 'bg-emerald-50 text-emerald-600',
    },
    {
      label: 'Awaiting Review',
      value: summary.documentsRequiringReview,
      sub: summary.pendingDocuments > 0 ? `${summary.pendingDocuments} currently in queue` : 'Validation flags detected',
      icon: AlertTriangle,
      iconBg: 'bg-amber-50 text-amber-600',
    },
    {
      label: 'Failed Documents',
      value: summary.failedDocuments,
      sub: 'Eligible for manual retry',
      icon: XCircle,
      iconBg: 'bg-rose-50 text-rose-600',
    },
  ]

  return (
    <div className="space-y-6">
      {/* Page Title & Primary CTA */}
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-center">
        <div>
          <h1 className="text-2xl font-bold tracking-tight text-slate-900">Operations Overview</h1>
          <p className="mt-1 text-sm text-slate-500">
            Real-time invoice ingestion, multimodal AI extraction, and deterministic reconciliation metrics.
          </p>
        </div>
        <div className="flex items-center gap-3">
          <Button variant="outline" onClick={() => navigate('/analytics')}>
            View AI Benchmarks
          </Button>
          <Button onClick={() => navigate('/upload')}>
            <UploadCloud className="h-4 w-4" />
            Upload Documents
          </Button>
        </div>
      </div>

      {/* Transparent Demo Mode Notice */}
      {summary.demoDocumentsCount > 0 && (
        <div className="flex flex-col justify-between gap-3 rounded-xl border border-indigo-200 bg-indigo-50/70 px-4 py-3 sm:flex-row sm:items-center">
          <div className="flex items-start gap-3">
            <Info className="mt-0.5 h-4 w-4 shrink-0 text-indigo-600" />
            <div className="text-xs text-indigo-950">
              <span className="font-semibold">Portfolio Demo Workspace:</span>{' '}
              {summary.demoDocumentsCount} document(s) use clearly labeled synthetic demo/recorded data so you can explore
              validation & human review with zero API cost.{' '}
              {summary.systemStatus.liveAiConfigured
                ? `Live Groq multimodal inference (${summary.systemStatus.configuredModel}) is active for new uploads.`
                : 'Configure GROQ_API_KEY to enable live multimodal LLM inference on new uploads.'}
            </div>
          </div>
          <Badge variant="default" className="shrink-0">
            Max {summary.systemStatus.maxUploadSizeMb}MB · {summary.systemStatus.maxPdfPages} PDF pages
          </Badge>
        </div>
      )}

      {/* KPI Grid */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {kpis.map((kpi) => {
          const Icon = kpi.icon
          return (
            <Card key={kpi.label}>
              <CardContent className="p-5">
                <div className="flex items-center justify-between">
                  <span className="text-xs font-medium text-slate-500">{kpi.label}</span>
                  <div className={`flex h-9 w-9 items-center justify-center rounded-lg ${kpi.iconBg}`}>
                    <Icon className="h-4 w-4" />
                  </div>
                </div>
                <p className="mt-2 text-2xl font-bold tracking-tight text-slate-900">{kpi.value}</p>
                <p className="mt-1 text-xs text-slate-500">{kpi.sub}</p>
              </CardContent>
            </Card>
          )
        })}
      </div>

      {/* Activity Chart & Extraction Performance */}
      <div className="grid gap-6 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle>7-Day Processing Activity</CardTitle>
            <CardDescription>Actual document throughput across completed, review-flagged, and failed jobs</CardDescription>
          </CardHeader>
          <CardContent>
            <div className="h-64 w-full">
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={summary.recentActivity}>
                  <CartesianGrid strokeDasharray="3 3" stroke="#e2e8f0" />
                  <XAxis dataKey="date" tick={{ fontSize: 11, fill: '#64748b' }} />
                  <YAxis allowDecimals={false} tick={{ fontSize: 11, fill: '#64748b' }} />
                  <Tooltip />
                  <Legend wrapperStyle={{ fontSize: 12 }} />
                  <Bar dataKey="completed" name="Completed" fill="#10b981" radius={[4, 4, 0, 0]} />
                  <Bar dataKey="needsReview" name="Needs Review" fill="#f59e0b" radius={[4, 4, 0, 0]} />
                  <Bar dataKey="failed" name="Failed" fill="#ef4444" radius={[4, 4, 0, 0]} />
                </BarChart>
              </ResponsiveContainer>
            </div>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Extraction Performance</CardTitle>
            <CardDescription>Measured latency and token telemetry</CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            <div className="rounded-lg border border-slate-100 bg-slate-50 p-3.5">
              <div className="flex items-center gap-2 text-xs text-slate-500">
                <Clock className="h-3.5 w-3.5 text-indigo-600" />
                Average Processing Duration
              </div>
              <p className="mt-1 text-xl font-bold text-slate-900">
                {summary.averageProcessingDurationMs.toLocaleString()} ms
              </p>
            </div>

            <div className="rounded-lg border border-slate-100 bg-slate-50 p-3.5">
              <div className="flex items-center gap-2 text-xs text-slate-500">
                <Cpu className="h-3.5 w-3.5 text-indigo-600" />
                Total LLM Tokens Consumed
              </div>
              <p className="mt-1 text-xl font-bold text-slate-900">
                {summary.totalTokensConsumed.toLocaleString()}
              </p>
            </div>

            <div className="rounded-lg border border-slate-100 bg-slate-50 p-3.5">
              <div className="flex items-center justify-between text-xs">
                <span className="text-slate-500">Active Provider</span>
                <span className="font-semibold text-slate-800">{summary.systemStatus.configuredProvider}</span>
              </div>
              <div className="mt-2 flex items-center justify-between text-xs">
                <span className="text-slate-500">Configured Model</span>
                <span className="font-mono text-[11px] text-indigo-700">{summary.systemStatus.configuredModel}</span>
              </div>
            </div>
          </CardContent>
        </Card>
      </div>

      {/* Recent Documents Table */}
      <Card>
        <CardHeader className="flex flex-row items-center justify-between">
          <div>
            <CardTitle>Recent Documents</CardTitle>
            <CardDescription>Click any document to inspect the original file and review extracted invoice fields</CardDescription>
          </div>
          <Link
            to="/documents"
            className="inline-flex items-center gap-1 text-xs font-semibold text-indigo-600 hover:text-indigo-700"
          >
            View all documents
            <ArrowRight className="h-3.5 w-3.5" />
          </Link>
        </CardHeader>
        <CardContent>
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead>
                <tr className="border-b border-slate-200 text-xs font-medium text-slate-500">
                  <th className="pb-3 pr-4">Document</th>
                  <th className="pb-3 pr-4">Supplier</th>
                  <th className="pb-3 pr-4">Invoice #</th>
                  <th className="pb-3 pr-4">Total</th>
                  <th className="pb-3 pr-4">Status</th>
                  <th className="pb-3 pr-4">Uploaded</th>
                  <th className="pb-3 text-right">Action</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {summary.recentDocuments.map((doc) => (
                  <tr key={doc.id} className="hover:bg-slate-50/80">
                    <td className="py-3 pr-4">
                      <div className="flex items-center gap-2">
                        <span className="font-medium text-slate-900">{doc.originalFileName}</span>
                        {doc.isDemoDocument && (
                          <Badge variant="outline" className="text-[10px]">
                            Demo
                          </Badge>
                        )}
                        {doc.hasHumanCorrections && (
                          <Badge variant="purple" className="text-[10px]">
                            Edited
                          </Badge>
                        )}
                      </div>
                    </td>
                    <td className="py-3 pr-4 text-slate-600">{doc.supplierName ?? '—'}</td>
                    <td className="py-3 pr-4 font-mono text-xs text-slate-700">{doc.invoiceNumber ?? '—'}</td>
                    <td className="py-3 pr-4 font-medium text-slate-900">
                      {formatCurrency(doc.totalAmount, doc.currency)}
                    </td>
                    <td className="py-3 pr-4">
                      <StatusBadge status={doc.status} />
                    </td>
                    <td className="py-3 pr-4 text-xs text-slate-500">{formatDateTime(doc.createdAt)}</td>
                    <td className="py-3 text-right">
                      <Button variant="outline" size="sm" onClick={() => navigate(`/documents/${doc.id}`)}>
                        Review
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </CardContent>
      </Card>
    </div>
  )
}
