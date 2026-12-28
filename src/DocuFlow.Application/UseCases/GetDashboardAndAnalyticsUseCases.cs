using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.DTOs;
using DocuFlow.Application.Mappings;
using Microsoft.Extensions.Options;

namespace DocuFlow.Application.UseCases;

public sealed class GetDashboardSummaryUseCase(
    IExtractionRepository extractionRepository,
    IDocumentExtractionProvider extractionProvider,
    IDemoQuotaService demoQuotaService,
    ICurrentUser currentUser,
    IOptions<DemoModeOptions> demoOptions,
    IOptions<DocumentProcessingOptions> processingOptions)
{
    public async Task<DashboardSummaryDto> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var usedToday = await demoQuotaService.GetUsedTodayAsync(cancellationToken);
        var banner = new SystemStatusBannerDto(
            DemoModeEnabled: demoOptions.Value.Enabled,
            LiveAiConfigured: extractionProvider.IsLiveConfigured,
            ConfiguredProvider: extractionProvider.ProviderName,
            ConfiguredModel: extractionProvider.ConfiguredModel,
            DailyLiveQuota: demoQuotaService.GetDailyLimit(),
            DailyLiveUsed: usedToday,
            MaxUploadSizeMb: (int)(processingOptions.Value.MaxUploadSizeBytes / (1024 * 1024)),
            MaxPdfPages: processingOptions.Value.MaxPdfPages);

        return await extractionRepository.GetDashboardSummaryAsync(banner, currentUser.UserId, cancellationToken);
    }
}

public sealed class GetAnalyticsAndHistoryUseCase(
    IDocumentRepository documentRepository,
    IExtractionRepository extractionRepository,
    IBenchmarkReportReader benchmarkReportReader,
    ICurrentUser currentUser)
{
    public async Task<ExtractionResultDto> GetExtractionAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        var document = await documentRepository.GetByIdAsync(documentId, includeDetails: false, cancellationToken);
        if (document is null || !document.CanBeAccessedBy(currentUser.UserId))
        {
            throw new NotFoundException("Document", documentId);
        }

        var result = await extractionRepository.GetByDocumentIdAsync(documentId, cancellationToken)
            ?? throw new NotFoundException("ExtractionResult", documentId);
        return DtoMapper.ToExtractionDto(result);
    }

    public Task<PagedResultDto<ProcessingAttemptDto>> GetHistoryAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);
        return extractionRepository.GetProcessingHistoryAsync(safePage, safePageSize, currentUser.UserId, cancellationToken);
    }

    public async Task<AiAnalyticsDto> GetAnalyticsAsync(CancellationToken cancellationToken = default)
    {
        var benchmark = await benchmarkReportReader.ReadLatestBenchmarkAsync(cancellationToken);
        return await extractionRepository.GetAiAnalyticsAsync(benchmark, currentUser.UserId, cancellationToken);
    }
}
