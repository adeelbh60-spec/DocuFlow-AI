using System.Security.Cryptography;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.DTOs;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocuFlow.Application.UseCases;

public sealed class UploadDocumentUseCase(
    IDocumentRepository documentRepository,
    IDocumentStorage documentStorage,
    IDocumentContentExtractor contentExtractor,
    IExtractionQueue extractionQueue,
    ICurrentUser currentUser,
    IClock clock,
    IOptions<DocumentProcessingOptions> processingOptions,
    IOptions<DemoModeOptions> demoOptions,
    IOptions<BackgroundWorkerOptions> workerOptions,
    ILogger<UploadDocumentUseCase> logger)
{
    public async Task<UploadDocumentResponseDto> ExecuteAsync(
        UploadDocumentCommand command,
        CancellationToken cancellationToken = default)
    {
        var options = processingOptions.Value;

        if (string.IsNullOrWhiteSpace(command.FileName))
        {
            throw new ValidationAppException("File name is required.");
        }

        if (command.FileSizeBytes <= 0)
        {
            throw new ValidationAppException("Uploaded file is empty.");
        }

        if (command.FileSizeBytes > options.MaxUploadSizeBytes)
        {
            var maxMb = options.MaxUploadSizeBytes / (1024.0 * 1024.0);
            throw new ValidationAppException($"File exceeds maximum allowed upload size of {maxMb:0.#} MB.");
        }

        using var memoryStream = new MemoryStream((int)Math.Min(command.FileSizeBytes, options.MaxUploadSizeBytes));
        await command.ContentStream.CopyToAsync(memoryStream, cancellationToken);
        var fileBytes = memoryStream.ToArray();

        if (fileBytes.Length == 0)
        {
            throw new ValidationAppException("Uploaded file contains zero bytes.");
        }

        if (fileBytes.Length > options.MaxUploadSizeBytes)
        {
            var maxMb = options.MaxUploadSizeBytes / (1024.0 * 1024.0);
            throw new ValidationAppException($"File exceeds maximum allowed upload size of {maxMb:0.#} MB.");
        }

        // Server-side magic-byte and PDF page-count validation
        var inspected = contentExtractor.ValidateAndInspect(command.FileName, fileBytes);
        if (inspected.PageCount > options.MaxPdfPages)
        {
            throw new ValidationAppException(
                $"PDF has {inspected.PageCount} pages, exceeding the configured maximum of {options.MaxPdfPages} pages.");
        }

        // Sanitize original display filename (prevent path traversal / control characters)
        var sanitizedDisplayName = SanitizeDisplayFileName(command.FileName, inspected.CanonicalExtension);

        // Compute SHA-256 hash
        var sha256Hex = Convert.ToHexStringLower(SHA256.HashData(fileBytes));

        // Detect duplicate upload by content hash within viewer's own session + demo documents
        var existingByHash = await documentRepository.FindFirstByHashAsync(sha256Hex, null, currentUser.UserId, cancellationToken);

        // Generate safe server-side filename
        var documentId = Guid.NewGuid();
        var safeServerFileName = $"{documentId:N}{inspected.CanonicalExtension}";

        using var saveStream = new MemoryStream(fileBytes, writable: false);
        var storagePath = await documentStorage.SaveAsync(safeServerFileName, saveStream, cancellationToken);

        var now = clock.UtcNow;
        DateTimeOffset? expiresAt = demoOptions.Value.Enabled && options.TempDocumentRetentionHours > 0
            ? now.AddHours(options.TempDocumentRetentionHours)
            : null;

        var document = new Document
        {
            Id = documentId,
            OriginalFileName = sanitizedDisplayName,
            StoredFileName = safeServerFileName,
            StoragePath = storagePath,
            ContentType = inspected.CanonicalContentType,
            FileSizeBytes = fileBytes.Length,
            FileHashSha256 = sha256Hex,
            PageCount = inspected.PageCount,
            DocumentType = DocumentType.Unknown,
            Status = DocumentStatus.Queued,
            IsDuplicate = existingByHash is not null,
            DuplicateOfDocumentId = existingByHash?.Id,
            IsDemoDocument = false,
            UploadedBy = currentUser.UserId,
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = expiresAt
        };

        document.AuditEntries.Add(new AuditEntry
        {
            DocumentId = document.Id,
            Action = "DocumentUploaded",
            Actor = currentUser.UserId,
            Summary = existingByHash is not null
                ? $"Uploaded '{sanitizedDisplayName}' ({fileBytes.Length} bytes, {inspected.PageCount} page(s)); duplicate of {existingByHash.Id}."
                : $"Uploaded '{sanitizedDisplayName}' ({fileBytes.Length} bytes, {inspected.PageCount} page(s)).",
            CreatedAt = now
        });

        await documentRepository.AddAsync(document, cancellationToken);
        var job = await extractionQueue.EnqueueAsync(document.Id, workerOptions.Value.MaxRetryAttempts, cancellationToken);

        logger.LogInformation(
            "Document uploaded and queued for extraction. DocumentId={DocumentId} JobId={JobId} ContentType={ContentType} SizeBytes={SizeBytes} Pages={PageCount} IsDuplicate={IsDuplicate}",
            document.Id,
            job.Id,
            document.ContentType,
            document.FileSizeBytes,
            document.PageCount,
            document.IsDuplicate);

        return new UploadDocumentResponseDto(
            document.Id,
            document.OriginalFileName,
            document.ContentType,
            document.FileSizeBytes,
            document.PageCount,
            document.Status.ToString(),
            document.IsDuplicate,
            document.DuplicateOfDocumentId,
            document.CreatedAt);
    }

    public static string SanitizeDisplayFileName(string rawFileName, string fallbackExtension)
    {
        // Normalize both Windows and Unix separators to prevent path traversal
        var normalized = rawFileName.Replace('\\', '/');
        var baseName = Path.GetFileName(normalized).Trim();
        var cleanedChars = baseName
            .Where(ch => !char.IsControl(ch) && ch is not ('<' or '>' or ':' or '"' or '|' or '?' or '*'))
            .ToArray();
        var sanitized = new string(cleanedChars).Trim();

        if (string.IsNullOrWhiteSpace(sanitized) || sanitized is "." or "..")
        {
            return $"document{fallbackExtension}";
        }

        return sanitized.Length > 180 ? sanitized[..180] : sanitized;
    }
}
