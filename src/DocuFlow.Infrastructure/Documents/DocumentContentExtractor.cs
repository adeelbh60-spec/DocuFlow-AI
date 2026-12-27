using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Application.Configuration;
using DocuFlow.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace DocuFlow.Infrastructure.Documents;

public sealed class DocumentContentExtractor(
    IOptions<DocumentProcessingOptions> options,
    ILogger<DocumentContentExtractor> logger) : IDocumentContentExtractor
{
    private const int MaxAllowedImageDimension = 12000;

    public ValidatedUploadHeader ValidateAndInspect(string originalFileName, byte[] fileBytes)
    {
        if (fileBytes is null || fileBytes.Length < 8)
        {
            throw new UnsupportedDocumentException("Uploaded file is too small or corrupted.");
        }

        // 1. PDF Magic bytes: %PDF-
        if (fileBytes[0] == 0x25 && fileBytes[1] == 0x50 && fileBytes[2] == 0x44 && fileBytes[3] == 0x46 && fileBytes[4] == 0x2D)
        {
            try
            {
                using var pdf = PdfDocument.Open(fileBytes);
                if (pdf.NumberOfPages <= 0)
                {
                    throw new ValidationAppException("Uploaded PDF contains zero pages.");
                }

                return new ValidatedUploadHeader("application/pdf", ".pdf", pdf.NumberOfPages);
            }
            catch (AppException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Rejected malformed PDF during upload inspection.");
                throw new ValidationAppException("Uploaded PDF file is malformed, encrypted, or unreadable.");
            }
        }

        // 2. PNG Magic bytes: 89 50 4E 47 0D 0A 1A 0A
        if (fileBytes[0] == 0x89 && fileBytes[1] == 0x50 && fileBytes[2] == 0x4E && fileBytes[3] == 0x47
            && fileBytes[4] == 0x0D && fileBytes[5] == 0x0A && fileBytes[6] == 0x1A && fileBytes[7] == 0x0A)
        {
            ValidateImageDimensions(fileBytes, "PNG");
            return new ValidatedUploadHeader("image/png", ".png", 1);
        }

        // 3. JPEG Magic bytes: FF D8 FF
        if (fileBytes[0] == 0xFF && fileBytes[1] == 0xD8 && fileBytes[2] == 0xFF)
        {
            ValidateImageDimensions(fileBytes, "JPEG");
            return new ValidatedUploadHeader("image/jpeg", ".jpg", 1);
        }

        throw new UnsupportedDocumentException(
            "Unsupported file content. Only valid PDF, PNG, and JPG/JPEG documents are accepted.");
    }

    public async Task<PreparedDocumentContent> PrepareForExtractionAsync(
        Document document,
        Stream fileStream,
        CancellationToken cancellationToken = default)
    {
        using var ms = new MemoryStream();
        await fileStream.CopyToAsync(ms, cancellationToken);
        var bytes = ms.ToArray();

        if (string.Equals(document.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            return PreparePdfContent(document, bytes);
        }

        // Image document (PNG / JPEG)
        var normalizedImage = ResizeAndEncodeImage(bytes, options.Value.MaxRenderedPageDimensionPx);
        return new PreparedDocumentContent(
            document.Id,
            document.OriginalFileName,
            document.ContentType,
            PageCount: 1,
            PagesText: [],
            HasSufficientDigitalText: false,
            VisionImages: [new RenderedPageImage(1, normalizedImage.MimeType, normalizedImage.Bytes)]);
    }

    private PreparedDocumentContent PreparePdfContent(Document document, byte[] pdfBytes)
    {
        var cfg = options.Value;
        var pagesText = new List<ExtractedPageText>();
        int totalNonWhitespaceChars = 0;
        int pageCount;

        try
        {
            using var pdf = PdfDocument.Open(pdfBytes);
            pageCount = Math.Min(pdf.NumberOfPages, cfg.MaxPdfPages);

            for (int pageNum = 1; pageNum <= pageCount; pageNum++)
            {
                var page = pdf.GetPage(pageNum);
                var text = ExtractLayoutPreservingPageText(page);
                pagesText.Add(new ExtractedPageText(pageNum, text));
                totalNonWhitespaceChars += text.Count(c => !char.IsWhiteSpace(c));
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Malformed PDF encountered while preparing DocumentId={DocumentId}", document.Id);
            throw new ValidationAppException("PDF document could not be parsed for extraction.");
        }

        bool hasSufficientText = totalNonWhitespaceChars >= cfg.MinCharsPerDigitalPdfPage;
        var visionImages = new List<RenderedPageImage>();

        // Render PDF pages to images when scanned/low-text, or render Page 1 for multimodal layout verification
        int pagesToRender = hasSufficientText
            ? 1
            : Math.Min(pageCount, cfg.MaxVisionImagesPerRequest);

        for (int pageIndex = 0; pageIndex < pagesToRender; pageIndex++)
        {
            var rendered = TryRenderPdfPageToPng(pdfBytes, pageIndex, cfg.MaxRenderedPageDimensionPx, document.Id);
            if (rendered is not null)
            {
                visionImages.Add(new RenderedPageImage(pageIndex + 1, "image/png", rendered));
            }
        }

        return new PreparedDocumentContent(
            document.Id,
            document.OriginalFileName,
            document.ContentType,
            pageCount,
            pagesText,
            hasSufficientText,
            visionImages);
    }

    private static string ExtractLayoutPreservingPageText(Page page)
    {
        var words = page.GetWords().ToList();
        if (words.Count == 0)
        {
            return page.Text?.Trim() ?? string.Empty;
        }

        // Group words by approximate horizontal baseline (4pt bucket) from top to bottom, then left to right
        var lines = words
            .GroupBy(w => (int)Math.Round(w.BoundingBox.Bottom / 4.0))
            .OrderByDescending(g => g.Key)
            .Select(g => string.Join(" ", g.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)));

        return string.Join("\n", lines).Trim();
    }

    private byte[]? TryRenderPdfPageToPng(byte[] pdfBytes, int zeroBasedPage, int maxDimensionPx, Guid documentId)
    {
        try
        {
            if (OperatingSystem.IsLinux() || OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
            {
                using var bitmap = PDFtoImage.Conversion.ToImage(
                    pdfBytes,
                    page: new Index(zeroBasedPage),
                    options: new PDFtoImage.RenderOptions(Dpi: 150));

                return DownscaleAndEncodeBitmap(bitmap, maxDimensionPx);
            }

            return TryExtractEmbeddedPdfImage(pdfBytes, zeroBasedPage + 1, maxDimensionPx);
        }
        catch (Exception ex)
        {
            logger.LogDebug(
                ex,
                "PDFium rasterization unavailable for DocumentId={DocumentId} Page={Page}; falling back to embedded PDF image extraction.",
                documentId,
                zeroBasedPage + 1);

            return TryExtractEmbeddedPdfImage(pdfBytes, zeroBasedPage + 1, maxDimensionPx);
        }
    }

    private static byte[]? TryExtractEmbeddedPdfImage(byte[] pdfBytes, int oneBasedPage, int maxDimensionPx)
    {
        try
        {
            using var pdf = PdfDocument.Open(pdfBytes);
            var page = pdf.GetPage(oneBasedPage);
            var firstImage = page.GetImages().FirstOrDefault();
            if (firstImage is null)
            {
                return null;
            }

            if (firstImage.TryGetPng(out var pngBytes) && pngBytes is { Length: > 0 })
            {
                using var bitmap = SKBitmap.Decode(pngBytes);
                return bitmap is not null ? DownscaleAndEncodeBitmap(bitmap, maxDimensionPx) : pngBytes;
            }

            var rawBytes = firstImage.RawBytes.ToArray();
            using var rawBitmap = SKBitmap.Decode(rawBytes);
            return rawBitmap is not null ? DownscaleAndEncodeBitmap(rawBitmap, maxDimensionPx) : null;
        }
        catch
        {
            return null;
        }
    }

    private static void ValidateImageDimensions(byte[] imageBytes, string formatLabel)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(imageBytes));
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
        {
            throw new ValidationAppException($"Uploaded {formatLabel} image could not be decoded.");
        }

        if (codec.Info.Width > MaxAllowedImageDimension || codec.Info.Height > MaxAllowedImageDimension)
        {
            throw new ValidationAppException(
                $"Image dimensions ({codec.Info.Width}x{codec.Info.Height}) exceed safety limits ({MaxAllowedImageDimension}px).");
        }
    }

    private static (string MimeType, byte[] Bytes) ResizeAndEncodeImage(byte[] imageBytes, int maxDimensionPx)
    {
        using var bitmap = SKBitmap.Decode(imageBytes)
            ?? throw new ValidationAppException("Unable to decode image content.");

        var encoded = DownscaleAndEncodeBitmap(bitmap, maxDimensionPx);
        return ("image/png", encoded);
    }

    private static byte[] DownscaleAndEncodeBitmap(SKBitmap source, int maxDimensionPx)
    {
        int width = source.Width;
        int height = source.Height;

        if (width <= maxDimensionPx && height <= maxDimensionPx)
        {
            using var image = SKImage.FromBitmap(source);
            using var data = image.Encode(SKEncodedImageFormat.Png, 90);
            return data.ToArray();
        }

        double scale = Math.Min((double)maxDimensionPx / width, (double)maxDimensionPx / height);
        int targetW = Math.Max(1, (int)Math.Round(width * scale));
        int targetH = Math.Max(1, (int)Math.Round(height * scale));

        using var resized = source.Resize(new SKImageInfo(targetW, targetH), SKSamplingOptions.Default);
        using var outImage = SKImage.FromBitmap(resized ?? source);
        using var encoded = outImage.Encode(SKEncodedImageFormat.Png, 88);
        return encoded.ToArray();
    }
}
