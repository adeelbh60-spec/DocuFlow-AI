import { describe, expect, it, vi, beforeEach } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { UploadPage } from '../pages/UploadPage'
import { DocumentsPage } from '../pages/DocumentsPage'
import { DocumentReviewPage } from '../pages/DocumentReviewPage'
import { api } from '../lib/api'
import type { DocumentDetailDto, DocumentListItemDto, PagedResultDto } from '../types/api'

vi.mock('../lib/api', () => ({
  api: {
    getSessionHeaders: vi.fn(() => ({ 'X-Demo-Session-Id': 'test-session-1234567890' })),
    downloadAuthenticatedFile: vi.fn(),
    getDocuments: vi.fn(),
    getDocument: vi.fn(),
    getDocumentFileUrl: vi.fn((id: string) => `/api/documents/${id}/file`),
    getExportUrl: vi.fn((id: string, fmt: string) => `/api/documents/${id}/export?format=${fmt}`),
    uploadDocumentWithProgress: vi.fn(),
    reviewExtraction: vi.fn(),
    retryExtraction: vi.fn(),
    deleteDocument: vi.fn(),
  },
}))

function renderWithProviders(ui: React.ReactElement, initialEntries = ['/']) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
    },
  })
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={initialEntries}>{ui}</MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('DocuFlow AI Frontend Components', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('UploadPage rejects unsupported file types with an accessible alert', async () => {
    renderWithProviders(<UploadPage />, ['/upload'])

    const fileInput = screen.getByLabelText('Select document files') as HTMLInputElement
    const invalidFile = new File(['malicious exe'], 'virus.exe', { type: 'application/x-msdownload' })

    await userEvent.upload(fileInput, invalidFile, { applyAccept: false })

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent(/Unsupported file type/i)
    expect(api.uploadDocumentWithProgress).not.toHaveBeenCalled()
  })

  it('DocumentsPage renders document rows, status badges, and supplier details', async () => {
    const samplePage: PagedResultDto<DocumentListItemDto> = {
      items: [
        {
          id: '11111111-1111-1111-1111-111111111111',
          originalFileName: 'demo-northwind-cloud-inv-2026-104.pdf',
          contentType: 'application/pdf',
          fileSizeBytes: 24500,
          pageCount: 1,
          documentType: 'Invoice',
          status: 'NeedsReview',
          supplierName: 'Northwind Cloud Infrastructure Inc.',
          invoiceNumber: 'INV-2026-104',
          currency: 'USD',
          totalAmount: 2695.0,
          validationOutcome: 'NeedsHumanReview',
          warningCount: 1,
          errorCount: 1,
          isDuplicate: false,
          isDemoDocument: true,
          isRecordedResult: true,
          hasHumanCorrections: true,
          createdAt: '2026-03-10T12:00:00Z',
          processedAt: '2026-03-10T12:00:02Z',
        },
      ],
      page: 1,
      pageSize: 12,
      totalCount: 1,
      totalPages: 1,
    }

    vi.mocked(api.getDocuments).mockResolvedValueOnce(samplePage)

    renderWithProviders(<DocumentsPage />, ['/documents'])

    expect(await screen.findByText('demo-northwind-cloud-inv-2026-104.pdf')).toBeInTheDocument()
    expect(screen.getByText('Northwind Cloud Infrastructure Inc.')).toBeInTheDocument()
    expect(screen.getByText('INV-2026-104')).toBeInTheDocument()
    expect(screen.getByText('Needs Review')).toBeInTheDocument()
    expect(screen.getByText('Human Edited')).toBeInTheDocument()
  })

  it('DocumentsPage renders API error state cleanly', async () => {
    vi.mocked(api.getDocuments).mockRejectedValueOnce(new Error('PostgreSQL database offline'))

    renderWithProviders(<DocumentsPage />, ['/documents'])

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('PostgreSQL database offline')
  })

  it('DocumentReviewPage displays validation warnings, distinguishes AI vs Human fields, and submits corrections', async () => {
    const sampleDetail: DocumentDetailDto = {
      id: '22222222-2222-2222-2222-222222222222',
      originalFileName: 'alpine-discrepancy.pdf',
      contentType: 'application/pdf',
      fileSizeBytes: 18400,
      fileHashSha256: 'abcdef1234567890abcdef1234567890',
      pageCount: 1,
      documentType: 'Invoice',
      status: 'NeedsReview',
      isDuplicate: false,
      duplicateOfDocumentId: null,
      isDemoDocument: true,
      isRecordedResult: true,
      failureReason: null,
      uploadedBy: 'demo-seeder',
      createdAt: '2026-03-12T10:00:00Z',
      updatedAt: '2026-03-12T10:00:02Z',
      processedAt: '2026-03-12T10:00:02Z',
      processingAttempts: [],
      auditHistory: [],
      extraction: {
        id: '33333333-3333-3333-3333-333333333333',
        documentId: '22222222-2222-2222-2222-222222222222',
        detectedDocumentType: 'Invoice',
        validationOutcome: 'NeedsHumanReview',
        validationFindings: [
          {
            ruleCode: 'MATH_GRAND_TOTAL_MISMATCH',
            fieldPath: 'total',
            severity: 'Error',
            message: 'Extracted total (2150.00) does not reconcile with subtotal + tax (1944.00).',
          },
        ],
        aiMissingFields: [],
        aiWarnings: [],
        correctedFields: ['payment_reference'],
        providerName: 'RecordedDemo',
        modelName: 'recorded-demo-catalog-v1',
        isRecordedDemo: true,
        promptTokens: 0,
        completionTokens: 0,
        totalTokens: 0,
        processingDurationMs: 1200,
        hasHumanCorrections: true,
        isApproved: false,
        reviewedBy: null,
        reviewedAt: null,
        reviewNotes: null,
        rawAiResponseJson: '{"invoice_number":"ALP-8891"}',
        createdAt: '2026-03-12T10:00:00Z',
        updatedAt: '2026-03-12T10:00:02Z',
        invoice: {
          invoiceNumber: 'ALP-8891',
          invoiceDate: '2026-03-12',
          dueDate: '2026-03-05',
          currency: 'EUR',
          supplier: { name: 'Alpine Precision Tooling AG', address: 'Zurich', taxId: 'CHE-114', email: null },
          customer: { name: 'Vanguard Manufacturing', address: 'Birmingham', taxId: null, email: null },
          subtotal: 1800,
          taxAmount: 144,
          discount: 0,
          total: 2150,
          paymentTerms: 'Net 30',
          paymentReference: 'PO-FIXED',
          lineItems: [
            {
              id: '44444444-4444-4444-4444-444444444444',
              lineNumber: 1,
              description: 'CNC Carbide End Mill Set',
              quantity: 6,
              unitPrice: 300,
              taxRate: null,
              taxAmount: null,
              total: 1800,
              isHumanCorrected: false,
            },
          ],
        },
      },
    }

    vi.mocked(api.getDocument).mockResolvedValue(sampleDetail)
    vi.mocked(api.reviewExtraction).mockResolvedValue(sampleDetail.extraction!)

    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <MemoryRouter initialEntries={['/documents/22222222-2222-2222-2222-222222222222']}>
          <Routes>
            <Route path="/documents/:id" element={<DocumentReviewPage />} />
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    )

    expect(await screen.findByText(/MATH_GRAND_TOTAL_MISMATCH/i)).toBeInTheDocument()
    expect(screen.getAllByText('Human Corrected').length).toBeGreaterThanOrEqual(1)
    expect(screen.getAllByText('AI Extracted').length).toBeGreaterThanOrEqual(1)

    const totalInput = screen.getByLabelText('Grand Total')
    await userEvent.clear(totalInput)
    await userEvent.type(totalInput, '1944')

    await userEvent.click(screen.getByRole('button', { name: /Save Corrections/i }))

    await waitFor(() => {
      expect(api.reviewExtraction).toHaveBeenCalledWith(
        '22222222-2222-2222-2222-222222222222',
        expect.objectContaining({
          total: 1944,
          approve: false,
        }),
      )
    })
  })

  it('DocumentReviewPage renders image/png previews with definite block width sizing', async () => {
    const pngDetail: DocumentDetailDto = {
      id: '55555555-5555-5555-5555-555555555555',
      originalFileName: 'receipt-scan.png',
      contentType: 'image/png',
      fileSizeBytes: 15200,
      fileHashSha256: '1234567890abcdef1234567890abcdef',
      pageCount: 1,
      documentType: 'Invoice',
      status: 'Completed',
      isDuplicate: false,
      duplicateOfDocumentId: null,
      isDemoDocument: false,
      isRecordedResult: false,
      failureReason: null,
      uploadedBy: 'session:test',
      createdAt: '2026-03-15T10:00:00Z',
      updatedAt: '2026-03-15T10:00:02Z',
      processedAt: '2026-03-15T10:00:02Z',
      processingAttempts: [],
      auditHistory: [],
      extraction: null,
    }

    vi.mocked(api.getDocument).mockResolvedValue(pngDetail)
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockResolvedValue({
      ok: true,
      status: 200,
      arrayBuffer: async () => new Uint8Array([137, 80, 78, 71]).buffer,
    } as Response)

    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <MemoryRouter initialEntries={['/documents/55555555-5555-5555-5555-555555555555']}>
          <Routes>
            <Route path="/documents/:id" element={<DocumentReviewPage />} />
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    )

    const img = await screen.findByAltText('receipt-scan.png')
    expect(img).toBeInTheDocument()
    expect(img).toHaveStyle({ width: '100%' })
    fetchSpy.mockRestore()
  })
})
