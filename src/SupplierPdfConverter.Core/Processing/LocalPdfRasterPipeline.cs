using PDFtoImage;
using SkiaSharp;
using UglyToad.PdfPig;
using SupplierPdfConverter.Core.Diagnostics;

namespace SupplierPdfConverter.Core.Processing;

/// <summary>
/// Local-only PDF raster operations. Callers must supply verified masks; this class does not
/// infer redaction areas or copy any source PDF objects into the output.
/// </summary>
public sealed class LocalPdfRasterPipeline
{
    public const int DefaultDpi = 450;

    public IReadOnlyList<RasterizedPage> Render(string sourcePath, IReadOnlyList<PageGeometryInput> pageGeometry, int dpi = DefaultDpi)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentNullException.ThrowIfNull(pageGeometry);
        if (dpi < 150 || dpi > 600)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "Rendering DPI must be between 150 and 600.");
        }
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("PDF rendering is supported by this Windows application only.");
        }

        using var stream = File.OpenRead(sourcePath);
        var rendered = Conversion.ToImages(
            stream,
            leaveOpen: true,
            password: null,
            options: new RenderOptions { Dpi = dpi, BackgroundColor = SKColors.White }).ToArray();

        if (rendered.Length != pageGeometry.Count || rendered.Length == 0)
        {
            foreach (var bitmap in rendered) bitmap.Dispose();
            throw new InvalidDataException("Rendered page count did not match the verified page geometry.");
        }

        var pages = new List<RasterizedPage>(rendered.Length);
        for (var index = 0; index < rendered.Length; index++)
        {
            var geometry = pageGeometry[index];
            if (geometry.WidthPoints <= 0 || geometry.HeightPoints <= 0 ||
                Math.Abs(rendered[index].Width / (double)rendered[index].Height - geometry.WidthPoints / geometry.HeightPoints) > 0.002)
            {
                foreach (var bitmap in rendered) bitmap.Dispose();
                throw new InvalidDataException($"Rendered page {index + 1} dimensions did not match the verified page geometry.");
            }

            pages.Add(new RasterizedPage(rendered[index], geometry.WidthPoints, geometry.HeightPoints));
        }

        return pages;
    }

    public SKBitmap ApplyOpaqueMasks(RasterizedPage page, IReadOnlyList<DiagnosticBounds> masks)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(masks);

        var output = new SKBitmap(page.Image.Info);
        using var canvas = new SKCanvas(output);
        canvas.DrawBitmap(page.Image, new SKPoint(0, 0), SKSamplingOptions.Default, null);
        using var paint = new SKPaint { Color = SKColors.White, BlendMode = SKBlendMode.Src, IsAntialias = false };

        var scaleX = page.Image.Width / page.WidthPoints;
        var scaleY = page.Image.Height / page.HeightPoints;
        foreach (var mask in masks)
        {
            if (mask.Left < 0 || mask.Bottom < 0 || mask.Right > page.WidthPoints || mask.Top > page.HeightPoints ||
                mask.Right <= mask.Left || mask.Top <= mask.Bottom)
            {
                output.Dispose();
                throw new ArgumentOutOfRangeException(nameof(masks), "A redaction mask was outside the verified page bounds.");
            }

            var rect = new SKRect(
                (float)(mask.Left * scaleX),
                (float)((page.HeightPoints - mask.Top) * scaleY),
                (float)(mask.Right * scaleX),
                (float)((page.HeightPoints - mask.Bottom) * scaleY));
            canvas.DrawRect(rect, paint);
        }

        canvas.Flush();
        return output;
    }

    public void WriteImageOnlyPdf(
        string outputPath,
        IReadOnlyList<RasterizedPage> pages,
        IReadOnlyList<SKBitmap> processedImages,
        int dpi = DefaultDpi)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(processedImages);
        if (pages.Count == 0 || pages.Count != processedImages.Count)
        {
            throw new ArgumentException("Each page must have exactly one processed image.");
        }

        using var stream = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var document = SKDocument.CreatePdf(stream, dpi);
        for (var index = 0; index < pages.Count; index++)
        {
            var page = pages[index];
            var image = processedImages[index];
            if (image.Width != page.Image.Width || image.Height != page.Image.Height)
            {
                throw new InvalidDataException($"Processed page {index + 1} dimensions changed unexpectedly.");
            }

            var canvas = document.BeginPage((float)page.WidthPoints, (float)page.HeightPoints);
            canvas.DrawBitmap(image, new SKRect(0, 0, (float)page.WidthPoints, (float)page.HeightPoints), SKSamplingOptions.Default, null);
            document.EndPage();
        }

        document.Close();
        document.Dispose();
        stream.Dispose();

        using var verification = PdfDocument.Open(outputPath);
        if (verification.NumberOfPages != pages.Count || verification.GetPages().Any(page => page.Letters.Count != 0))
        {
            throw new InvalidDataException("The flattened PDF failed page-count or text-layer verification.");
        }

        var verifiedPages = verification.GetPages().ToArray();
        for (var index = 0; index < verifiedPages.Length; index++)
        {
            if (Math.Abs(verifiedPages[index].Width - pages[index].WidthPoints) > 0.5 ||
                Math.Abs(verifiedPages[index].Height - pages[index].HeightPoints) > 0.5)
            {
                throw new InvalidDataException($"Flattened page {index + 1} dimensions failed verification.");
            }
        }
    }
}

public sealed record PageGeometryInput(double WidthPoints, double HeightPoints);
