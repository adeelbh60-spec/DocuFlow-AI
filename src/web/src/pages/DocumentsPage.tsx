import { useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  ArrowUpDown,
  Download,
  Eye,
  FileText,
  RefreshCw,
  Search,
  Trash2,
  UploadCloud,
} from 'lucide-react'
import { api } from '../lib/api'
import { formatBytes, formatCurrency, formatDateTime } from '../lib/utils'
import { Badge, Button, Card, CardContent, Input, StatusBadge } from '../components/ui/primitives'

const STATUS_OPTIONS = ['All', 'Completed', 'NeedsReview', 'Approved', 'Queued', 'Processing', 'Failed']
const TYPE_OPTIONS = ['All', 'Invoice', 'Receipt', 'PurchaseOrder', 'Other']

export function DocumentsPage() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [searchParams, setSearchParams] = useSearchParams()

  const [search, setSearch] = useState(searchParams.get('search') ?? '')
  const [status, setStatus] = useState(searchParams.get('status') ?? 'All')
  const [documentType, setDocumentType] = useState('All')
  const [sortBy, setSortBy] = useState('createdAt')
  const [sortDirection, setSortDirection] = useState<'asc' | 'desc'>('desc')
  const [page, setPage] = useState(1)
  const [actionError, setActionError] = useState<string | null>(null)

  const { data, isLoading, isError, error } = useQuery({
    queryKey: ['documents', { page, search, status, documentType, sortBy, sortDirection }],
    queryFn: () =>
      api.getDocuments({
        page,
        pageSize: 12,
        search: search.trim() || undefined,
        status,
        documentType,
        sortBy,
        sortDirection,
      }),
    refetchInterval: 5000,
  })

  const retryMutation = useMutation({
    mutationFn: (id: string) => api.retryExtraction(id),
    onSuccess: () => {
      setActionError(null)
      queryClient.invalidateQueries({ queryKey: ['documents'] })
    },
    onError: (err: Error) => setActionError(err.message),
  })

  const deleteMutation = useMutation({
    mutationFn: (id: string) => api.deleteDocument(id),
    onSuccess: () => {
      setActionError(null)
      queryClient.invalidateQueries({ queryKey: ['documents'] })
      queryClient.invalidateQueries({ queryKey: ['dashboard-summary'] })
    },
    onError: (err: Error) => setActionError(err.message),
  })

  const toggleSort = (field: string) => {
    if (sortBy === field) {
      setSortDirection((d) => (d === 'asc' ? 'desc' : 'asc'))
    } else {
      setSortBy(field)
      setSortDirection('desc')
    }
    setPage(1)
  }

  return (
    <div className="space-y-6">
      <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-center">
        <div>
          <h1 className="text-2xl font-bold tracking-tight text-slate-900">Documents</h1>
          <p className="mt-1 text-sm text-slate-500">
            Search, filter, audit, and export extracted structured data across all uploaded business documents.
          </p>
        </div>
        <Button onClick={() => navigate('/upload')}>
          <UploadCloud className="h-4 w-4" />
          Upload Documents
        </Button>
      </div>

      {actionError && (
        <div
          role="alert"
          className="rounded-xl border border-rose-200 bg-rose-50 px-4 py-3 text-xs font-medium text-rose-800"
        >
          {actionError}
        </div>
      )}

      {/* Filter & Search Toolbar */}
      <Card>
        <CardContent className="p-4">
          <div className="flex flex-col gap-3 md:flex-row md:items-center">
            <div className="relative flex-1">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
              <Input
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value)
                  setPage(1)
                  setSearchParams(e.target.value ? { search: e.target.value } : {})
                }}
                placeholder="Filter by filename, supplier, customer, or invoice number..."
                className="pl-9"
              />
            </div>

            <div className="flex flex-wrap items-center gap-2">
              <select
                aria-label="Filter by status"
                value={status}
                onChange={(e) => {
                  setStatus(e.target.value)
                  setPage(1)
                }}
                className="h-9 rounded-lg border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 focus:outline-none focus:ring-2 focus:ring-indigo-500"
              >
                {STATUS_OPTIONS.map((opt) => (
                  <option key={opt} value={opt}>
                    Status: {opt}
                  </option>
                ))}
              </select>

              <select
                aria-label="Filter by document type"
                value={documentType}
                onChange={(e) => {
                  setDocumentType(e.target.value)
                  setPage(1)
                }}
                className="h-9 rounded-lg border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 focus:outline-none focus:ring-2 focus:ring-indigo-500"
              >
                {TYPE_OPTIONS.map((opt) => (
                  <option key={opt} value={opt}>
                    Type: {opt}
                  </option>
                ))}
              </select>
            </div>
          </div>
        </CardContent>
      </Card>

      {/* Documents Data Table */}
      <Card>
        <CardContent className="p-0">
          {isLoading ? (
            <div className="p-8 text-center text-sm text-slate-500">Loading documents...</div>
          ) : isError ? (
            <div className="p-8 text-center text-sm text-rose-600" role="alert">
              {(error as Error)?.message || 'Failed to load documents.'}
            </div>
          ) : !data || data.items.length === 0 ? (
            <div className="flex flex-col items-center justify-center p-12 text-center">
              <FileText className="h-10 w-10 text-slate-300" />
              <p className="mt-3 text-sm font-semibold text-slate-900">No matching documents found</p>
              <p className="mt-1 text-xs text-slate-500">
                Try clearing your search filters or upload a new PDF/image invoice.
              </p>
            </div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead>
                  <tr className="border-b border-slate-200 bg-slate-50/80 text-xs font-semibold text-slate-600">
                    <th className="px-4 py-3">
                      <button
                        type="button"
                        onClick={() => toggleSort('fileName')}
                        className="inline-flex items-center gap-1 hover:text-slate-900 cursor-pointer"
                      >
                        Document Name <ArrowUpDown className="h-3 w-3" />
                      </button>
                    </th>
                    <th className="px-4 py-3">Type</th>
                    <th className="px-4 py-3">
                      <button
                        type="button"
                        onClick={() => toggleSort('supplierName')}
                        className="inline-flex items-center gap-1 hover:text-slate-900 cursor-pointer"
                      >
                        Supplier <ArrowUpDown className="h-3 w-3" />
                      </button>
                    </th>
                    <th className="px-4 py-3">
                      <button
                        type="button"
                        onClick={() => toggleSort('invoiceNumber')}
                        className="inline-flex items-center gap-1 hover:text-slate-900 cursor-pointer"
                      >
                        Invoice # <ArrowUpDown className="h-3 w-3" />
                      </button>
                    </th>
                    <th className="px-4 py-3">
                      <button
                        type="button"
                        onClick={() => toggleSort('totalAmount')}
                        className="inline-flex items-center gap-1 hover:text-slate-900 cursor-pointer"
                      >
                        Total Amount <ArrowUpDown className="h-3 w-3" />
                      </button>
                    </th>
                    <th className="px-4 py-3">
                      <button
                        type="button"
                        onClick={() => toggleSort('createdAt')}
                        className="inline-flex items-center gap-1 hover:text-slate-900 cursor-pointer"
                      >
                        Upload Date <ArrowUpDown className="h-3 w-3" />
                      </button>
                    </th>
                    <th className="px-4 py-3">Status</th>
                    <th className="px-4 py-3 text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {data.items.map((doc) => (
                    <tr key={doc.id} className="hover:bg-slate-50/70 transition-colors">
                      <td className="px-4 py-3.5">
                        <div className="flex flex-col">
                          <button
                            type="button"
                            onClick={() => navigate(`/documents/${doc.id}`)}
                            className="text-left font-medium text-slate-900 hover:text-indigo-600 cursor-pointer"
                          >
                            {doc.originalFileName}
                          </button>
                          <div className="mt-1 flex flex-wrap items-center gap-1.5 text-[11px] text-slate-400">
                            <span>{formatBytes(doc.fileSizeBytes)}</span>
                            <span>· {doc.pageCount} pg</span>
                            {doc.isDemoDocument && (
                              <Badge variant="outline" className="px-1.5 py-0 text-[10px]">
                                Demo
                              </Badge>
                            )}
                            {doc.isRecordedResult && !doc.isDemoDocument && (
                              <Badge variant="secondary" className="px-1.5 py-0 text-[10px]">
                                Recorded
                              </Badge>
                            )}
                            {doc.isDuplicate && (
                              <Badge variant="warning" className="px-1.5 py-0 text-[10px]">
                                Duplicate
                              </Badge>
                            )}
                            {doc.hasHumanCorrections && (
                              <Badge variant="purple" className="px-1.5 py-0 text-[10px]">
                                Human Edited
                              </Badge>
                            )}
                          </div>
                        </div>
                      </td>
                      <td className="px-4 py-3.5 text-xs text-slate-600">{doc.documentType}</td>
                      <td className="px-4 py-3.5 text-slate-700">{doc.supplierName ?? '—'}</td>
                      <td className="px-4 py-3.5 font-mono text-xs text-slate-700">
                        {doc.invoiceNumber ?? '—'}
                      </td>
                      <td className="px-4 py-3.5 font-semibold text-slate-900">
                        {formatCurrency(doc.totalAmount, doc.currency)}
                      </td>
                      <td className="px-4 py-3.5 text-xs text-slate-500">{formatDateTime(doc.createdAt)}</td>
                      <td className="px-4 py-3.5">
                        <div className="flex flex-col items-start gap-1">
                          <StatusBadge status={doc.status} />
                          {(doc.errorCount > 0 || doc.warningCount > 0) && (
                            <span className="text-[11px] text-slate-500">
                              {doc.errorCount > 0 ? `${doc.errorCount} err ` : ''}
                              {doc.warningCount > 0 ? `${doc.warningCount} warn` : ''}
                            </span>
                          )}
                        </div>
                      </td>
                      <td className="px-4 py-3.5 text-right">
                        <div className="inline-flex items-center gap-1">
                          <Button
                            variant="outline"
                            size="sm"
                            onClick={() => navigate(`/documents/${doc.id}`)}
                            title="Review extraction"
                          >
                            <Eye className="h-3.5 w-3.5" />
                            Review
                          </Button>
                          {doc.validationOutcome && (
                            <Button
                              variant="outline"
                              size="icon"
                              onClick={() =>
                                void api.downloadAuthenticatedFile(
                                  api.getExportUrl(doc.id, 'csv'),
                                  `${doc.originalFileName.replace(/\.[^.]+$/, '')}-extraction.csv`,
                                )
                              }
                              title="Export CSV"
                            >
                              <Download className="h-3.5 w-3.5" />
                            </Button>
                          )}
                          {doc.status === 'Failed' && (
                            <Button
                              variant="outline"
                              size="icon"
                              onClick={() => retryMutation.mutate(doc.id)}
                              title="Retry extraction"
                            >
                              <RefreshCw className="h-3.5 w-3.5" />
                            </Button>
                          )}
                          {!doc.isDemoDocument && (
                            <Button
                              variant="ghost"
                              size="icon"
                              onClick={() => deleteMutation.mutate(doc.id)}
                              title="Delete document"
                              className="text-slate-400 hover:text-rose-600"
                            >
                              <Trash2 className="h-3.5 w-3.5" />
                            </Button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {/* Pagination Footer */}
          {data && data.totalPages > 1 && (
            <div className="flex items-center justify-between border-t border-slate-200 px-4 py-3 text-xs text-slate-600">
              <span>
                Page {data.page} of {data.totalPages} ({data.totalCount} total documents)
              </span>
              <div className="flex items-center gap-2">
                <Button
                  variant="outline"
                  size="sm"
                  disabled={page <= 1}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                >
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
