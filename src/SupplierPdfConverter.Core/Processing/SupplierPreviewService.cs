using SkiaSharp;
using SupplierPdfConverter.Core;
using SupplierPdfConverter.Core.Diagnostics;

namespace SupplierPdfConverter.Core.Processing;

public sealed class SupplierPreviewService
{
    private readonly PdfLayoutDiagnosticService _diagnostics = new();
    private readonly RedactionPlanBuilder _planBuilder = new();
    private readonly LocalPdfRasterPipeline _raster = new();

    public PreparedSupplierPreview Prepare(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var report = _diagnostics.Analyze(sourcePath);
        Dictionary<int, PageRedactionPlan>? plans = null;
        try
        {
            plans = _planBuilder.Build(report).ToDictionary(plan => plan.PageNumber);
        }
        catch (InvalidDataException)
        {
            // The user may inspect a clearly marked review preview, but export remains disabled.
        }

        var placementsByPage = new Dictionary<int, IReadOnlyList<NoteFieldPlacement>>();
        var notesSafe = plans is not null;
        if (notesSafe)
        {
            try
            {
                foreach (var page in report.Pages)
                {
                    var fields = page.OrderLineCandidates
                        .Select(candidate => CreateNotePlacement(page.PageNumber, candidate, page.WidthPoints, page.HeightPoints))
                        .ToArray();
                    EnsureNoteFieldsDoNotOverlap(fields, page.WidthPoints, page.HeightPoints, page.PageNumber);
                    placementsByPage[page.PageNumber] = fields;
                }
            }
            catch (InvalidDataException)
            {
                notesSafe = false;
            }
        }

        var exportSafe = plans is not null && notesSafe;
        var pageGeometry = report.Pages
            .Select(page => new PageGeometryInput(page.WidthPoints, page.HeightPoints))
            .ToArray();
        var sourcePages = _raster.Render(sourcePath, pageGeometry);
        var previewPages = new List<PreviewPage>(sourcePages.Count);
        var temporaryDirectory = Path.Combine(Path.GetTempPath(), "SupplierPdfConverter", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);

        try
        {
            foreach (var sourcePage in sourcePages)
            {
                var pageNumber = previewPages.Count + 1;
                var masked = _raster.ApplyOpaqueMasks(
                    sourcePage,
                    plans is not null ? plans[pageNumber].OpaqueMasks : []);
                try
                {
                    if (!exportSafe)
                    {
                        DrawReviewWarning(masked);
                    }

                    var imagePath = Path.Combine(temporaryDirectory, $"page-{pageNumber}.png");
                    using (var image = SKImage.FromBitmap(masked))
                    using (var encoded = image.Encode(SKEncodedImageFormat.Png, 100))
                    using (var output = new FileStream(imagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        encoded.SaveTo(output);
                    }

                    var noteFields = exportSafe ? placementsByPage[pageNumber] : [];
                    previewPages.Add(new PreviewPage(pageNumber, masked.Width, masked.Height, imagePath, noteFields));
                }
                finally
                {
                    masked.Dispose();
                }
            }
        }
        catch
        {
            foreach (var preview in previewPages)
            {
                try { File.Delete(preview.ImagePath); } catch { }
            }
            try { Directory.Delete(temporaryDirectory, recursive: true); } catch { }
            throw;
        }
        finally
        {
            foreach (var page in sourcePages) page.Dispose();
        }

        return new PreparedSupplierPreview(previewPages, temporaryDirectory, report, exportSafe);
    }

    private static void DrawReviewWarning(SKBitmap image)
    {
        using var canvas = new SKCanvas(image);
        using var background = new SKPaint { Color = new SKColor(160, 20, 20, 230), IsAntialias = false };
        using var textPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
        using var font = new SKFont(typeface, Math.Max(30, image.Width / 48f));
        var bannerHeight = image.Height * 0.075f;
        canvas.DrawRect(new SKRect(0, 0, image.Width, bannerHeight), background);
        canvas.DrawText("REVIEW ONLY - REDACTION NOT VERIFIED - DO NOT SEND", image.Width * 0.02f,
            bannerHeight * 0.67f, SKTextAlign.Left, font, textPaint);
        canvas.Flush();
    }

    private static NoteFieldPlacement CreateNotePlacement(
        int pageNumber,
        OrderLineCandidate candidate,
        double pageWidthPoints,
        double pageHeightPoints)
    {
        var left = 450.0;
        var right = 590.0;
        var height = 40.0;
        var preferredCenter = candidate.AssociatedTableRowsBounds?.CenterY ?? candidate.AnchorRowBounds.CenterY;
        var centerY = Math.Clamp(
            preferredCenter,
            23.8 + height / 2 + 5,
            pageHeightPoints - height / 2 - 5);
        var bottom = centerY - height / 2;
        var top = centerY + height / 2;
        if (bottom < 23.8 || top > pageHeightPoints - 5)
        {
            throw new InvalidDataException($"A note field could not be placed safely on page {pageNumber}.");
        }

        return new NoteFieldPlacement(
            $"p{pageNumber}-l{candidate.CandidateIndex}",
            left / pageWidthPoints,
            (pageHeightPoints - top) / pageHeightPoints,
            (right - left) / pageWidthPoints,
            height / pageHeightPoints);
    }

    private static void EnsureNoteFieldsDoNotOverlap(
        IReadOnlyList<NoteFieldPlacement> fields,
        double pageWidthPoints,
        double pageHeightPoints,
        int pageNumber)
    {
        var vertical = fields
            .Select(field => (Top: field.Top * pageHeightPoints, Bottom: (field.Top + field.Height) * pageHeightPoints))
            .OrderBy(item => item.Top)
            .ToArray();
        for (var index = 1; index < vertical.Length; index++)
        {
            if (vertical[index].Top < vertical[index - 1].Bottom)
            {
                throw new InvalidDataException($"Detected note fields overlap on page {pageNumber}.");
            }
        }
    }
}

public sealed record PreparedSupplierPreview(
    IReadOnlyList<PreviewPage> Pages,
    string TemporaryDirectory,
    LayoutDiagnosticReport Layout,
    bool IsExportSafe);
