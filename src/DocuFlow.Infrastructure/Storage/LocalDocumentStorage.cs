using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Application.Configuration;
using Microsoft.Extensions.Options;

namespace DocuFlow.Infrastructure.Storage;

public sealed class LocalDocumentStorage : IDocumentStorage
{
    private readonly string _rootDirectory;

    public LocalDocumentStorage(IOptions<DocumentProcessingOptions> options)
    {
        var configuredPath = string.IsNullOrWhiteSpace(options.Value.StorageRootPath)
            ? "uploads"
            : options.Value.StorageRootPath;

        _rootDirectory = Path.GetFullPath(configuredPath);
        Directory.CreateDirectory(_rootDirectory);
    }

    public async Task<string> SaveAsync(string safeFileName, Stream content, CancellationToken cancellationToken = default)
    {
        var cleanName = Path.GetFileName(safeFileName);
        if (string.IsNullOrWhiteSpace(cleanName) || cleanName != safeFileName)
        {
            throw new ValidationAppException("Invalid storage file name.");
        }

        var dateFolder = DateTime.UtcNow.ToString("yyyyMM");
        var relativeKey = Path.Combine(dateFolder, cleanName).Replace('\\', '/');
        await SaveAtPathAsync(relativeKey, content, cancellationToken);
        return relativeKey;
    }

    public async Task SaveAtPathAsync(string storagePath, Stream content, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storagePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using var fileStream = new FileStream(
            fullPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);

        await content.CopyToAsync(fileStream, cancellationToken);
    }

    public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storagePath);
        if (!File.Exists(fullPath))
        {
            throw new NotFoundException("StoredDocument", storagePath);
        }

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return Task.FromResult(stream);
    }

    public Task<bool> ExistsAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storagePath);
        return Task.FromResult(File.Exists(fullPath));
    }

    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storagePath);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    private string ResolveSafePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new ValidationAppException("Storage path cannot be empty.");
        }

        var normalized = relativePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_rootDirectory, normalized));

        var rootWithSep = _rootDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? _rootDirectory
            : _rootDirectory + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(rootWithSep, StringComparison.Ordinal))
        {
            throw new ValidationAppException("Path traversal detected in storage path.");
        }

        return fullPath;
    }
}
