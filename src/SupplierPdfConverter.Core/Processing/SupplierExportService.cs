using SkiaSharp;
using SupplierPdfConverter.Core;
using SupplierPdfConverter.Core.Diagnostics;

namespace SupplierPdfConverter.Core.Processing;

public sealed class SupplierExportService
{
    private readonly PdfLayoutDiagnosticService _diagnostics = new();
    private readonly RedactionPlanBuilder _planBuilder = new();
    private readonly LocalPdfRasterPipeline _raster = new();

    public bool Export(
        string sourcePath,
        string destinationPath,
        IReadOnlyList<SupplierNoteInput> notes,
        bool hasReviewWarning = false,
        bool canPlaceNotes = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(notes);

        var sourceFullPath = Path.GetFullPath(sourcePath);
        var destination = Path.GetFullPath(destinationPath);
        if (string.Equals(sourceFullPath, destination, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The output path must not replace the source PDF.");
        }

        if (!string.Equals(Path.GetExtension(destination), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The output file must use the .pdf extension.");
        }

        var report = _diagnostics.Analyze(sourceFullPath);
        var planReview = _planBuilder.BuildForUserReview(report);
        var plans = planReview.Plans.ToDictionary(plan => plan.PageNumber);
        var geometry = report.Pages.Select(page => new PageGeometryInput(page.WidthPoints, page.HeightPoints)).ToArray();
        var sourcePages = _raster.Render(sourceFullPath, geometry);
        var processedImages = new List<SKBitmap>(sourcePages.Count);
        var temporaryOutput = Path.Combine(Path.GetDirectoryName(destination)!, $".{Guid.NewGuid():N}.supplier.tmp.pdf");
        var exportHasWarning = !planReview.IsFullyVerified || hasReviewWarning || (notes.Count > 0 && !canPlaceNotes);

        try
        {
            for (var index = 0; index < sourcePages.Count; index++)
            {
                var pageNumber = index + 1;
                var bitmap = _raster.ApplyOpaqueMasks(sourcePages[index], plans[pageNumber].OpaqueMasks);
                try
                {
                    if (canPlaceNotes)
                    {
                        if (DrawNotes(bitmap, notes.Where(note => note.PageNumber == pageNumber)))
                        {
                            exportHasWarning = true;
                        }
                    }
                    processedImages.Add(bitmap);
                }
                catch
                {
                    bitmap.Dispose();
                    throw;
                }
            }

            _raster.WriteImageOnlyPdf(temporaryOutput, sourcePages, processedImages);
            File.Move(temporaryOutput, destination, overwrite: true);
            return exportHasWarning;
        }
        finally
        {
            foreach (var image in processedImages) image.Dispose();
            foreach (var page in sourcePages) page.Dispose();
            try { File.Delete(temporaryOutput); } catch { }
        }
    }

    private static bool DrawNotes(SKBitmap bitmap, IEnumerable<SupplierNoteInput> notes)
    {
        var hadOverflow = false;
        using var canvas = new SKCanvas(bitmap);
        using var typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal);
        var fontSize = 8.5f * LocalPdfRasterPipeline.DefaultDpi / 72f;
        using var font = new SKFont(typeface, fontSize);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };

        foreach (var note in notes.Where(note => !string.IsNullOrWhiteSpace(note.Text)))
        {
            var left = (float)(note.Placement.Left * bitmap.Width);
            var top = (float)(note.Placement.Top * bitmap.Height);
            var width = (float)(note.Placement.Width * bitmap.Width);
            var height = (float)(note.Placement.Height * bitmap.Height);
            var padding = 6f * LocalPdfRasterPipeline.DefaultDpi / 72f;
            var maxWidth = width - padding * 2;
            var lineHeight = fontSize * 1.22f;
            var lines = Wrap(note.Text, font, paint, maxWidth);
            if (lines.Count * lineHeight > height - padding)
            {
                hadOverflow = true;
                continue;
            }

            var baseline = top + padding + fontSize;
            foreach (var line in lines)
            {
                canvas.DrawText(line, left + padding, baseline, SKTextAlign.Left, font, paint);
                baseline += lineHeight;
            }
        }

        canvas.Flush();
        return hadOverflow;
    }

    private static List<string> Wrap(string text, SKFont font, SKPaint paint, float maxWidth)
    {
        var result = new List<string>();
        foreach (var paragraph in text.Replace("\r", string.Empty).Split('\n'))
        {
            if (paragraph.Length == 0)
            {
                result.Add(string.Empty);
                continue;
            }

            var line = string.Empty;
            foreach (var word in paragraph.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var proposal = line.Length == 0 ? word : $"{line} {word}";
                if (font.MeasureText(proposal, paint) <= maxWidth)
                {
                    line = proposal;
                    continue;
                }

                if (line.Length > 0)
                {
                    result.Add(line);
                    line = string.Empty;
                }

                foreach (var character in word)
                {
                    var extended = line + character;
                    if (line.Length > 0 && font.MeasureText(extended, paint) > maxWidth)
                    {
                        result.Add(line);
                        line = character.ToString();
                    }
                    else
                    {
                        line = extended;
                    }
                }
            }

            if (line.Length > 0) result.Add(line);
        }

        return result;
    }
}

public sealed record SupplierNoteInput(int PageNumber, NoteFieldPlacement Placement, string Text);
