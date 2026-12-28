import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useFieldArray, useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  AlertCircle,
  AlertTriangle,
  ArrowLeft,
  CheckCircle2,
  ChevronLeft,
  ChevronRight,
  Download,
  FileJson,
  FileSpreadsheet,
  Info,
  Loader2,
  Plus,
  RefreshCw,
  Save,
  Sparkles,
  Trash2,
  UserCheck,
  ZoomIn,
  ZoomOut,
} from 'lucide-react'
import { api } from '../lib/api'
import { cn, formatBytes, formatDateTime } from '../lib/utils'
import type { ReviewExtractionRequest } from '../types/api'
import { Badge, Button, Card, CardContent, Input, Label, StatusBadge } from '../components/ui/primitives'

const optionalNumber = z.preprocess(
  (v) => (v === '' || v === null || v === undefined || Number.isNaN(Number(v)) ? null : Number(v)),
  z.number().nullable(),
)

const reviewSchema = z.object({
  documentType: z.string().min(1),
  invoiceNumber: z.string().max(120).nullable().optional(),
  invoiceDate: z
    .string()
    .nullable()
    .optional()
    .refine((v) => !v || /^\d{4}-\d{2}-\d{2}$/.test(v), 'Use ISO date YYYY-MM-DD'),
  dueDate: z
    .string()
    .nullable()
    .optional()
    .refine((v) => !v || /^\d{4}-\d{2}-\d{2}$/.test(v), 'Use ISO date YYYY-MM-DD'),
  currency: z
    .string()
    .nullable()
    .optional()
    .refine((v) => !v || v.trim().length === 3, 'Must be 3-letter ISO currency (e.g. USD)'),
  supplierName: z.string().nullable().optional(),
  supplierAddress: z.string().nullable().optional(),
  supplierTaxId: z.string().nullable().optional(),
  supplierEmail: z.string().nullable().optional(),
  customerName: z.string().nullable().optional(),
  customerAddress: z.string().nullable().optional(),
  customerTaxId: z.string().nullable().optional(),
  subtotal: optionalNumber,
  taxAmount: optionalNumber,
  discount: optionalNumber,
  total: optionalNumber,
  paymentTerms: z.string().nullable().optional(),
  paymentReference: z.string().nullable().optional(),
  reviewNotes: z.string().max(2000).nullable().optional(),
  lineItems: z.array(
    z.object({
      description: z.string().nullable().optional(),
      quantity: optionalNumber,
      unitPrice: optionalNumber,
      taxRate: optionalNumber,
      taxAmount: optionalNumber,
      total: optionalNumber,
    }),
  ),
})

type ReviewFormValues = z.infer<typeof reviewSchema>

function FieldOriginTag({ correctedFields, path }: { correctedFields: string[]; path: string }) {
  const isHuman = correctedFields.includes(path)
  return isHuman ? (
    <span className="inline-flex items-center gap-1 rounded bg-violet-50 px-1.5 py-0.5 text-[10px] font-semibold text-violet-700 border border-violet-200">
      <UserCheck className="h-2.5 w-2.5" /> Human Corrected
    </span>
  ) : (
    <span className="inline-flex items-center gap-1 rounded bg-slate-100 px-1.5 py-0.5 text-[10px] font-medium text-slate-500">
      <Sparkles className="h-2.5 w-2.5" /> AI Extracted
    </span>
  )
}

export function DocumentReviewPage() {
  const { id } = useParams<{ id: string }>()
  const queryClient = useQueryClient()

  const [zoom, setZoom] = useState(100)
  const [currentPage, setCurrentPage] = useState(1)
  const [activeTab, setActiveTab] = useState<'fields' | 'audit' | 'raw'>('fields')
  const [feedbackBanner, setFeedbackBanner] = useState<{ type: 'success' | 'error'; text: string } | null>(null)
  const [pdfBlobUrl, setPdfBlobUrl] = useState<string | null>(null)
  const [pdfLoading, setPdfLoading] = useState(false)
  const [pdfLoadError, setPdfLoadError] = useState<string | null>(null)

  const { data: doc, isLoading, isError, error } = useQuery({
    queryKey: ['document', id],
    queryFn: () => api.getDocument(id!),
    enabled: Boolean(id),
    refetchInterval: (query) => {
      const status = query.state.data?.status
      return status && ['Uploaded', 'Queued', 'Processing'].includes(status) ? 1200 : false
    },
  })

  const form = useForm<ReviewFormValues>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(reviewSchema) as any,
    defaultValues: {
      documentType: 'Invoice',
      lineItems: [],
    },
  })

  const { fields: lineItemFields, append, remove } = useFieldArray({
    control: form.control,
    name: 'lineItems',
  })

  useEffect(() => {
    if (!doc?.extraction) return
    const inv = doc.extraction.invoice
    form.reset({
      documentType: doc.extraction.detectedDocumentType || 'Invoice',
      invoiceNumber: inv?.invoiceNumber ?? '',
      invoiceDate: inv?.invoiceDate ?? '',
      dueDate: inv?.dueDate ?? '',
      currency: inv?.currency ?? '',
      supplierName: inv?.supplier.name ?? '',
      supplierAddress: inv?.supplier.address ?? '',
      supplierTaxId: inv?.supplier.taxId ?? '',
      supplierEmail: inv?.supplier.email ?? '',
      customerName: inv?.customer.name ?? '',
      customerAddress: inv?.customer.address ?? '',
      customerTaxId: inv?.customer.taxId ?? '',
      subtotal: inv?.subtotal ?? null,
      taxAmount: inv?.taxAmount ?? null,
      discount: inv?.discount ?? null,
      total: inv?.total ?? null,
      paymentTerms: inv?.paymentTerms ?? '',
      paymentReference: inv?.paymentReference ?? '',
      reviewNotes: doc.extraction.reviewNotes ?? '',
      lineItems:
        inv?.lineItems.map((li) => ({
          description: li.description ?? '',
          quantity: li.quantity,
          unitPrice: li.unitPrice,
          taxRate: li.taxRate,
          taxAmount: li.taxAmount,
          total: li.total,
        })) ?? [],
    })
  }, [doc?.extraction, form])

  useEffect(() => {
    if (!doc || !doc.contentType.toLowerCase().includes('pdf')) {
      setPdfBlobUrl(null)
      setPdfLoadError(null)
      return
    }

    let revoked = false
    let createdUrl: string | null = null
    const controller = new AbortController()
    const targetUrl = api.getDocumentFileUrl(doc.id, false)

    setPdfLoading(true)
    setPdfLoadError(null)

    fetch(targetUrl, { signal: controller.signal })
      .then(async (res) => {
        if (!res.ok) {
          throw new Error(`Failed to load PDF preview (HTTP ${res.status})`)
        }
        const buffer = await res.arrayBuffer()
        return new Blob([buffer], { type: 'application/pdf' })
      })
      .then((blob) => {
        if (revoked) return
        if (typeof URL.createObjectURL === 'function') {
          createdUrl = URL.createObjectURL(blob)
          setPdfBlobUrl(createdUrl)
        } else {
          setPdfBlobUrl(targetUrl)
        }
      })
      .catch((err: unknown) => {
        if (revoked || (err instanceof DOMException && err.name === 'AbortError')) return
        setPdfLoadError((err as Error)?.message ?? 'Unable to load PDF preview.')
      })
      .finally(() => {
        if (!revoked) setPdfLoading(false)
      })

    return () => {
      revoked = true
      controller.abort()
      if (createdUrl && typeof URL.revokeObjectURL === 'function') {
        URL.revokeObjectURL(createdUrl)
      }
    }
  }, [doc?.id, doc?.contentType])

  const reviewMutation = useMutation({
    mutationFn: ({ values, approve }: { values: ReviewFormValues; approve: boolean }) => {
      const payload: ReviewExtractionRequest = {
        documentType: values.documentType,
        invoiceNumber: values.invoiceNumber || null,
        invoiceDate: values.invoiceDate || null,
        dueDate: values.dueDate || null,
        currency: values.currency ? values.currency.toUpperCase() : null,
        supplier: {
          name: values.supplierName || null,
          address: values.supplierAddress || null,
          taxId: values.supplierTaxId || null,
          email: values.supplierEmail || null,
        },
        customer: {
          name: values.customerName || null,
          address: values.customerAddress || null,
          taxId: values.customerTaxId || null,
          email: null,
        },
        subtotal: values.subtotal,
        taxAmount: values.taxAmount,
        discount: values.discount,
        total: values.total,
        paymentTerms: values.paymentTerms || null,
        paymentReference: values.paymentReference || null,
        reviewNotes: values.reviewNotes || null,
        lineItems: values.lineItems.map((li) => ({
          description: li.description || null,
          quantity: li.quantity,
          unitPrice: li.unitPrice,
          taxRate: li.taxRate,
          taxAmount: li.taxAmount,
          total: li.total,
        })),
        approve,
      }
      return api.reviewExtraction(id!, payload)
    },
    onSuccess: (_, vars) => {
      setFeedbackBanner({
        type: 'success',
        text: vars.approve
          ? 'Extraction approved and audit trail recorded.'
          : 'Human corrections saved and business validation re-evaluated.',
      })
      queryClient.invalidateQueries({ queryKey: ['document', id] })
      queryClient.invalidateQueries({ queryKey: ['documents'] })
      queryClient.invalidateQueries({ queryKey: ['dashboard-summary'] })
    },
    onError: (err: Error) => {
      setFeedbackBanner({ type: 'error', text: err.message })
    },
  })

  const retryMutation = useMutation({
    mutationFn: () => api.retryExtraction(id!),
    onSuccess: () => {
      setFeedbackBanner({ type: 'success', text: 'Re-queued document for AI extraction.' })
      queryClient.invalidateQueries({ queryKey: ['document', id] })
    },
    onError: (err: Error) => {
      setFeedbackBanner({ type: 'error', text: err.message })
    },
  })

  if (isLoading) {
    return (
      <div className="flex items-center justify-center py-20 text-sm text-slate-500">
        <Loader2 className="mr-2 h-4 w-4 animate-spin" /> Loading document workspace...
      </div>
    )
  }

  if (isError || !doc) {
    return (
      <Card className="border-rose-200 bg-rose-50 p-6">
        <p className="text-sm font-semibold text-rose-800">Document unavailable</p>
        <p className="mt-1 text-xs text-rose-700">{(error as Error)?.message ?? 'Not found.'}</p>
        <Link to="/documents" className="mt-4 inline-block text-xs font-semibold text-indigo-600">
          ← Back to Documents
        </Link>
      </Card>
    )
  }

  const extraction = doc.extraction
  const corrected = extraction?.correctedFields ?? []
  const isPdf = doc.contentType.toLowerCase().includes('pdf')
  const fileUrl = api.getDocumentFileUrl(doc.id, false)

  const submitForm = (approve: boolean) => {
    form.handleSubmit((values) => {
      reviewMutation.mutate({ values, approve })
    })()
  }

  return (
    <div className="space-y-4">
      {/* Top Action Header */}
      <div className="flex flex-col justify-between gap-4 rounded-xl border border-slate-200 bg-white p-4 lg:flex-row lg:items-center">
        <div className="space-y-1">
          <div className="flex flex-wrap items-center gap-2">
            <Link
              to="/documents"
              className="inline-flex items-center gap-1 text-xs font-medium text-slate-500 hover:text-slate-900"
            >
              <ArrowLeft className="h-3.5 w-3.5" /> Documents
            </Link>
            <span className="text-slate-300">/</span>
            <h1 className="text-base font-bold text-slate-900">{doc.originalFileName}</h1>
            <StatusBadge status={doc.status} />
            {doc.isRecordedResult ? (
              <Badge variant="warning">Recorded Demo Result</Badge>
            ) : (
              <Badge variant="default">Live AI ({extraction?.modelName ?? 'Groq'})</Badge>
            )}
            {extraction?.hasHumanCorrections && <Badge variant="purple">Human Corrected</Badge>}
          </div>
          <p className="text-xs text-slate-500">
            {formatBytes(doc.fileSizeBytes)} · {doc.pageCount} page(s) · SHA-256:{' '}
            <span className="font-mono">{doc.fileHashSha256.slice(0, 14)}…</span>
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <Button
            variant="outline"
            size="sm"
            onClick={() => retryMutation.mutate()}
            disabled={retryMutation.isPending || ['Queued', 'Processing'].includes(doc.status)}
          >
            <RefreshCw className={cn('h-3.5 w-3.5', retryMutation.isPending && 'animate-spin')} />
            Retry Extraction
          </Button>

          {extraction && (
            <>
              <a
                href={api.getExportUrl(doc.id, 'json')}
                className="inline-flex h-8 items-center gap-1.5 rounded-md border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 hover:bg-slate-50"
              >
                <FileJson className="h-3.5 w-3.5 text-indigo-600" />
                Export JSON
              </a>
              <a
                href={api.getExportUrl(doc.id, 'csv')}
                className="inline-flex h-8 items-center gap-1.5 rounded-md border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 hover:bg-slate-50"
              >
                <FileSpreadsheet className="h-3.5 w-3.5 text-emerald-600" />
                Export CSV
              </a>
              <Button
                variant="outline"
                size="sm"
                onClick={() => submitForm(false)}
                disabled={reviewMutation.isPending}
              >
                <Save className="h-3.5 w-3.5" />
                Save Corrections
              </Button>
              <Button
                variant="success"
                size="sm"
                onClick={() => submitForm(true)}
                disabled={reviewMutation.isPending}
              >
                <CheckCircle2 className="h-3.5 w-3.5" />
                Approve Extraction
              </Button>
            </>
          )}
        </div>
      </div>

      {feedbackBanner && (
        <div
          role="alert"
          className={cn(
            'rounded-xl border px-4 py-3 text-xs font-medium',
            feedbackBanner.type === 'success'
              ? 'border-emerald-200 bg-emerald-50 text-emerald-800'
              : 'border-rose-200 bg-rose-50 text-rose-800',
          )}
        >
          {feedbackBanner.text}
        </div>
      )}

      {/* Split-Screen Review Workspace */}
      <div className="grid gap-6 xl:grid-cols-12">
        {/* LEFT PANE: Original Document Viewer */}
        <Card className="flex flex-col overflow-hidden xl:col-span-5 h-[78vh]">
          <div className="flex items-center justify-between border-b border-slate-200 bg-slate-50 px-3.5 py-2.5">
            <div className="flex items-center gap-1.5">
              <Button
                variant="outline"
                size="icon"
                onClick={() => setZoom((z) => Math.max(50, z - 25))}
                aria-label="Zoom out"
              >
                <ZoomOut className="h-3.5 w-3.5" />
              </Button>
              <button
                type="button"
                onClick={() => setZoom(100)}
                className="rounded px-2 py-1 text-xs font-semibold text-slate-700 hover:bg-slate-200 cursor-pointer"
              >
                {zoom}%
              </button>
              <Button
                variant="outline"
                size="icon"
                onClick={() => setZoom((z) => Math.min(200, z + 25))}
                aria-label="Zoom in"
              >
                <ZoomIn className="h-3.5 w-3.5" />
              </Button>
            </div>

            {isPdf && doc.pageCount > 1 && (
              <div className="flex items-center gap-1.5 text-xs text-slate-600">
                <Button
                  variant="outline"
                  size="icon"
                  disabled={currentPage <= 1}
                  onClick={() => setCurrentPage((p) => Math.max(1, p - 1))}
                  aria-label="Previous page"
                >
                  <ChevronLeft className="h-3.5 w-3.5" />
                </Button>
                <span>
                  Page {currentPage} / {doc.pageCount}
                </span>
                <Button
                  variant="outline"
                  size="icon"
                  disabled={currentPage >= doc.pageCount}
                  onClick={() => setCurrentPage((p) => Math.min(doc.pageCount, p + 1))}
                  aria-label="Next page"
                >
                  <ChevronRight className="h-3.5 w-3.5" />
                </Button>
              </div>
            )}

            <a
              href={api.getDocumentFileUrl(doc.id, true)}
              className="inline-flex h-8 items-center gap-1.5 rounded-md border border-slate-200 bg-white px-2.5 text-xs font-medium text-slate-700 hover:bg-slate-100"
            >
              <Download className="h-3.5 w-3.5" />
              Download
            </a>
          </div>

          <div className="flex-1 overflow-auto bg-slate-200/70 p-4 flex items-start justify-center">
            {isPdf ? (
              pdfLoading ? (
                <div className="flex h-full w-full flex-col items-center justify-center rounded-lg border border-slate-300 bg-white text-xs text-slate-500">
                  <Loader2 className="mb-2 h-5 w-5 animate-spin text-indigo-600" />
                  Loading PDF preview...
                </div>
              ) : pdfLoadError ? (
                <div className="flex h-full w-full flex-col items-center justify-center gap-3 rounded-lg border border-slate-300 bg-white p-6 text-center">
                  <p className="text-xs font-medium text-slate-700">{pdfLoadError}</p>
                  <a
                    href={fileUrl}
                    target="_blank"
                    rel="noreferrer"
                    className="inline-flex h-8 items-center gap-1.5 rounded-md bg-indigo-600 px-3 text-xs font-medium text-white hover:bg-indigo-700"
                  >
                    Open PDF in New Tab
                  </a>
                </div>
              ) : pdfBlobUrl ? (
                <iframe
                  key={`${pdfBlobUrl}-${currentPage}-${zoom}`}
                  src={`${pdfBlobUrl}#page=${currentPage}&zoom=${zoom}`}
                  title={`Original PDF ${doc.originalFileName}`}
                  className="h-full w-full rounded-lg border border-slate-300 bg-white shadow-xs"
                />
              ) : null
            ) : (
              <div className="overflow-auto">
                <img
                  src={fileUrl}
                  alt={doc.originalFileName}
                  style={{ width: `${zoom}%`, maxWidth: 'none' }}
                  className="mx-auto rounded-lg border border-slate-300 bg-white shadow-sm"
                />
              </div>
            )}
          </div>
        </Card>

        {/* RIGHT PANE: Structured Extraction & Human Review */}
        <Card className="flex flex-col overflow-hidden xl:col-span-7 h-[78vh]">
          {/* Right Pane Tabs */}
          <div className="flex items-center justify-between border-b border-slate-200 bg-slate-50 px-4 py-2">
            <div className="flex items-center gap-1">
              {(
                [
                  { key: 'fields', label: 'Extracted Invoice Fields' },
                  { key: 'audit', label: `Audit & Attempts (${doc.auditHistory.length})` },
                  { key: 'raw', label: 'Immutable Raw AI JSON' },
                ] as const
              ).map((tab) => (
                <button
                  key={tab.key}
                  type="button"
                  onClick={() => setActiveTab(tab.key)}
                  className={cn(
                    'rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors cursor-pointer',
                    activeTab === tab.key
                      ? 'bg-white text-indigo-700 shadow-2xs border border-slate-200'
                      : 'text-slate-600 hover:text-slate-900',
                  )}
                >
                  {tab.label}
                </button>
              ))}
            </div>
            {extraction && (
              <span className="text-[11px] text-slate-500">
                {extraction.processingDurationMs} ms · {extraction.totalTokens ?? 0} tokens
              </span>
            )}
          </div>

          <CardContent className="flex-1 overflow-y-auto p-5 space-y-6">
            {['Uploaded', 'Queued', 'Processing'].includes(doc.status) ? (
              <div className="flex flex-col items-center justify-center py-20 text-center">
                <Loader2 className="h-8 w-8 animate-spin text-indigo-600" />
                <p className="mt-3 text-sm font-semibold text-slate-900">
                  AI Extraction in Progress ({doc.status})
                </p>
                <p className="mt-1 text-xs text-slate-500">
                  Extracting structured invoice data and running deterministic business validation...
                </p>
              </div>
            ) : doc.status === 'Failed' && !extraction ? (
              <div className="rounded-xl border border-rose-200 bg-rose-50 p-5" role="alert">
                <div className="flex items-start gap-3">
                  <AlertCircle className="mt-0.5 h-5 w-5 text-rose-600" />
                  <div>
                    <h3 className="text-sm font-semibold text-rose-900">Extraction Failed</h3>
                    <p className="mt-1 text-xs text-rose-700">
                      {doc.failureReason ?? 'The AI provider could not process this document.'}
                    </p>
                    <Button
                      size="sm"
                      variant="destructive"
                      className="mt-3"
                      onClick={() => retryMutation.mutate()}
                    >
                      Retry Extraction Now
                    </Button>
                  </div>
                </div>
              </div>
            ) : !extraction ? (
              <div className="py-12 text-center text-sm text-slate-500">No extraction data available.</div>
            ) : activeTab === 'raw' ? (
              <div className="space-y-2">
                <p className="text-xs text-slate-500">
                  Original unedited JSON payload returned by <span className="font-semibold">{extraction.providerName}</span> (
                  <span className="font-mono">{extraction.modelName}</span>). Human edits are persisted separately and
                  never overwrite this raw record.
                </p>
                <pre className="overflow-x-auto rounded-xl bg-slate-900 p-4 font-mono text-xs text-slate-100">
                  {extraction.rawAiResponseJson}
                </pre>
              </div>
            ) : activeTab === 'audit' ? (
              <div className="space-y-6">
                <div>
                  <h3 className="text-xs font-bold uppercase tracking-wider text-slate-500">
                    Processing Attempts ({doc.processingAttempts.length})
                  </h3>
                  <div className="mt-2 divide-y divide-slate-100 rounded-xl border border-slate-200">
                    {doc.processingAttempts.map((att) => (
                      <div key={att.id} className="flex items-center justify-between p-3 text-xs">
                        <div>
                          <p className="font-semibold text-slate-900">
                            Attempt #{att.attemptNumber} · {att.providerName} ({att.modelName})
                          </p>
                          <p className="text-slate-500">{formatDateTime(att.startedAt)}</p>
                          {att.errorMessage && <p className="mt-1 text-rose-600">{att.errorMessage}</p>}
                        </div>
                        <div className="text-right">
                          <Badge variant={att.isSuccess ? 'success' : 'destructive'}>
                            {att.isSuccess ? 'Success' : 'Failed'}
                          </Badge>
                          <p className="mt-1 text-slate-500">
                            {att.durationMs} ms · {att.totalTokens ?? 0} tok
                          </p>
                        </div>
                      </div>
                    ))}
                  </div>
                </div>

                <div>
                  <h3 className="text-xs font-bold uppercase tracking-wider text-slate-500">
                    Audit History ({doc.auditHistory.length})
                  </h3>
                  <div className="mt-2 divide-y divide-slate-100 rounded-xl border border-slate-200">
                    {doc.auditHistory.map((entry) => (
                      <div key={entry.id} className="p-3 text-xs">
                        <div className="flex items-center justify-between">
                          <span className="font-semibold text-slate-900">{entry.action}</span>
                          <span className="text-slate-400">
                            {entry.actor} · {formatDateTime(entry.createdAt)}
                          </span>
                        </div>
                        <p className="mt-1 text-slate-600">{entry.summary}</p>
                        {entry.changesJson && (
                          <pre className="mt-2 overflow-x-auto rounded bg-slate-50 p-2 font-mono text-[11px] text-slate-700 border border-slate-200">
                            {entry.changesJson}
                          </pre>
                        )}
                      </div>
                    ))}
                  </div>
                </div>
              </div>
            ) : (
              /* EXTRACTED FORM & VALIDATION FINDINGS */
              <form
                onSubmit={(e) => {
                  e.preventDefault()
                  submitForm(false)
                }}
                className="space-y-6"
              >
                {/* Validation Findings Banner */}
                {extraction.validationFindings.length > 0 ? (
                  <div className="space-y-2 rounded-xl border border-amber-200 bg-amber-50/70 p-4">
                    <div className="flex items-center justify-between">
                      <span className="flex items-center gap-1.5 text-xs font-bold text-amber-900">
                        <AlertTriangle className="h-4 w-4 text-amber-600" />
                        Deterministic Business Validation ({extraction.validationOutcome})
                      </span>
                      <span className="text-[11px] font-medium text-amber-800">
                        {extraction.validationFindings.length} finding(s)
                      </span>
                    </div>
                    <ul className="space-y-1.5">
                      {extraction.validationFindings.map((f, idx) => (
                        <li key={`${f.ruleCode}-${idx}`} className="flex items-start gap-2 text-xs">
                          {f.severity === 'Error' ? (
                            <AlertCircle className="mt-0.5 h-3.5 w-3.5 shrink-0 text-rose-600" />
                          ) : f.severity === 'Warning' ? (
                            <AlertTriangle className="mt-0.5 h-3.5 w-3.5 shrink-0 text-amber-600" />
                          ) : (
                            <Info className="mt-0.5 h-3.5 w-3.5 shrink-0 text-sky-600" />
                          )}
                          <span className="text-slate-800">
                            <strong className="font-mono text-[11px]">[{f.ruleCode}]</strong> {f.message}
                          </span>
                        </li>
                      ))}
                    </ul>
                  </div>
                ) : (
                  <div className="flex items-center gap-2 rounded-xl border border-emerald-200 bg-emerald-50 px-4 py-2.5 text-xs font-medium text-emerald-800">
                    <CheckCircle2 className="h-4 w-4 text-emerald-600" />
                    All deterministic invoice arithmetic, required field, and date checks passed.
                  </div>
                )}

                {/* Core Invoice Metadata */}
                <div>
                  <h3 className="text-xs font-bold uppercase tracking-wider text-slate-500">
                    Invoice Metadata
                  </h3>
                  <div className="mt-3 grid gap-4 sm:grid-cols-2">
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="invoiceNumber">Invoice Number</Label>
                        <FieldOriginTag correctedFields={corrected} path="invoice_number" />
                      </div>
                      <Input id="invoiceNumber" {...form.register('invoiceNumber')} />
                    </div>

                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="currency">Currency (ISO 4217)</Label>
                        <FieldOriginTag correctedFields={corrected} path="currency" />
                      </div>
                      <Input id="currency" placeholder="USD" {...form.register('currency')} />
                      {form.formState.errors.currency && (
                        <p className="text-[11px] text-rose-600">{form.formState.errors.currency.message}</p>
                      )}
                    </div>

                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="invoiceDate">Invoice Date (YYYY-MM-DD)</Label>
                        <FieldOriginTag correctedFields={corrected} path="invoice_date" />
                      </div>
                      <Input id="invoiceDate" placeholder="2026-03-15" {...form.register('invoiceDate')} />
                      {form.formState.errors.invoiceDate && (
                        <p className="text-[11px] text-rose-600">{form.formState.errors.invoiceDate.message}</p>
                      )}
                    </div>

                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="dueDate">Due Date (YYYY-MM-DD)</Label>
                        <FieldOriginTag correctedFields={corrected} path="due_date" />
                      </div>
                      <Input id="dueDate" placeholder="2026-04-14" {...form.register('dueDate')} />
                      {form.formState.errors.dueDate && (
                        <p className="text-[11px] text-rose-600">{form.formState.errors.dueDate.message}</p>
                      )}
                    </div>

                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="paymentTerms">Payment Terms</Label>
                        <FieldOriginTag correctedFields={corrected} path="payment_terms" />
                      </div>
                      <Input id="paymentTerms" {...form.register('paymentTerms')} />
                    </div>

                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="paymentReference">Payment / PO Reference</Label>
                        <FieldOriginTag correctedFields={corrected} path="payment_reference" />
                      </div>
                      <Input id="paymentReference" {...form.register('paymentReference')} />
                    </div>
                  </div>
                </div>

                {/* Supplier & Customer Details */}
                <div className="grid gap-6 sm:grid-cols-2">
                  <div className="space-y-3 rounded-xl border border-slate-200 p-4">
                    <h3 className="text-xs font-bold uppercase tracking-wider text-slate-500">
                      Supplier Details
                    </h3>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="supplierName">Supplier Name</Label>
                        <FieldOriginTag correctedFields={corrected} path="supplier.name" />
                      </div>
                      <Input id="supplierName" {...form.register('supplierName')} />
                    </div>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="supplierTaxId">Tax / VAT ID</Label>
                        <FieldOriginTag correctedFields={corrected} path="supplier.tax_id" />
                      </div>
                      <Input id="supplierTaxId" {...form.register('supplierTaxId')} />
                    </div>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="supplierEmail">Billing Email</Label>
                        <FieldOriginTag correctedFields={corrected} path="supplier.email" />
                      </div>
                      <Input id="supplierEmail" {...form.register('supplierEmail')} />
                    </div>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="supplierAddress">Address</Label>
                        <FieldOriginTag correctedFields={corrected} path="supplier.address" />
                      </div>
                      <Input id="supplierAddress" {...form.register('supplierAddress')} />
                    </div>
                  </div>

                  <div className="space-y-3 rounded-xl border border-slate-200 p-4">
                    <h3 className="text-xs font-bold uppercase tracking-wider text-slate-500">
                      Customer Details
                    </h3>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="customerName">Customer Name</Label>
                        <FieldOriginTag correctedFields={corrected} path="customer.name" />
                      </div>
                      <Input id="customerName" {...form.register('customerName')} />
                    </div>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="customerTaxId">Customer Tax ID</Label>
                        <FieldOriginTag correctedFields={corrected} path="customer.tax_id" />
                      </div>
                      <Input id="customerTaxId" {...form.register('customerTaxId')} />
                    </div>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="customerAddress">Address</Label>
                        <FieldOriginTag correctedFields={corrected} path="customer.address" />
                      </div>
                      <Input id="customerAddress" {...form.register('customerAddress')} />
                    </div>
                  </div>
                </div>

                {/* Line Items Table */}
                <div className="space-y-3">
                  <div className="flex items-center justify-between">
                    <h3 className="text-xs font-bold uppercase tracking-wider text-slate-500">
                      Line Items ({lineItemFields.length})
                    </h3>
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      onClick={() =>
                        append({
                          description: '',
                          quantity: 1,
                          unitPrice: 0,
                          taxRate: null,
                          taxAmount: null,
                          total: 0,
                        })
                      }
                    >
                      <Plus className="h-3.5 w-3.5" /> Add Line Item
                    </Button>
                  </div>

                  <div className="overflow-x-auto rounded-xl border border-slate-200">
                    <table className="w-full text-left text-xs">
                      <thead className="border-b border-slate-200 bg-slate-50 text-slate-600">
                        <tr>
                          <th className="p-2.5">Description</th>
                          <th className="p-2.5 w-20">Qty</th>
                          <th className="p-2.5 w-28">Unit Price</th>
                          <th className="p-2.5 w-28">Total</th>
                          <th className="p-2.5 w-10"></th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100">
                        {lineItemFields.map((field, index) => (
                          <tr key={field.id}>
                            <td className="p-2">
                              <Input
                                {...form.register(`lineItems.${index}.description`)}
                                placeholder="Item description"
                                className="h-8 text-xs"
                              />
                            </td>
                            <td className="p-2">
                              <Input
                                type="number"
                                step="any"
                                {...form.register(`lineItems.${index}.quantity`)}
                                className="h-8 text-xs"
                              />
                            </td>
                            <td className="p-2">
                              <Input
                                type="number"
                                step="any"
                                {...form.register(`lineItems.${index}.unitPrice`)}
                                className="h-8 text-xs"
                              />
                            </td>
                            <td className="p-2">
                              <Input
                                type="number"
                                step="any"
                                {...form.register(`lineItems.${index}.total`)}
                                className="h-8 text-xs font-semibold"
                              />
                            </td>
                            <td className="p-2 text-center">
                              <button
                                type="button"
                                onClick={() => remove(index)}
                                className="text-slate-400 hover:text-rose-600 cursor-pointer"
                                aria-label="Remove line item"
                              >
                                <Trash2 className="h-3.5 w-3.5" />
                              </button>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </div>

                {/* Totals & Tax Summary */}
                <div className="rounded-xl border border-slate-200 bg-slate-50/70 p-4">
                  <h3 className="text-xs font-bold uppercase tracking-wider text-slate-500">
                    Tax & Monetary Totals
                  </h3>
                  <div className="mt-3 grid gap-4 sm:grid-cols-4">
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="subtotal">Subtotal</Label>
                        <FieldOriginTag correctedFields={corrected} path="subtotal" />
                      </div>
                      <Input id="subtotal" type="number" step="any" {...form.register('subtotal')} />
                    </div>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="taxAmount">Tax Amount</Label>
                        <FieldOriginTag correctedFields={corrected} path="tax_amount" />
                      </div>
                      <Input id="taxAmount" type="number" step="any" {...form.register('taxAmount')} />
                    </div>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="discount">Discount</Label>
                        <FieldOriginTag correctedFields={corrected} path="discount" />
                      </div>
                      <Input id="discount" type="number" step="any" {...form.register('discount')} />
                    </div>
                    <div className="space-y-1">
                      <div className="flex items-center justify-between">
                        <Label htmlFor="total">Grand Total</Label>
                        <FieldOriginTag correctedFields={corrected} path="total" />
                      </div>
                      <Input
                        id="total"
                        type="number"
                        step="any"
                        className="font-bold"
                        {...form.register('total')}
                      />
                    </div>
                  </div>
                </div>

                {/* Reviewer Audit Note */}
                <div className="space-y-1">
                  <Label htmlFor="reviewNotes">Reviewer Audit Notes</Label>
                  <Input
                    id="reviewNotes"
                    placeholder="Optional note explaining human corrections or approval..."
                    {...form.register('reviewNotes')}
                  />
                </div>
              </form>
            )}
          </CardContent>
        </Card>
      </div>
    </div>
  )
}
