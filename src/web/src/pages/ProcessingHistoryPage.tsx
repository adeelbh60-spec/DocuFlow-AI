import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { CheckCircle2, Clock, Cpu, XCircle } from 'lucide-react'
import { api } from '../lib/api'
import { formatDateTime } from '../lib/utils'
import { Badge, Button, Card, CardContent, CardDescription, CardHeader, CardTitle } from '../components/ui/primitives'

export function ProcessingHistoryPage() {
  const [page, setPage] = useState(1)

  const { data, isLoading, isError, error } = useQuery({
    queryKey: ['processing-history', page],
    queryFn: () => api.getProcessingHistory(page, 20),
    refetchInterval: 6000,
  })

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold tracking-tight text-slate-900">Processing History</h1>
        <p className="mt-1 text-sm text-slate-500">
          Complete execution log of every AI extraction job attempt, retry cycle, model identifier, latency, and token count.
        </p>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Execution Telemetry Log</CardTitle>
          <CardDescription>Durable job execution records persisted in PostgreSQL</CardDescription>
        </CardHeader>
        <CardContent className="p-0">
          {isLoading ? (
            <div className="p-8 text-center text-sm text-slate-500">Loading processing history...</div>
          ) : isError ? (
            <div className="p-8 text-center text-sm text-rose-600" role="alert">
              {(error as Error)?.message ?? 'Failed to load history.'}
            </div>
          ) : !data || data.items.length === 0 ? (
            <div className="p-10 text-center text-sm text-slate-500">No processing attempts recorded yet.</div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead>
                  <tr className="border-b border-slate-200 bg-slate-50 text-xs font-semibold text-slate-600">
                    <th className="px-4 py-3">Document</th>
                    <th className="px-4 py-3">Attempt</th>
                    <th className="px-4 py-3">Model Used</th>
                    <th className="px-4 py-3">Started</th>
                    <th className="px-4 py-3">Completed</th>
                    <th className="px-4 py-3">Duration</th>
                    <th className="px-4 py-3">Token Usage</th>
                    <th className="px-4 py-3">Outcome</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {data.items.map((att) => (
                    <tr key={att.id} className="hover:bg-slate-50/70">
                      <td className="px-4 py-3.5">
                        <Link
                          to={`/documents/${att.documentId}`}
                          className="font-medium text-slate-900 hover:text-indigo-600"
                        >
                          {att.documentName}
                        </Link>
                      </td>
                      <td className="px-4 py-3.5 text-xs text-slate-600">
                        #{att.attemptNumber}
                        {att.attemptNumber > 1 && (
                          <Badge variant="warning" className="ml-1.5 text-[10px]">
                            Retry
                          </Badge>
                        )}
                      </td>
                      <td className="px-4 py-3.5">
                        <div className="flex flex-col">
                          <span className="font-mono text-xs text-slate-800">{att.modelName}</span>
                          <span className="text-[11px] text-slate-400">
                            {att.providerName} {att.isRecordedDemo ? '(Recorded Demo)' : '(Live API)'}
                          </span>
                        </div>
                      </td>
                      <td className="px-4 py-3.5 text-xs text-slate-500">{formatDateTime(att.startedAt)}</td>
                      <td className="px-4 py-3.5 text-xs text-slate-500">{formatDateTime(att.completedAt)}</td>
                      <td className="px-4 py-3.5 text-xs font-medium text-slate-700">
                        <span className="inline-flex items-center gap-1">
                          <Clock className="h-3 w-3 text-slate-400" />
                          {att.durationMs.toLocaleString()} ms
                        </span>
                      </td>
                      <td className="px-4 py-3.5 text-xs text-slate-600">
                        <span className="inline-flex items-center gap-1">
                          <Cpu className="h-3 w-3 text-slate-400" />
                          {att.totalTokens !== null ? att.totalTokens.toLocaleString() : '0'}
                        </span>
                      </td>
                      <td className="px-4 py-3.5">
                        {att.isSuccess ? (
                          <div className="flex items-center gap-1.5">
                            <CheckCircle2 className="h-4 w-4 text-emerald-600" />
                            <span className="text-xs font-medium text-emerald-700">
                              Success {att.validationOutcome ? `(${att.validationOutcome})` : ''}
                            </span>
                          </div>
                        ) : (
                          <div>
                            <div className="flex items-center gap-1.5">
                              <XCircle className="h-4 w-4 text-rose-600" />
                              <span className="text-xs font-medium text-rose-700">Failed</span>
                            </div>
                            {att.errorMessage && (
                              <p className="mt-0.5 max-w-xs truncate text-[11px] text-rose-600" title={att.errorMessage}>
                                {att.errorMessage}
                              </p>
                            )}
                          </div>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {data && data.totalPages > 1 && (
            <div className="flex items-center justify-between border-t border-slate-200 px-4 py-3 text-xs text-slate-600">
              <span>
                Page {data.page} of {data.totalPages}
              </span>
              <div className="flex gap-2">
                <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                  Previous
                </Button>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={page >= data.totalPages}
                  onClick={() => setPage((p) => p + 1)}
                >
                  Next
                </Button>
              </div>
            </div>
          )}
        </CardContent>
      </Card>
    </div>
  )
}
