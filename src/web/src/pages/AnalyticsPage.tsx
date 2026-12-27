import { useQuery } from '@tanstack/react-query'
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
import { Award, CheckCircle2, Clock, Cpu, ShieldAlert } from 'lucide-react'
import { api } from '../lib/api'
import { Badge, Card, CardContent, CardDescription, CardHeader, CardTitle } from '../components/ui/primitives'

export function AnalyticsPage() {
  const { data, isLoading, isError, error } = useQuery({
    queryKey: ['ai-analytics'],
    queryFn: api.getAnalytics,
  })

  if (isLoading) {
    return <div className="py-12 text-center text-sm text-slate-500">Loading AI analytics and benchmark reports...</div>
  }

  if (isError || !data) {
    return (
      <Card className="border-rose-200 bg-rose-50 p-6">
        <p className="text-sm font-semibold text-rose-800">Failed to load analytics</p>
        <p className="mt-1 text-xs text-rose-700">{(error as Error)?.message}</p>
      </Card>
    )
  }

  const benchmark = data.benchmarkReport
  const fieldChartData = benchmark
    ? Object.keys(benchmark.models[0]?.fieldAccuracies ?? {}).map((field) => {
        const entry: Record<string, string | number> = { field }
        for (const m of benchmark.models) {
          entry[m.model] = m.fieldAccuracies[field] ?? 0
        }
        return entry
      })
    : []

  const barColors = ['#4f46e5', '#0ea5e9', '#10b981']

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold tracking-tight text-slate-900">AI Analytics & Ground-Truth Benchmarks</h1>
        <p className="mt-1 text-sm text-slate-500">
          Separates operational API execution success, deterministic validation reconciliation rate, and actual
          field-level extraction accuracy measured against labeled ground-truth invoices.
        </p>
      </div>

      {/* Top Operational Telemetry Cards */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <Card>
          <CardContent className="p-5">
            <div className="flex items-center justify-between text-xs text-slate-500">
              <span>API Processing Success Rate</span>
              <CheckCircle2 className="h-4 w-4 text-emerald-600" />
            </div>
            <p className="mt-2 text-2xl font-bold text-slate-900">{data.processingSuccessRatePercent}%</p>
            <p className="mt-1 text-xs text-slate-500">
              {data.successfulAttempts} / {data.totalExtractionAttempts} job attempts returned valid schema
            </p>
          </CardContent>
        </Card>

        <Card>
          <CardContent className="p-5">
            <div className="flex items-center justify-between text-xs text-slate-500">
              <span>Validation Reconciliation Rate</span>
              <ShieldAlert className="h-4 w-4 text-amber-600" />
            </div>
            <p className="mt-2 text-2xl font-bold text-slate-900">{data.validationCleanRatePercent}%</p>
            <p className="mt-1 text-xs text-slate-500">Passed deterministic math & required-field checks</p>
          </CardContent>
        </Card>

        <Card>
          <CardContent className="p-5">
            <div className="flex items-center justify-between text-xs text-slate-500">
              <span>Average Extraction Latency</span>
              <Clock className="h-4 w-4 text-indigo-600" />
            </div>
            <p className="mt-2 text-2xl font-bold text-slate-900">{data.averageLatencyMs.toLocaleString()} ms</p>
            <p className="mt-1 text-xs text-slate-500">End-to-end document preparation + provider call</p>
          </CardContent>
        </Card>

        <Card>
          <CardContent className="p-5">
            <div className="flex items-center justify-between text-xs text-slate-500">
              <span>Cumulative Token Usage</span>
              <Cpu className="h-4 w-4 text-indigo-600" />
            </div>
            <p className="mt-2 text-2xl font-bold text-slate-900">{data.totalTokens.toLocaleString()}</p>
            <p className="mt-1 text-xs text-slate-500">
              {data.totalPromptTokens.toLocaleString()} prompt · {data.totalCompletionTokens.toLocaleString()} completion
            </p>
          </CardContent>
        </Card>
      </div>

      {/* Ground-Truth Benchmark Evaluation Section */}
      {benchmark && (
        <Card>
          <CardHeader className="flex flex-col justify-between gap-2 sm:flex-row sm:items-center">
            <div>
              <div className="flex items-center gap-2">
                <Award className="h-4 w-4 text-indigo-600" />
                <CardTitle>Measured Ground-Truth Accuracy ({benchmark.datasetName})</CardTitle>
              </div>
              <CardDescription>
                Evaluated across {benchmark.invoiceCount} labeled synthetic PDF & scanned PNG invoices · Generated{' '}
                {benchmark.generatedAt}
              </CardDescription>
            </div>
            <Badge variant="default">Verified Ground-Truth Dataset</Badge>
          </CardHeader>
          <CardContent className="space-y-6">
            {/* Model Comparison Table */}
            <div className="overflow-x-auto rounded-xl border border-slate-200">
              <table className="w-full text-left text-xs">
                <thead className="border-b border-slate-200 bg-slate-50 font-semibold text-slate-600">
                  <tr>
                    <th className="px-4 py-3">Provider</th>
                    <th className="px-4 py-3">Model</th>
                    <th className="px-4 py-3">Docs</th>
                    <th className="px-4 py-3">Overall Field Acc</th>
                    <th className="px-4 py-3">Exact Match Acc</th>
                    <th className="px-4 py-3">Monetary Acc (±0.02)</th>
                    <th className="px-4 py-3">Avg Latency</th>
                    <th className="px-4 py-3">Total Tokens</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {benchmark.models.map((m) => (
                    <tr key={m.model} className="hover:bg-slate-50">
                      <td className="px-4 py-3 font-medium text-slate-900">{m.provider}</td>
                      <td className="px-4 py-3 font-mono text-indigo-700">{m.model}</td>
                      <td className="px-4 py-3">{m.evaluatedDocuments}</td>
                      <td className="px-4 py-3 font-bold text-emerald-700">{m.overallFieldAccuracyPercent}%</td>
                      <td className="px-4 py-3">{m.exactMatchAccuracyPercent}%</td>
                      <td className="px-4 py-3">{m.numericToleranceAccuracyPercent}%</td>
                      <td className="px-4 py-3">{m.averageLatencyMs.toLocaleString()} ms</td>
                      <td className="px-4 py-3">{m.totalTokens.toLocaleString()}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            {/* Per-Field Accuracy Chart */}
            <div>
              <h4 className="mb-3 text-xs font-bold uppercase tracking-wider text-slate-500">
                Field-Level Extraction Accuracy Comparison (%)
              </h4>
              <div className="h-72 w-full">
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={fieldChartData}>
                    <CartesianGrid strokeDasharray="3 3" stroke="#e2e8f0" />
                    <XAxis dataKey="field" tick={{ fontSize: 11, fill: '#475569' }} />
                    <YAxis domain={[0, 100]} tick={{ fontSize: 11, fill: '#475569' }} />
                    <Tooltip />
                    <Legend wrapperStyle={{ fontSize: 12 }} />
                    {benchmark.models.map((m, idx) => (
                      <Bar
                        key={m.model}
                        dataKey={m.model}
                        name={`${m.provider}: ${m.model}`}
                        fill={barColors[idx % barColors.length]}
                        radius={[4, 4, 0, 0]}
                      />
                    ))}
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </div>
          </CardContent>
        </Card>
      )}

      {/* Runtime Model Telemetry & Top Validation Failures */}
      <div className="grid gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>Runtime Model & Provider Breakdown</CardTitle>
            <CardDescription>Actual workload processed by this workspace database</CardDescription>
          </CardHeader>
          <CardContent>
            <div className="divide-y divide-slate-100">
              {data.modelBreakdown.map((m) => (
                <div key={`${m.providerName}-${m.modelName}`} className="flex items-center justify-between py-3 text-xs">
                  <div>
                    <p className="font-mono font-semibold text-slate-900">{m.modelName}</p>
                    <p className="text-slate-500">
                      {m.providerName} · {m.isRecordedDemo ? 'Zero-cost Recorded Demo' : 'Live Multimodal API'}
                    </p>
                  </div>
                  <div className="text-right">
                    <p className="font-semibold text-slate-900">
                      {m.successCount}/{m.attemptCount} succeeded
                    </p>
                    <p className="text-slate-500">
                      Avg {m.averageDurationMs} ms · {m.totalTokens.toLocaleString()} tokens
                    </p>
                  </div>
                </div>
              ))}
            </div>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Top Validation Findings</CardTitle>
            <CardDescription>Most frequent deterministic anomalies caught post-extraction</CardDescription>
          </CardHeader>
          <CardContent>
            {data.topValidationFindings.length === 0 ? (
              <p className="py-6 text-xs text-slate-500">No warning or error validation findings recorded.</p>
            ) : (
              <div className="space-y-3">
                {data.topValidationFindings.map((vf) => (
                  <div key={`${vf.ruleCode}-${vf.severity}`} className="flex items-center justify-between text-xs">
                    <div className="flex items-center gap-2">
                      <Badge variant={vf.severity === 'Error' ? 'destructive' : 'warning'}>{vf.severity}</Badge>
                      <span className="font-mono text-slate-800">{vf.ruleCode}</span>
                    </div>
                    <span className="font-semibold text-slate-900">{vf.count} doc(s)</span>
                  </div>
                ))}
              </div>
            )}
          </CardContent>
        </Card>
      </div>
    </div>
  )
}
