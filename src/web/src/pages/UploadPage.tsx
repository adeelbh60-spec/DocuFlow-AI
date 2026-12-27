import { useCallback, useEffect, useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import {
  AlertCircle,
  ArrowRight,
  CheckCircle2,
  FileImage,
  FileText,
  Loader2,
  UploadCloud,
} from 'lucide-react'
import { api } from '../lib/api'
import { cn, formatBytes } from '../lib/utils'
import { Badge, Button, Card, CardContent, CardDescription, CardHeader, CardTitle, StatusBadge } from '../components/ui/primitives'

const ACCEPTED_EXTENSIONS = ['.pdf', '.png', '.jpg', '.jpeg']
const ACCEPTED_MIMES = ['application/pdf', 'image/png', 'image/jpeg']
const MAX_UPLOAD_BYTES = 10 * 1024 * 1024 // 10 MB

interface TrackedUploadItem {
  localId: string
  fileName: string
  sizeBytes: number
  progress: number
  phase: 'validating' | 'uploading' | 'processing' | 'done' | 'error'
  documentId?: string
  serverStatus?: string
  isDuplicate?: boolean
  errorMessage?: string
}

export function UploadPage() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const inputRef = useRef<HTMLInputElement | null>(null)
  const [dragActive, setDragActive] = useState(false)
  const [items, setItems] = useState<TrackedUploadItem[]>([])

  // Poll processing documents until they reach a terminal state
  useEffect(() => {
    const activeItems = items.filter(
      (i) =>
        i.documentId &&
        (i.phase === 'processing' || i.serverStatus === 'Queued' || i.serverStatus === 'Processing'),
    )
    if (activeItems.length === 0) return

    const timer = setInterval(async () => {
      for (const tracked of activeItems) {
        if (!tracked.documentId) continue
        try {
          const detail = await api.getDocument(tracked.documentId)
          const isTerminal = !['Uploaded', 'Queued', 'Processing'].includes(detail.status)
          setItems((prev) =>
            prev.map((p) =>
              p.localId === tracked.localId
                ? {
                    ...p,
                    serverStatus: detail.status,
                    phase: detail.status === 'Failed' ? 'error' : isTerminal ? 'done' : 'processing',
                    errorMessage: detail.failureReason ?? undefined,
                  }
                : p,
            ),
          )
          if (isTerminal) {
            queryClient.invalidateQueries({ queryKey: ['documents'] })
            queryClient.invalidateQueries({ queryKey: ['dashboard-summary'] })
          }
        } catch {
          // ignore transient poll error
        }
      }
    }, 1200)

    return () => clearInterval(timer)
  }, [items, queryClient])

  const validateClientFile = (file: File): string | null => {
    const lowerName = file.name.toLowerCase()
    const validExt = ACCEPTED_EXTENSIONS.some((ext) => lowerName.endsWith(ext))
    const validMime = !file.type || ACCEPTED_MIMES.includes(file.type.toLowerCase())

    if (!validExt && !validMime) {
      return `Unsupported file type "${file.name}". Only PDF, PNG, and JPG/JPEG files are supported.`
    }
    if (file.size === 0) {
      return `File "${file.name}" is empty.`
    }
    if (file.size > MAX_UPLOAD_BYTES) {
      return `File "${file.name}" (${formatBytes(file.size)}) exceeds the 10 MB upload limit.`
    }
    return null
  }

  const processFiles = useCallback(
    async (fileList: FileList | File[]) => {
      const files = Array.from(fileList)
      for (const file of files) {
        const localId = `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`
        const validationError = validateClientFile(file)

        if (validationError) {
          setItems((prev) => [
            {
              localId,
              fileName: file.name,
              sizeBytes: file.size,
              progress: 0,
              phase: 'error',
              errorMessage: validationError,
            },
            ...prev,
          ])
          continue
        }

        setItems((prev) => [
          {
            localId,
            fileName: file.name,
            sizeBytes: file.size,
            progress: 5,
            phase: 'uploading',
          },
          ...prev,
        ])

        try {
          const uploaded = await api.uploadDocumentWithProgress(file, (pct) => {
            setItems((prev) =>
              prev.map((p) => (p.localId === localId ? { ...p, progress: pct } : p)),
            )
          })

          setItems((prev) =>
            prev.map((p) =>
              p.localId === localId
                ? {
                    ...p,
                    progress: 100,
                    phase: 'processing',
                    documentId: uploaded.id,
                    serverStatus: uploaded.status,
                    isDuplicate: uploaded.isDuplicate,
                  }
                : p,
            ),
          )
          queryClient.invalidateQueries({ queryKey: ['documents'] })
          queryClient.invalidateQueries({ queryKey: ['dashboard-summary'] })
        } catch (err) {
          setItems((prev) =>
            prev.map((p) =>
              p.localId === localId
                ? {
                    ...p,
                    phase: 'error',
                    errorMessage: (err as Error).message || 'Upload failed.',
                  }
                : p,
            ),
          )
        }
      }
    },
    [queryClient],
  )

  const handleDrop = (e: React.DragEvent) => {
    e.preventDefault()
    setDragActive(false)
    if (e.dataTransfer.files?.length) {
      void processFiles(e.dataTransfer.files)
    }
  }

  return (
    <div className="mx-auto max-w-4xl space-y-6">
      <div>
        <h1 className="text-2xl font-bold tracking-tight text-slate-900">Upload Business Documents</h1>
        <p className="mt-1 text-sm text-slate-500">
          Upload digital PDFs or scanned invoice images. Documents are validated by magic bytes, hashed with SHA-256,
          and queued for durable background AI extraction.
        </p>
      </div>

      {/* Drag & Drop Zone */}
      <Card>
        <CardContent className="p-6">
          <div
            onDragOver={(e) => {
              e.preventDefault()
              setDragActive(true)
            }}
            onDragLeave={() => setDragActive(false)}
            onDrop={handleDrop}
            onClick={() => inputRef.current?.click()}
            role="button"
            tabIndex={0}
            onKeyDown={(e) => {
              if (e.key === 'Enter' || e.key === ' ') inputRef.current?.click()
            }}
            aria-label="Document upload dropzone"
            className={cn(
              'flex flex-col items-center justify-center rounded-xl border-2 border-dashed p-10 text-center transition-colors cursor-pointer',
              dragActive
                ? 'border-indigo-500 bg-indigo-50/70'
                : 'border-slate-300 bg-slate-50/60 hover:border-indigo-400 hover:bg-slate-50',
            )}
          >
            <input
              ref={inputRef}
              type="file"
              multiple
              accept=".pdf,.png,.jpg,.jpeg,application/pdf,image/png,image/jpeg"
              aria-label="Select document files"
              className="hidden"
              onChange={(e) => {
                if (e.target.files?.length) {
                  void processFiles(e.target.files)
                  e.target.value = ''
                }
              }}
            />
            <div className="flex h-12 w-12 items-center justify-center rounded-2xl bg-indigo-100 text-indigo-600">
              <UploadCloud className="h-6 w-6" />
            </div>
            <h2 className="mt-4 text-base font-semibold text-slate-900">
              Drag & drop invoices here, or click to browse
            </h2>
            <p className="mt-1 text-xs text-slate-500">
              Supports PDF (up to 5 pages), PNG, and JPG/JPEG · Maximum 10 MB per document · Multiple selection enabled
            </p>
            <div className="mt-4 flex flex-wrap justify-center gap-2">
              <Badge variant="outline">SHA-256 Duplicate Detection</Badge>
              <Badge variant="outline">Multimodal Vision + Embedded PDF Text</Badge>
              <Badge variant="outline">Automated Math Reconciliation</Badge>
            </div>
          </div>
        </CardContent>
      </Card>

      {/* Upload & Extraction Progress Queue */}
      {items.length > 0 && (
        <Card>
          <CardHeader>
            <CardTitle>Upload & Extraction Queue ({items.length})</CardTitle>
            <CardDescription>Live background processing status for your uploaded documents</CardDescription>
          </CardHeader>
          <CardContent className="divide-y divide-slate-100">
            {items.map((item) => {
              const isImage = /\.(png|jpe?g)$/i.test(item.fileName)
              return (
                <div key={item.localId} className="flex flex-col gap-3 py-4 sm:flex-row sm:items-center sm:justify-between">
                  <div className="flex items-start gap-3 min-w-0">
                    <div className="mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-600">
                      {isImage ? <FileImage className="h-4 w-4" /> : <FileText className="h-4 w-4" />}
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <p className="truncate text-sm font-medium text-slate-900">{item.fileName}</p>
                        <span className="text-xs text-slate-400">{formatBytes(item.sizeBytes)}</span>
                        {item.isDuplicate && <Badge variant="warning">Duplicate Content</Badge>}
                      </div>

                      {item.phase === 'uploading' && (
                        <div className="mt-2 w-full max-w-xs">
                          <div className="h-1.5 w-full overflow-hidden rounded-full bg-slate-200">
                            <div
                              className="h-full bg-indigo-600 transition-all"
                              style={{ width: `${item.progress}%` }}
                            />
                          </div>
                          <p className="mt-1 text-[11px] text-slate-500">Uploading ({item.progress}%)...</p>
                        </div>
                      )}

                      {item.phase === 'processing' && (
                        <p className="mt-1 flex items-center gap-1.5 text-xs text-indigo-600">
                          <Loader2 className="h-3.5 w-3.5 animate-spin" />
                          Queued in durable worker — extracting & validating structured fields...
                        </p>
                      )}

                      {item.phase === 'done' && (
                        <p className="mt-1 flex items-center gap-1.5 text-xs text-emerald-700">
                          <CheckCircle2 className="h-3.5 w-3.5" />
                          Extraction finished ({item.serverStatus}). Ready for review.
                        </p>
                      )}

                      {item.phase === 'error' && (
                        <p className="mt-1 flex items-center gap-1.5 text-xs text-rose-600" role="alert">
                          <AlertCircle className="h-3.5 w-3.5 shrink-0" />
                          {item.errorMessage ?? 'Processing failed.'}
                        </p>
                      )}
                    </div>
                  </div>

                  <div className="flex items-center gap-2 shrink-0">
                    {item.serverStatus && <StatusBadge status={item.serverStatus} />}
                    {item.documentId && (
                      <Button
                        size="sm"
                        variant={item.phase === 'done' ? 'default' : 'outline'}
                        onClick={() => navigate(`/documents/${item.documentId}`)}
                      >
                        Review
                        <ArrowRight className="h-3.5 w-3.5" />
                      </Button>
                    )}
                  </div>
                </div>
              )
            })}
          </CardContent>
        </Card>
      )}
    </div>
  )
}
