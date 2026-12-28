using System.Diagnostics;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Services;
using Microsoft.Extensions.Logging;

namespace DocuFlow.Application.UseCases;

public sealed record ProcessDocumentOutcome(
    bool Succeeded,
    bool IsTransientFailure,
    string? ErrorMessage,
    TimeSpan? SuggestedRetryDelay = null);

public sealed class ProcessDocumentUseCase(
    IDocumentRepository documentRepository,
    IExtractionRepository extractionRepository,
    IDocumentStorage documentStorage,
    IDocumentContentExtractor contentExtractor,
    IDocumentExtractionProvider extractionProvider,
    IClock clock,
    ILogger<ProcessDocumentUseCase> logger)
{
    public async Task<ProcessDocumentOutcome> ExecuteAsync(
        Guid documentId,
        Guid? jobId,
        int attemptNumber,
        CancellationToken cancellationToken = default)
    {
        var document = await documentRepository.GetByIdAsync(documentId, includeDetails: true, cancellationToken);
        if (document is null)
        {
            logger.LogWarning("Skipping extraction for missing DocumentId={DocumentId}", documentId);
            return new ProcessDocumentOutcome(false, IsTransientFailure: false, "Document no longer exists.");
        }

        var startedAt = clock.UtcNow;
        var sw = Stopwatch.StartNew();

        document.MarkProcessing(startedAt);
        await documentRepository.UpdateAsync(document, cancellationToken);

        try
        {
            await using var fileStream = await documentStorage.OpenReadAsync(document.StoragePath, cancellationToken);
            var preparedContent = await contentExtractor.PrepareForExtractionAsync(document, fileStream, cancellationToken);

            var providerResult = await extractionProvider.ExtractAsync(
                new ExtractionProviderRequest(document, preparedContent, document.FileHashSha256),
                cancellationToken);

            sw.Stop();
            var completedAt = clock.UtcNow;
            var totalDurationMs = Math.Max(providerResult.DurationMs, sw.ElapsedMilliseconds);

            var extractionResultId = document.ExtractionResult?.Id ?? Guid.NewGuid();
            var domainInvoice = providerResult.ExtractedData.ToDomainInvoice(extractionResultId);

            // Cross-document duplicate invoice number check scoped to uploader's session + demo samples
            var duplicateInvoiceDocId = await documentRepository.FindDuplicateInvoiceAsync(
                domainInvoice.Supplier.Name,
                domainInvoice.InvoiceNumber,
                document.Id,
                document.UploadedBy,
                cancellationToken);

            var validationReport = InvoiceBusinessValidator.Validate(
                domainInvoice,
                new InvoiceValidationContext(
                    IsFileHashDuplicate: document.IsDuplicate,
                    DuplicateFileDocumentId: document.DuplicateOfDocumentId,
                    IsInvoiceNumberDuplicate: duplicateInvoiceDocId.HasValue,
                    DuplicateInvoiceDocumentId: duplicateInvoiceDocId));

            var detectedType = providerResult.ExtractedData.MapDocumentType();
            var extractionResult = new ExtractionResult
            {
                Id = extractionResultId,
                DocumentId = document.Id,
                DetectedDocumentType = detectedType,
                RawAiResponseJson = providerResult.RawJson,
                Invoice = domainInvoice,
                ValidationOutcome = validationReport.Outcome,
                ValidationFindings = validationReport.Findings
                    .Select(f => new ValidationFinding
                    {
                        ExtractionResultId = extractionResultId,
                        RuleCode = f.RuleCode,
                        FieldPath = f.FieldPath,
                        Severity = f.Severity,
                        Message = f.Message
                    })
                    .ToList(),
                AiMissingFields = providerResult.ExtractedData.MissingFields ?? [],
                AiWarnings = providerResult.ExtractedData.Warnings ?? [],
                CorrectedFields = [],
                ProviderName = providerResult.ProviderName,
                ModelName = providerResult.ModelName,
                IsRecordedDemo = providerResult.IsRecordedDemo,
                PromptTokens = providerResult.PromptTokens,
                CompletionTokens = providerResult.CompletionTokens,
                TotalTokens = providerResult.TotalTokens,
                ProcessingDurationMs = totalDurationMs,
                HasHumanCorrections = false,
                IsApproved = false,
                CreatedAt = startedAt,
                UpdatedAt = completedAt
            };

            await extractionRepository.SaveExtractionResultAsync(extractionResult, cancellationToken);

            await extractionRepository.AddProcessingAttemptAsync(new ProcessingAttempt
            {
                DocumentId = document.Id,
                ExtractionJobId = jobId,
                AttemptNumber = attemptNumber,
                ProviderName = providerResult.ProviderName,
                ModelName = providerResult.ModelName,
                IsSuccess = true,
                IsRecordedDemo = providerResult.IsRecordedDemo,
                StartedAt = startedAt,
                CompletedAt = completedAt,
                DurationMs = totalDurationMs,
                PromptTokens = providerResult.PromptTokens,
                CompletionTokens = providerResult.CompletionTokens,
                TotalTokens = providerResult.TotalTokens,
                ValidationOutcome = validationReport.Outcome
            }, cancellationToken);

            document.CompleteExtraction(detectedType, validationReport.Outcome, providerResult.IsRecordedDemo, completedAt);
            await documentRepository.UpdateAsync(document, cancellationToken);

            await documentRepository.AddAuditEntryAsync(new AuditEntry
            {
                DocumentId = document.Id,
                Action = "ExtractionCompleted",
                Actor = "system",
                Summary = $"Extracted as {detectedType} using {providerResult.ProviderName} ({providerResult.ModelName}) in {totalDurationMs}ms. Validation outcome: {validationReport.Outcome}.",
                CreatedAt = completedAt
            }, cancellationToken);

            logger.LogInformation(
                "Document extraction succeeded. DocumentId={DocumentId} JobId={JobId} Provider={Provider} Model={Model} IsRecordedDemo={IsRecordedDemo} DurationMs={DurationMs} TotalTokens={TotalTokens} ValidationOutcome={ValidationOutcome} FindingsCount={FindingsCount}",
                document.Id,
                jobId,
                providerResult.ProviderName,
                providerResult.ModelName,
                providerResult.IsRecordedDemo,
                totalDurationMs,
                providerResult.TotalTokens,
                validationReport.Outcome,
                validationReport.Findings.Count);

            return new ProcessDocumentOutcome(true, IsTransientFailure: false, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            var failedAt = clock.UtcNow;
            var safeErrorMessage = SanitizeErrorMessage(ex);
            var isTransient = ex is HttpRequestException or TaskCanceledException or TimeoutException;
            TimeSpan? suggestedDelay = (ex as ProviderRateLimitException)?.RetryAfter;

            await extractionRepository.AddProcessingAttemptAsync(new ProcessingAttempt
            {
                DocumentId = document.Id,
                ExtractionJobId = jobId,
                AttemptNumber = attemptNumber,
                ProviderName = extractionProvider.ProviderName,
                ModelName = extractionProvider.ConfiguredModel,
                IsSuccess = false,
                IsRecordedDemo = false,
                StartedAt = startedAt,
                CompletedAt = failedAt,
                DurationMs = sw.ElapsedMilliseconds,
                ErrorMessage = safeErrorMessage
            }, cancellationToken);

            logger.LogWarning(
                ex,
                "Document extraction attempt failed. DocumentId={DocumentId} JobId={JobId} Attempt={Attempt} Transient={IsTransient} DurationMs={DurationMs} Reason={Reason}",
                document.Id,
                jobId,
                attemptNumber,
                isTransient,
                sw.ElapsedMilliseconds,
                safeErrorMessage);

            return new ProcessDocumentOutcome(false, IsTransientFailure: isTransient, safeErrorMessage, suggestedDelay);
        }
    }

    public async Task MarkDocumentTerminalFailureAsync(
        Guid documentId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var document = await documentRepository.GetByIdAsync(documentId, includeDetails: false, cancellationToken);
        if (document is null)
        {
            return;
        }

        var now = clock.UtcNow;
        document.MarkFailed(reason, now);
        await documentRepository.UpdateAsync(document, cancellationToken);

        await documentRepository.AddAuditEntryAsync(new AuditEntry
        {
            DocumentId = document.Id,
            Action = "ExtractionFailed",
            Actor = "system",
            Summary = $"Document processing failed after maximum attempts: {reason}",
            CreatedAt = now
        }, cancellationToken);
    }

    private static string SanitizeErrorMessage(Exception ex)
    {
        var msg = ex.Message;
        if (string.IsNullOrWhiteSpace(msg))
        {
            return "Unexpected extraction processing error.";
        }

        return msg.Length > 400 ? msg[..400] : msg;
    }
}
