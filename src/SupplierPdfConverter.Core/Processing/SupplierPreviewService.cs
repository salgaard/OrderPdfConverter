using SkiaSharp;
using SupplierPdfConverter.Core;
using SupplierPdfConverter.Core.Diagnostics;
using SupplierPdfConverter.Core.Layout;

namespace SupplierPdfConverter.Core.Processing;

public sealed class SupplierPreviewService
{
    private static readonly SharedDocumentLayoutProfile Profile = SharedDocumentLayoutProfile.Verified;
    private readonly PdfLayoutDiagnosticService _diagnostics = new();
    private readonly RedactionPlanBuilder _planBuilder = new();
    private readonly LocalPdfRasterPipeline _raster = new();

    public PreparedSupplierPreview Prepare(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var report = _diagnostics.Analyze(sourcePath);
        var planReview = _planBuilder.BuildForUserReview(report);
        var plans = planReview.Plans.ToDictionary(plan => plan.PageNumber);

        var placementsByPage = new Dictionary<int, IReadOnlyList<NoteFieldPlacement>>();
        var notesSafe = true;
        try
        {
            foreach (var page in report.Pages)
            {
                var fields = page.OrderLineCandidates
                    .Select(candidate => CreateNotePlacement(page, candidate))
                    .ToArray();
                EnsureNoteFieldsDoNotOverlap(fields, page.WidthPoints, page.HeightPoints, page.PageNumber);
                EnsureNoteFieldsAvoidBottomMask(fields, page.HeightPoints, plans[page.PageNumber], page.PageNumber);
                placementsByPage[page.PageNumber] = fields;
            }
        }
        catch (InvalidDataException)
        {
            notesSafe = false;
            placementsByPage.Clear();
        }

        var canPlaceNotes = notesSafe && report.Pages.Any(page => page.OrderLineCandidates.Count > 0);
        var exportSafe = planReview.IsFullyVerified && canPlaceNotes;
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
                    plans[pageNumber].OpaqueMasks);
                try
                {
                    var imagePath = Path.Combine(temporaryDirectory, $"page-{pageNumber}.png");
                    using (var image = SKImage.FromBitmap(masked))
                    using (var encoded = image.Encode(SKEncodedImageFormat.Png, 100))
                    using (var output = new FileStream(imagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        encoded.SaveTo(output);
                    }

                    var noteFields = canPlaceNotes ? placementsByPage[pageNumber] : [];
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

        return new PreparedSupplierPreview(previewPages, temporaryDirectory, report, exportSafe, canPlaceNotes);
    }

    private static NoteFieldPlacement CreateNotePlacement(PageLayoutDiagnostic page, OrderLineCandidate candidate)
    {
        var pageNumber = page.PageNumber;
        var slot = candidate.CandidateVerticalSlotBounds
            ?? throw new InvalidDataException($"A verified note slot is unavailable on page {pageNumber}.");
        var priceHeader = page.FinancialColumnReference?.HeaderLabelBounds
            ?? throw new InvalidDataException($"The financial column is not verified on page {pageNumber}.");
        var pageWidthPoints = page.WidthPoints;
        var pageHeightPoints = page.HeightPoints;
        var left = priceHeader.Left;
        var right = pageWidthPoints - 6;
        var height = Math.Min(40, slot.Height - 8);
        if (height < 18 || right - left < 40)
        {
            throw new InvalidDataException($"The verified note slot is too small on page {pageNumber}.");
        }

        var preferredCenter = candidate.AssociatedTableRowsBounds?.CenterY ?? candidate.AnchorRowBounds.CenterY;
        var centerY = Math.Clamp(
            preferredCenter,
            slot.Bottom + height / 2 + 3,
            slot.Top - height / 2 - 3);
        var bottom = centerY - height / 2;
        var top = centerY + height / 2;
        if (bottom < slot.Bottom || top > slot.Top || bottom < Profile.FooterTopBoundary(pageHeightPoints))
        {
            throw new InvalidDataException($"A note field could not be placed safely on page {pageNumber}.");
        }

        return new NoteFieldPlacement(
            $"p{pageNumber}-l{candidate.CandidateIndex}",
            left / pageWidthPoints,
            (pageHeightPoints - top) / pageHeightPoints,
            (right - left) / pageWidthPoints,
            height / pageHeightPoints,
            candidate.PrefilledNoteText);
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

    private static void EnsureNoteFieldsAvoidBottomMask(
        IReadOnlyList<NoteFieldPlacement> fields,
        double pageHeightPoints,
        PageRedactionPlan plan,
        int pageNumber)
    {
        if (fields.Count == 0 || plan.OpaqueMasks.Count == 0)
        {
            return;
        }

        var bottomMask = plan.OpaqueMasks.FirstOrDefault(mask =>
            mask.Left <= 0.5 && mask.Right >= plan.OpaqueMasks.Max(candidate => candidate.Right) - 0.5 &&
            mask.Bottom <= 0.5 && mask.Top < pageHeightPoints - 0.5);
        if (bottomMask is null)
        {
            return;
        }

        foreach (var field in fields)
        {
            var fieldBottom = pageHeightPoints * (1 - field.Top - field.Height);
            var fieldTop = pageHeightPoints * (1 - field.Top);
            if (fieldBottom < bottomMask.Top && bottomMask.Bottom < fieldTop)
            {
                throw new InvalidDataException($"A note field overlaps the lower redaction area on page {pageNumber}.");
            }
        }
    }
}

public sealed record PreparedSupplierPreview(
    IReadOnlyList<PreviewPage> Pages,
    string TemporaryDirectory,
    LayoutDiagnosticReport Layout,
    bool IsExportSafe,
    bool CanPlaceNotes);
