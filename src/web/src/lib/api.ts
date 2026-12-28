import type {
  AiAnalyticsDto,
  DashboardSummaryDto,
  DocumentDetailDto,
  DocumentListItemDto,
  ExtractionResultDto,
  HealthStatusDto,
  PagedResultDto,
  ProcessingAttemptDto,
  ReviewExtractionRequest,
  UploadDocumentResponseDto,
} from '../types/api'

const API_BASE = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') || ''
const DEMO_SESSION_STORAGE_KEY = 'docuflow_demo_session_id'

function generateSessionToken(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID()
  }
  return 'xxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0
    const v = c === 'x' ? r : (r & 0x3) | 0x8
    return v.toString(16)
  })
}

export function getDemoSessionId(): string {
  try {
    const existing = sessionStorage.getItem(DEMO_SESSION_STORAGE_KEY)
    if (existing && existing.length >= 16) {
      return existing
    }
    const created = generateSessionToken()
    sessionStorage.setItem(DEMO_SESSION_STORAGE_KEY, created)
    return created
  } catch {
    return 'ephemeral-fallback-session-id'
  }
}

function sessionFetch(input: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers)
  headers.set('X-Demo-Session-Id', getDemoSessionId())
  return fetch(input, { ...init, headers })
}

export class ApiError extends Error {
  status: number
  detail?: string
  errors?: Record<string, string[]>

  constructor(message: string, status: number, detail?: string, errors?: Record<string, string[]>) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.detail = detail
    this.errors = errors
  }
}

async function parseResponse<T>(response: Response): Promise<T> {
  if (!response.ok) {
    let message = `Request failed (${response.status})`
    let detail: string | undefined
    let errors: Record<string, string[]> | undefined

    try {
      const problem = await response.json()
      detail = problem.detail || problem.title
      errors = problem.errors
      if (detail) {
        message = detail
      }
    } catch {
      // ignore non-json body
    }

    throw new ApiError(message, response.status, detail, errors)
  }

  if (response.status === 204) {
    return undefined as T
  }

  return (await response.json()) as T
}

export interface DocumentQueryParams {
  page?: number
  pageSize?: number
  search?: string
  status?: string
  documentType?: string
  sortBy?: string
  sortDirection?: 'asc' | 'desc'
}

export const api = {
  getSessionHeaders: (): Record<string, string> => ({
    'X-Demo-Session-Id': getDemoSessionId(),
  }),

  getHealth: async (): Promise<HealthStatusDto> => {
    const res = await sessionFetch(`${API_BASE}/api/health`)
    return parseResponse<HealthStatusDto>(res)
  },

  getDashboardSummary: async (): Promise<DashboardSummaryDto> => {
    const res = await sessionFetch(`${API_BASE}/api/dashboard/summary`)
    return parseResponse<DashboardSummaryDto>(res)
  },

  getDocuments: async (params: DocumentQueryParams = {}): Promise<PagedResultDto<DocumentListItemDto>> => {
    const qs = new URLSearchParams()
    if (params.page) qs.set('page', String(params.page))
    if (params.pageSize) qs.set('pageSize', String(params.pageSize))
    if (params.search) qs.set('search', params.search)
    if (params.status && params.status !== 'All') qs.set('status', params.status)
    if (params.documentType && params.documentType !== 'All') qs.set('documentType', params.documentType)
    if (params.sortBy) qs.set('sortBy', params.sortBy)
    if (params.sortDirection) qs.set('sortDirection', params.sortDirection)

    const res = await sessionFetch(`${API_BASE}/api/documents?${qs.toString()}`)
    return parseResponse<PagedResultDto<DocumentListItemDto>>(res)
  },

  getDocument: async (id: string): Promise<DocumentDetailDto> => {
    const res = await sessionFetch(`${API_BASE}/api/documents/${id}`)
    return parseResponse<DocumentDetailDto>(res)
  },

  getDocumentFileUrl: (id: string, download = false): string => {
    return `${API_BASE}/api/documents/${id}/file${download ? '?download=true' : ''}`
  },

  getExportUrl: (id: string, format: 'json' | 'csv'): string => {
    return `${API_BASE}/api/documents/${id}/export?format=${format}`
  },

  downloadAuthenticatedFile: async (url: string, fallbackFileName: string): Promise<void> => {
    const res = await sessionFetch(url)
    if (!res.ok) {
      throw new ApiError(`Download failed (HTTP ${res.status})`, res.status)
    }

    const blob = await res.blob()
    const blobUrl = URL.createObjectURL(blob)
    try {
      const a = document.createElement('a')
      a.href = blobUrl
      a.download = fallbackFileName
      document.body.appendChild(a)
      a.click()
      document.body.removeChild(a)
    } finally {
      setTimeout(() => URL.revokeObjectURL(blobUrl), 1000)
    }
  },

  uploadDocumentWithProgress: (
    file: File,
    onProgress?: (percent: number) => void,
  ): Promise<UploadDocumentResponseDto> => {
    return new Promise((resolve, reject) => {
      const xhr = new XMLHttpRequest()
      xhr.open('POST', `${API_BASE}/api/documents`)
      xhr.setRequestHeader('X-Demo-Session-Id', getDemoSessionId())

      xhr.upload.onprogress = (evt) => {
        if (evt.lengthComputable && onProgress) {
          onProgress(Math.round((evt.loaded * 100) / evt.total))
        }
      }

      xhr.onload = () => {
        if (xhr.status >= 200 && xhr.status < 300) {
          try {
            resolve(JSON.parse(xhr.responseText) as UploadDocumentResponseDto)
          } catch {
            reject(new ApiError('Invalid upload response payload.', xhr.status))
          }
        } else {
          try {
            const problem = JSON.parse(xhr.responseText)
            reject(new ApiError(problem.detail || problem.title || 'Upload failed.', xhr.status, problem.detail))
          } catch {
            reject(new ApiError(`Upload failed (HTTP ${xhr.status}).`, xhr.status))
          }
        }
      }

      xhr.onerror = () => reject(new ApiError('Network error during file upload.', 0))

      const formData = new FormData()
      formData.append('file', file)
      xhr.send(formData)
    })
  },

  retryExtraction: async (id: string): Promise<DocumentDetailDto> => {
    const res = await sessionFetch(`${API_BASE}/api/documents/${id}/retry`, { method: 'POST' })
    return parseResponse<DocumentDetailDto>(res)
  },

  deleteDocument: async (id: string): Promise<void> => {
    const res = await sessionFetch(`${API_BASE}/api/documents/${id}`, { method: 'DELETE' })
    return parseResponse<void>(res)
  },

  reviewExtraction: async (id: string, payload: ReviewExtractionRequest): Promise<ExtractionResultDto> => {
    const res = await sessionFetch(`${API_BASE}/api/documents/${id}/extraction`, {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload),
    })
    return parseResponse<ExtractionResultDto>(res)
  },

  getProcessingHistory: async (page = 1, pageSize = 20): Promise<PagedResultDto<ProcessingAttemptDto>> => {
    const res = await sessionFetch(`${API_BASE}/api/processing-history?page=${page}&pageSize=${pageSize}`)
    return parseResponse<PagedResultDto<ProcessingAttemptDto>>(res)
  },

  getAnalytics: async (): Promise<AiAnalyticsDto> => {
    const res = await sessionFetch(`${API_BASE}/api/analytics`)
    return parseResponse<AiAnalyticsDto>(res)
  },
}
