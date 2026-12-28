using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Application.DTOs;
using DocuFlow.Application.Mappings;
using FluentValidation;

namespace DocuFlow.Application.UseCases;

public sealed class GetDocumentUseCase(
    IDocumentRepository documentRepository,
    IDocumentStorage documentStorage,
    ICurrentUser currentUser)
{
    public async Task<DocumentDetailDto> ExecuteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var document = await documentRepository.GetByIdAsync(id, includeDetails: true, cancellationToken);
        if (document is null || !document.CanBeAccessedBy(currentUser.UserId))
        {
            throw new NotFoundException("Document", id);
        }

        return DtoMapper.ToDetailDto(document);
    }

    public async Task<(Stream Stream, string ContentType, string FileName)> OpenFileAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var document = await documentRepository.GetByIdAsync(id, includeDetails: false, cancellationToken);
        if (document is null || !document.CanBeAccessedBy(currentUser.UserId))
        {
            throw new NotFoundException("Document", id);
        }

        if (!await documentStorage.ExistsAsync(document.StoragePath, cancellationToken))
        {
            throw new NotFoundException("DocumentFile", id);
        }

        var stream = await documentStorage.OpenReadAsync(document.StoragePath, cancellationToken);
        return (stream, document.ContentType, document.OriginalFileName);
    }
}

public sealed class GetDocumentsUseCase(
    IDocumentRepository documentRepository,
    IValidator<DocumentQueryRequest> validator,
    ICurrentUser currentUser)
{
    public async Task<PagedResultDto<DocumentListItemDto>> ExecuteAsync(
        DocumentQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw new ValidationAppException(
                "Invalid document query parameters.",
                validation.ToDictionary());
        }

        return await documentRepository.GetPagedAsync(request, currentUser.UserId, cancellationToken);
    }
}
