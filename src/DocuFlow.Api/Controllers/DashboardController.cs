using DocuFlow.Application.DTOs;
using DocuFlow.Application.UseCases;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocuFlow.Api.Controllers;

[ApiController]
[Route("api")]
[EnableRateLimiting("api")]
public sealed class DashboardController(
    GetDashboardSummaryUseCase dashboardSummaryUseCase,
    GetAnalyticsAndHistoryUseCase analyticsAndHistoryUseCase) : ControllerBase
{
    /// <summary>
    /// Retrieve dashboard KPIs, live system status banner, 7-day processing activity, and recent documents.
    /// </summary>
    [HttpGet("dashboard/summary")]
    [ProducesResponseType<DashboardSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardSummaryDto>> GetSummary(CancellationToken cancellationToken)
    {
        var summary = await dashboardSummaryUseCase.ExecuteAsync(cancellationToken);
        return Ok(summary);
    }

    /// <summary>
    /// Retrieve paginated processing attempt history across all documents.
    /// </summary>
    [HttpGet("processing-history")]
    [ProducesResponseType<PagedResultDto<ProcessingAttemptDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<ProcessingAttemptDto>>> GetProcessingHistory(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var history = await analyticsAndHistoryUseCase.GetHistoryAsync(page, pageSize, cancellationToken);
        return Ok(history);
    }

    /// <summary>
    /// Retrieve AI extraction telemetry, model performance breakdown, validation failure statistics, and benchmark accuracy reports.
    /// </summary>
    [HttpGet("analytics")]
    [ProducesResponseType<AiAnalyticsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AiAnalyticsDto>> GetAnalytics(CancellationToken cancellationToken)
    {
        var analytics = await analyticsAndHistoryUseCase.GetAnalyticsAsync(cancellationToken);
        return Ok(analytics);
    }
}
