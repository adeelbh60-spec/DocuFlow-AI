export interface HealthStatusDto {
  status: string
  database: string
  aiProvider: string
  liveAiConfigured: boolean
  model: string
  timestamp: string
}

export interface PagedResultDto<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface UploadDocumentResponseDto {
  id: string
  originalFileName: string
  contentType: string
  fileSizeBytes: number
  pageCount: number
  status: string
  isDuplicate: boolean
  duplicateOfDocumentId: string | null
  createdAt: string
}

export interface DocumentListItemDto {
  id: string
  originalFileName: string
  contentType: string
  fileSizeBytes: number
  pageCount: number
  documentType: string
  status: string
  supplierName: string | null
  invoiceNumber: string | null
  currency: string | null
  totalAmount: number | null
  validationOutcome: string | null
  warningCount: number
  errorCount: number
  isDuplicate: boolean
  isDemoDocument: boolean
  isRecordedResult: boolean
  hasHumanCorrections: boolean
  createdAt: string
  processedAt: string | null
}

export interface PartyDto {
  name: string | null
  address: string | null
  taxId: string | null
  email: string | null
}

export interface InvoiceLineItemDto {
  id: string | null
  lineNumber: number
  description: string | null
  quantity: number | null
  unitPrice: number | null
  taxRate: number | null
  taxAmount: number | null
  total: number | null
  isHumanCorrected: boolean
}

export interface InvoiceDto {
  invoiceNumber: string | null
  invoiceDate: string | null
  dueDate: string | null
  supplier: PartyDto
  customer: PartyDto
  currency: string | null
  lineItems: InvoiceLineItemDto[]
  subtotal: number | null
  taxAmount: number | null
  discount: number | null
  total: number | null
  paymentTerms: string | null
  paymentReference: string | null
}

export interface ValidationFindingDto {
  ruleCode: string
  fieldPath: string | null
  severity: 'Info' | 'Warning' | 'Error' | string
  message: string
}

export interface ExtractionResultDto {
  id: string
  documentId: string
  detectedDocumentType: string
  invoice: InvoiceDto | null
  validationOutcome: string
  validationFindings: ValidationFindingDto[]
  aiMissingFields: string[]
  aiWarnings: string[]
  correctedFields: string[]
  providerName: string
  modelName: string
  isRecordedDemo: boolean
  promptTokens: number | null
  completionTokens: number | null
  totalTokens: number | null
  processingDurationMs: number
  hasHumanCorrections: boolean
  isApproved: boolean
  reviewedBy: string | null
  reviewedAt: string | null
  reviewNotes: string | null
  rawAiResponseJson: string
  createdAt: string
  updatedAt: string
}

export interface ProcessingAttemptDto {
  id: string
  documentId: string
  documentName: string
  attemptNumber: number
  providerName: string
  modelName: string
  isSuccess: boolean
  isRecordedDemo: boolean
  startedAt: string
  completedAt: string | null
  durationMs: number
  promptTokens: number | null
  completionTokens: number | null
  totalTokens: number | null
  errorMessage: string | null
  validationOutcome: string | null
}

export interface AuditEntryDto {
  id: string
  action: string
  actor: string
  summary: string
  changesJson: string | null
  createdAt: string
}

export interface DocumentDetailDto {
  id: string
  originalFileName: string
  contentType: string
  fileSizeBytes: number
  fileHashSha256: string
  pageCount: number
  documentType: string
  status: string
  isDuplicate: boolean
  duplicateOfDocumentId: string | null
  isDemoDocument: boolean
  isRecordedResult: boolean
  failureReason: string | null
  uploadedBy: string
  createdAt: string
  updatedAt: string
  processedAt: string | null
  extraction: ExtractionResultDto | null
  processingAttempts: ProcessingAttemptDto[]
  auditHistory: AuditEntryDto[]
}

export interface SystemStatusBannerDto {
  demoModeEnabled: boolean
  liveAiConfigured: boolean
  configuredProvider: string
  configuredModel: string
  dailyLiveQuota: number
  dailyLiveUsed: number
  maxUploadSizeMb: number
  maxPdfPages: number
}

export interface DailyActivityPointDto {
  date: string
  uploaded: number
  completed: number
  needsReview: number
  failed: number
}

export interface DashboardSummaryDto {
  totalDocuments: number
  successfullyProcessedDocuments: number
  pendingDocuments: number
  failedDocuments: number
  documentsRequiringReview: number
  approvedDocuments: number
  averageProcessingDurationMs: number
  totalTokensConsumed: number
  demoDocumentsCount: number
  liveExtractedDocumentsCount: number
  systemStatus: SystemStatusBannerDto
  recentActivity: DailyActivityPointDto[]
  recentDocuments: DocumentListItemDto[]
}

export interface ModelPerformanceDto {
  providerName: string
  modelName: string
  isRecordedDemo: boolean
  attemptCount: number
  successCount: number
  averageDurationMs: number
  totalTokens: number
}

export interface ValidationFailureStatDto {
  ruleCode: string
  severity: string
  count: number
}

export interface BenchmarkModelResultDto {
  provider: string
  model: string
  isLiveInference: boolean
  evaluatedDocuments: number
  overallFieldAccuracyPercent: number
  exactMatchAccuracyPercent: number
  numericToleranceAccuracyPercent: number
  averageLatencyMs: number
  totalTokens: number
  fieldAccuracies: Record<string, number>
}

export interface BenchmarkSummaryDto {
  generatedAt: string
  datasetName: string
  invoiceCount: number
  models: BenchmarkModelResultDto[]
}

export interface AiAnalyticsDto {
  totalExtractionAttempts: number
  successfulAttempts: number
  failedAttempts: number
  processingSuccessRatePercent: number
  validationCleanRatePercent: number
  averageLatencyMs: number
  totalPromptTokens: number
  totalCompletionTokens: number
  totalTokens: number
  modelBreakdown: ModelPerformanceDto[]
  topValidationFindings: ValidationFailureStatDto[]
  benchmarkReport: BenchmarkSummaryDto | null
}

export interface ReviewExtractionRequest {
  documentType?: string | null
  invoiceNumber?: string | null
  invoiceDate?: string | null
  dueDate?: string | null
  supplier?: PartyDto | null
  customer?: PartyDto | null
  currency?: string | null
  lineItems?: Array<{
    description: string | null
    quantity: number | null
    unitPrice: number | null
    taxRate: number | null
    taxAmount: number | null
    total: number | null
  }> | null
  subtotal?: number | null
  taxAmount?: number | null
  discount?: number | null
  total?: number | null
  paymentTerms?: string | null
  paymentReference?: string | null
  reviewNotes?: string | null
  approve: boolean
}
