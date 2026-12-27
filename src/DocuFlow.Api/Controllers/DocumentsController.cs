using DocuFlow.Application.Common;
using DocuFlow.Application.DTOs;
using DocuFlow.Application.UseCases;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocuFlow.Api.Controllers;

[ApiController]
[Route("api/documents")]
[EnableRateLimiting("api")]
public sealed class DocumentsController(
    UploadDocumentUseCase uploadUseCase,
    GetDocumentsUseCase getDocumentsUseCase,
    GetDocumentUseCase getDocumentUseCase,
    RetryExtractionUseCase retryUseCase,
    ReviewExtractionUseCase reviewUseCase,
    DeleteDocumentUseCase deleteUseCase,
    ExportExtractionUseCase exportUseCase,
    GetAnalyticsAndHistoryUseCase analyticsUseCase) : ControllerBase
{
    /// <summary>
    /// Upload a PDF, PNG, or JPG document and enqueue durable AI extraction.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("upload")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [ProducesResponseType<UploadDocumentResponseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<UploadDocumentResponseDto>> Upload(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            throw new ValidationAppException("A document file must be provided in the 'file' form field.");
        }

        await using var stream = file.OpenReadStream();
        var command = new UploadDocumentCommand(
            file.FileName,
            file.ContentType ?? "application/octet-stream",
            file.Length,
            stream);

        var result = await uploadUseCase.ExecuteAsync(command, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    /// <summary>
    /// List documents with pagination, search, status/type filtering, and sorting.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResultDto<DocumentListItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResultDto<DocumentListItemDto>>> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery] string? documentType = null,
        [FromQuery] string sortBy = "createdAt",
        [FromQuery] string sortDirection = "desc",
        CancellationToken cancellationToken = default)
    {
        var query = new DocumentQueryRequest(page, pageSize, search, status, documentType, sortBy, sortDirection);
        var result = await getDocumentsUseCase.ExecuteAsync(query, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Retrieve full document metadata, status, structured extraction, processing attempts, and audit log.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DocumentDetailDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var detail = await getDocumentUseCase.ExecuteAsync(id, cancellationToken);
        return Ok(detail);
    }

    /// <summary>
    /// Securely stream the original PDF or image file for document viewing or download.
    /// </summary>
    [HttpGet("{id:guid}/file")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetFile(
        Guid id,
        [FromQuery] bool download = false,
        CancellationToken cancellationToken = default)
    {
        var (stream, contentType, fileName) = await getDocumentUseCase.OpenFileAsync(id, cancellationToken);
        Response.Headers["X-Content-Type-Options"] = "nosniff";

        if (download)
        {
            return File(stream, contentType, fileName, enableRangeProcessing: true);
        }

        return File(stream, contentType, enableRangeProcessing: true);
    }

    /// <summary>
    /// Delete a document and its stored file and extraction records.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await deleteUseCase.ExecuteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Retry AI extraction on a document.
    /// </summary>
    [HttpPost("{id:guid}/retry")]
    [EnableRateLimiting("upload")]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DocumentDetailDto>> Retry(Guid id, CancellationToken cancellationToken)
    {
        var detail = await retryUseCase.ExecuteAsync(id, cancellationToken);
        return AcceptedAtAction(nameof(GetById), new { id }, detail);
    }

    /// <summary>
    /// Retrieve the structured extraction result for a document.
    /// </summary>
    [HttpGet("{id:guid}/extraction")]
    [ProducesResponseType<ExtractionResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExtractionResultDto>> GetExtraction(Guid id, CancellationToken cancellationToken)
    {
        var extraction = await analyticsUseCase.GetExtractionAsync(id, cancellationToken);
        return Ok(extraction);
    }

    /// <summary>
    /// Save human corrections or approve an extraction result, recording field-level audit history.
    /// </summary>
    [HttpPatch("{id:guid}/extraction")]
    [ProducesResponseType<ExtractionResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ExtractionResultDto>> ReviewExtraction(
        Guid id,
        [FromBody] ReviewExtractionRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await reviewUseCase.ExecuteAsync(id, request, cancellationToken);
        return Ok(updated);
    }

    /// <summary>
    /// Export extracted invoice data as JSON or CSV.
    /// </summary>
    [HttpGet("{id:guid}/export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Export(
        Guid id,
        [FromQuery] string format = "json",
        CancellationToken cancellationToken = default)
    {
        var exported = await exportUseCase.ExecuteAsync(id, format, cancellationToken);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(exported.Content, exported.ContentType, exported.FileName);
    }
}
