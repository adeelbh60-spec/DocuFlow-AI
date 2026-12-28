using DocuFlow.Application.Abstractions;
using DocuFlow.Application.DTOs;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocuFlow.Infrastructure.Persistence;

public sealed class DocumentRepository(DocuFlowDbContext dbContext) : IDocumentRepository
{
    public async Task AddAsync(Document document, CancellationToken cancellationToken = default)
    {
        dbContext.Documents.Add(document);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<Document?> GetByIdAsync(Guid id, bool includeDetails = true, CancellationToken cancellationToken = default)
    {
        if (!includeDetails)
        {
            return await dbContext.Documents.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        }

        return await dbContext.Documents
            .AsSplitQuery()
            .Include(d => d.ExtractionResult!)
                .ThenInclude(er => er.Invoice!)
                    .ThenInclude(inv => inv.LineItems)
            .Include(d => d.ExtractionResult!)
                .ThenInclude(er => er.ValidationFindings)
            .Include(d => d.ProcessingAttempts)
            .Include(d => d.AuditEntries)
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
    }

    public Task<Document?> FindFirstByHashAsync(
        string sha256Hash,
        Guid? excludeDocumentId = null,
        string? viewerUserId = null,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Documents.AsNoTracking().Where(d => d.FileHashSha256 == sha256Hash);
        if (!string.IsNullOrWhiteSpace(viewerUserId))
        {
            query = query.Where(d => d.IsDemoDocument || d.UploadedBy == viewerUserId);
        }

        if (excludeDocumentId.HasValue)
        {
            query = query.Where(d => d.Id != excludeDocumentId.Value);
        }

        return query.OrderBy(d => d.CreatedAt).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Guid?> FindDuplicateInvoiceAsync(
        string? supplierName,
        string? invoiceNumber,
        Guid excludeDocumentId,
        string? viewerUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(supplierName) || string.IsNullOrWhiteSpace(invoiceNumber))
        {
            return null;
        }

        var normalizedSupplier = supplierName.Trim().ToLowerInvariant();
        var normalizedNumber = invoiceNumber.Trim().ToLowerInvariant();

        var query = from er in dbContext.ExtractionResults.AsNoTracking()
                    join doc in dbContext.Documents.AsNoTracking() on er.DocumentId equals doc.Id
                    where er.DocumentId != excludeDocumentId
                          && (string.IsNullOrEmpty(viewerUserId) || doc.IsDemoDocument || doc.UploadedBy == viewerUserId)
                          && er.Invoice != null
                          && er.Invoice.InvoiceNumber != null
                          && er.Invoice.Supplier.Name != null
                          && er.Invoice.InvoiceNumber.ToLower() == normalizedNumber
                          && er.Invoice.Supplier.Name.ToLower() == normalizedSupplier
                    select (Guid?)er.DocumentId;

        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<PagedResultDto<DocumentListItemDto>> GetPagedAsync(
        DocumentQueryRequest request,
        string viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Documents
            .AsNoTracking()
            .Where(d => d.IsDemoDocument || d.UploadedBy == viewerUserId)
            .Include(d => d.ExtractionResult!)
                .ThenInclude(er => er.Invoice)
            .Include(d => d.ExtractionResult!)
                .ThenInclude(er => er.ValidationFindings)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<DocumentStatus>(request.Status, ignoreCase: true, out var statusFilter))
        {
            query = query.Where(d => d.Status == statusFilter);
        }

        if (!string.IsNullOrWhiteSpace(request.DocumentType)
            && Enum.TryParse<DocumentType>(request.DocumentType, ignoreCase: true, out var typeFilter))
        {
            query = query.Where(d => d.DocumentType == typeFilter);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            query = query.Where(d =>
                d.OriginalFileName.ToLower().Contains(term) ||
                (d.ExtractionResult != null && d.ExtractionResult.Invoice != null && (
                    (d.ExtractionResult.Invoice.InvoiceNumber != null && d.ExtractionResult.Invoice.InvoiceNumber.ToLower().Contains(term)) ||
                    (d.ExtractionResult.Invoice.Supplier.Name != null && d.ExtractionResult.Invoice.Supplier.Name.ToLower().Contains(term)) ||
                    (d.ExtractionResult.Invoice.Customer.Name != null && d.ExtractionResult.Invoice.Customer.Name.ToLower().Contains(term))
                )));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var desc = string.Equals(request.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);

        query = request.SortBy.ToLowerInvariant() switch
        {
            "filename" => desc ? query.OrderByDescending(d => d.OriginalFileName) : query.OrderBy(d => d.OriginalFileName),
            "status" => desc ? query.OrderByDescending(d => d.Status) : query.OrderBy(d => d.Status),
            "totalamount" => desc
                ? query.OrderByDescending(d => d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Total : null)
                : query.OrderBy(d => d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Total : null),
            "suppliername" => desc
                ? query.OrderByDescending(d => d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Supplier.Name : null)
                : query.OrderBy(d => d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Supplier.Name : null),
            "invoicenumber" => desc
                ? query.OrderByDescending(d => d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.InvoiceNumber : null)
                : query.OrderBy(d => d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.InvoiceNumber : null),
            _ => desc ? query.OrderByDescending(d => d.CreatedAt) : query.OrderBy(d => d.CreatedAt)
        };

        var items = await query
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(d => new DocumentListItemDto(
                d.Id,
                d.OriginalFileName,
                d.ContentType,
                d.FileSizeBytes,
                d.PageCount,
                d.DocumentType.ToString(),
                d.Status.ToString(),
                d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Supplier.Name : null,
                d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.InvoiceNumber : null,
                d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Currency : null,
                d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Total : null,
                d.ExtractionResult != null ? d.ExtractionResult.ValidationOutcome.ToString() : null,
                d.ExtractionResult != null ? d.ExtractionResult.ValidationFindings.Count(f => f.Severity == ValidationSeverity.Warning) : 0,
                d.ExtractionResult != null ? d.ExtractionResult.ValidationFindings.Count(f => f.Severity == ValidationSeverity.Error) : 0,
                d.IsDuplicate,
                d.IsDemoDocument,
                d.IsRecordedResult,
                d.ExtractionResult != null && d.ExtractionResult.HasHumanCorrections,
                d.CreatedAt,
                d.ProcessedAt))
            .ToListAsync(cancellationToken);

        var totalPages = (int)Math.Ceiling(totalCount / (double)request.PageSize);
        return new PagedResultDto<DocumentListItemDto>(items, request.Page, request.PageSize, totalCount, totalPages);
    }

    public async Task UpdateAsync(Document document, CancellationToken cancellationToken = default)
    {
        if (dbContext.Entry(document).State == EntityState.Detached)
        {
            dbContext.Documents.Update(document);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
    {
        dbContext.Documents.Remove(document);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddAuditEntryAsync(AuditEntry auditEntry, CancellationToken cancellationToken = default)
    {
        dbContext.AuditEntries.Add(auditEntry);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Document>> GetExpiredDocumentsAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        return await dbContext.Documents
            .Where(d => !d.IsDemoDocument && d.ExpiresAt != null && d.ExpiresAt <= cutoff)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountAllAsync(CancellationToken cancellationToken = default) =>
        dbContext.Documents.CountAsync(cancellationToken);
}
