using System.Globalization;
using System.Text;
using SupplierPdfConverter.Core.Diagnostics;
using SupplierPdfConverter.Core.Layout;
using SupplierPdfConverter.Core.Processing;

internal static class SyntheticLayoutSelfTest
{
    private static readonly SharedDocumentLayoutProfile Profile = SharedDocumentLayoutProfile.Verified;

    public static int Run()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"PdfLayoutDiagnostics-selftest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var diagnostics = new PdfLayoutDiagnosticService();
            var baseline = Analyze("baseline", diagnostics, directory, scale: 1, shift: 0, swapHeaders: false);
            Require(baseline.Pages[0].TableHeaderSourcePage == 1, "baseline header recognition");
            Require(baseline.Pages[0].FinancialColumnReference is not null, "baseline price header recognition");
            Require(baseline.Pages[0].StructuralRows.Any(row => row.IsFooterBandCandidate) &&
                    baseline.Pages[0].UnexplainedRows.All(row =>
                        row.Bounds.Top > Profile.FooterTopBoundary(baseline.Pages[0].HeightPoints)),
                "single-page footer band classification");
            var onePageOrder = new RedactionPlanBuilder().BuildForUserReview(CreateSinglePageOrderWithFooterReport());
            Require(onePageOrder.IsFullyVerified && onePageOrder.Plans.Single().OpaqueMasks.Count == 2,
                "precise masks remain available with a single-page footer");
            var onePageLinePath = Path.Combine(directory, "one-page-final-line.pdf");
            WriteFixture(onePageLinePath, scale: 1, shift: 0, swapHeaders: false, pageCount: 1, includeLines: true);
            var onePageLines = diagnostics.Analyze(onePageLinePath);
            Require(onePageLines.Pages[0].OrderLineCandidates[^1].LowerBoundaryKind == "FooterBandBoundary" &&
                    onePageLines.Pages[0].OrderLineCandidates[^1].CandidateVerticalSlotBounds is not null,
                "single-page final line slot uses confirmed footer band");
            var fallbackPlan = new RedactionPlanBuilder().BuildForUserReview(baseline);
            Require(!fallbackPlan.IsFullyVerified && fallbackPlan.Plans[0].OpaqueMasks.Count == 2,
                "warning-mode broad masks");
            var fallbackMasks = fallbackPlan.Plans[0].OpaqueMasks;
            var recognizedHeaderTop = baseline.Pages[0].StructuralRows
                .Where(row => row.TableHeaderLabels.Count > 0)
                .Max(row => row.Bounds.Top);
            Require(fallbackMasks[0].Top > recognizedHeaderTop &&
                    fallbackMasks[0].Top <= recognizedHeaderTop + Profile.FinancialMaskPaddingPoints + 0.1,
                "fallback preserves document content above the table header");
            Require(fallbackMasks[1].Top >= baseline.Pages[0].HeightPoints * 0.50,
                "fallback extends its lower mask beyond the old 42-percent cutoff");

            var shifted = Analyze("shifted", diagnostics, directory, scale: 1, shift: -5, swapHeaders: false);
            Require(shifted.Pages[0].TableHeaderSourcePage == 1, "bounded header translation");

            var clipped = Analyze("clipped", diagnostics, directory, scale: 1, shift: 5, swapHeaders: false);
            Require(clipped.Pages[0].TableHeaderSourcePage is null, "page-edge header rejection");

            var scaled = Analyze("scaled", diagnostics, directory, scale: 1.02, shift: 0, swapHeaders: false);
            Require(scaled.Pages[0].TableHeaderSourcePage == 1, "bounded page/header scale");

            var ambiguous = Analyze("ambiguous", diagnostics, directory, scale: 1, shift: 0, swapHeaders: true);
            Require(ambiguous.Pages[0].TableHeaderSourcePage is null, "reordered header rejection");
            var fullPageFallback = new RedactionPlanBuilder().BuildForUserReview(ambiguous);
            Require(!fullPageFallback.IsFullyVerified &&
                    fullPageFallback.Plans[0].OpaqueMasks.Single() ==
                    new DiagnosticBounds(0, 0, ambiguous.Pages[0].WidthPoints, ambiguous.Pages[0].HeightPoints),
                "unsupported-layout full-page fallback");

            var continuationPath = Path.Combine(directory, "continuation.pdf");
            WriteFixture(continuationPath, scale: 1, shift: 0, swapHeaders: false, pageCount: 2, includeLines: true);
            var continuation = diagnostics.Analyze(continuationPath);
            Require(continuation.Pages[0].OrderLineCandidates.Count == 2, "date/quantity line anchors");
            Require(continuation.Pages[0].OrderLineCandidates.All(candidate =>
                candidate.AnchorEvidence.Contains("line-number") &&
                candidate.AnchorEvidence.Contains("delivery-date") &&
                candidate.AnchorEvidence.Contains("quantity")), "corroborating anchor evidence");
            Require(continuation.Pages[0].OrderLineCandidates[^1].LowerBoundaryKind == "FooterBandBoundary" &&
                    continuation.Pages[0].OrderLineCandidates[^1].CandidateVerticalSlotBounds is not null,
                "verified footer-band line slot");
            Require(continuation.Pages[1].TableHeaderSourcePage == 1, "continuation header inheritance");
            Require(continuation.CrossPageContinuationReviews.Any(review =>
                review.PreviousPageNumber == 1 && review.NextPageNumber == 2 && review.HasPossibleContinuationRows),
                "cross-page continuation candidate");

            Console.WriteLine("Synthetic layout checks passed: baseline, single-page footer and line-slot handling, bounded translation/scale, clipped/reordered header rejection, warning-mode masks, anchor evidence, and cross-page continuation.");
            return 0;
        }
        catch
        {
            Console.Error.WriteLine("Synthetic layout checks failed. No fixture text or parser details were written.");
            return 1;
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    private static LayoutDiagnosticReport Analyze(
        string name,
        PdfLayoutDiagnosticService diagnostics,
        string directory,
        double scale,
        double shift,
        bool swapHeaders)
    {
        var path = Path.Combine(directory, $"{name}.pdf");
        WriteFixture(path, scale, shift, swapHeaders, pageCount: 1, includeLines: false);
        return diagnostics.Analyze(path);
    }

    private static LayoutDiagnosticReport CreateSinglePageOrderWithFooterReport()
    {
        var width = Profile.PageWidthPoints;
        var height = Profile.PageHeightPoints;
        var pageBounds = new DiagnosticBounds(0, 0, width, height);
        var headerLabels = Profile.TableHeaderPositions.Keys.ToArray();
        var headerRowBounds = new DiagnosticBounds(52, 518.48, 592.54, 524.52);
        var priceBounds = new DiagnosticBounds(449.766907, 518.483488676, 490.064347, 524.519113676);
        var footerBounds = new DiagnosticBounds(117.2, 17.4, 478.2, 23.8);
        var pageNumberBounds = new DiagnosticBounds(580, 5.9, width, 12.2);
        var line = new OrderLineCandidate(
            1,
            new DiagnosticBounds(9.9, 500.7, 385.5, 507.4),
            8,
            new DiagnosticBounds(9.9, 425.5, 385.5, 507.4),
            "PreservedInstructionRow",
            new DiagnosticBounds(0, 387.2, 396.7, 507.4),
            [])
        {
            AnchorEvidence = ["line-number", "delivery-date", "quantity", "unit"]
        };
        var totals = Profile.RequiredFinancialSummaryLabels.Select(label =>
        {
            var expected = Profile.FinancialSummaryLabelPositions[label];
            return new RecognizedLabel(label, new DiagnosticBounds(expected.Left, 316.5, expected.Right, 322.6));
        }).ToArray();
        var footerInstructions = new[]
        {
            new RecognizedLabel("Bekræft venligst ordren på mail", new DiagnosticBounds(100, 381, 250, 387)),
            new RecognizedLabel("Fakturering bedes tilsendt", new DiagnosticBounds(100, 358, 230, 364))
        };
        var page = new PageLayoutDiagnostic(
            1,
            width,
            height,
            0,
            pageBounds,
            pageBounds,
            80,
            50,
            true,
            footerInstructions,
            1,
            [new FinancialHeaderBounds(priceBounds)],
            new FinancialColumnReference(priceBounds, 1, false),
            [line],
            totals,
            [])
        {
            StructuralRows =
            [
                new StructuralRowDiagnostic(
                    headerRowBounds,
                    ToRelative(headerRowBounds, width, height),
                    headerLabels.Length,
                    0,
                    false,
                    false,
                    false,
                    false,
                    false,
                    false,
                    false,
                    headerLabels,
                    [],
                    []),
                new StructuralRowDiagnostic(
                    footerBounds,
                    ToRelative(footerBounds, width, height),
                    17,
                    0,
                    false,
                    false,
                    false,
                    false,
                    false,
                    true,
                    false,
                    [],
                    [],
                    []),
                new StructuralRowDiagnostic(
                    pageNumberBounds,
                    ToRelative(pageNumberBounds, width, height),
                    1,
                    1,
                    false,
                    false,
                    false,
                    false,
                    false,
                    true,
                    true,
                    [],
                    [],
                    [])
            ],
            UnexplainedRows = [new UnexplainedStructuralRow(footerBounds, ToRelative(footerBounds, width, height), 17)],
            PageClassifications =
            [
                new PageClassificationCandidate("order-content", true, "Synthetic corroborating line anchors."),
                new PageClassificationCandidate("totals", true, "Synthetic complete totals group.")
            ]
        };

        return new LayoutDiagnosticReport(11, 1, 1, [page], []);
    }

    private static RelativeDiagnosticBounds ToRelative(DiagnosticBounds bounds, double width, double height) =>
        new(bounds.Left / width, bounds.Bottom / height, bounds.Right / width, bounds.Top / height);

    private static void WriteFixture(
        string path,
        double scale,
        double shift,
        bool swapHeaders,
        int pageCount,
        bool includeLines)
    {
        var pages = new List<string>();
        for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            pages.Add(CreatePageContent(pageIndex, scale, shift, swapHeaders, includeLines));
        }

        WritePdf(path, pages, Profile.PageWidthPoints * scale, Profile.PageHeightPoints * scale);
    }

    private static string CreatePageContent(int pageIndex, double scale, double shift, bool swapHeaders, bool includeLines)
    {
        var content = new StringBuilder();
        void AddText(string text, double x, double y)
        {
            var encoded = Encoding.Latin1.GetBytes(text);
            var hex = Convert.ToHexString(encoded);
            content.Append("BT /F1 8 Tf 1 0 0 1 ")
                .Append(F(x)).Append(' ').Append(F(y)).Append(" Tm <")
                .Append(hex).Append("> Tj ET\n");
        }

        if (pageIndex == 0)
        {
            var headerLabels = new[] { "Varenummer", "Beskrivelse", "Levering", "Antal", "Enhed", "Enhedspris", "Beløb" };
            var headerPositions = headerLabels.Select(label => Profile.TableHeaderPositions[label]).ToArray();
            if (swapHeaders)
            {
                (headerPositions[3], headerPositions[4]) = (headerPositions[4], headerPositions[3]);
            }

            for (var index = 0; index < headerLabels.Length; index++)
            {
                var position = headerPositions[index];
                var x = position.Left * scale + shift;
                var y = (position.Bottom - 2) * scale;
                AddText(headerLabels[index], x, y);
            }
        }

        if (includeLines)
        {
            if (pageIndex == 0)
            {
                AddLine(1, 480);
                AddText("Synthetic detail", 130, 458);
                AddLine(2, 420);
                AddText("Synthetic trailing detail", 130, 396);
            }
            else
            {
                AddText("Synthetic continuation", 130, 790);
                AddLine(3, 750);
            }
        }

        AddText("Synthetic company footer", 140, 17);
        AddText((pageIndex + 1).ToString(CultureInfo.InvariantCulture), 580, 4);
        return content.ToString();

        void AddLine(int number, double baseline)
        {
            AddText(number.ToString(CultureInfo.InvariantCulture), 38, baseline);
            AddText("Synthetic item", 130, baseline);
            AddText("01.02.2027", 286, baseline);
            AddText("2", 350, baseline);
            AddText("stk", 382, baseline);
        }
    }

    private static void WritePdf(string path, IReadOnlyList<string> pageContents, double width, double height)
    {
        var objects = new List<string>();
        var fontObjectId = 3 + pageContents.Count * 2;
        var pageIds = Enumerable.Range(0, pageContents.Count).Select(index => 3 + index * 2).ToArray();
        objects.Add("<< /Type /Catalog /Pages 2 0 R >>");
        objects.Add($"<< /Type /Pages /Kids [{string.Join(" ", pageIds.Select(id => $"{id} 0 R"))}] /Count {pageContents.Count} >>");

        for (var index = 0; index < pageContents.Count; index++)
        {
            var pageId = pageIds[index];
            var contentId = pageId + 1;
            objects.Add(string.Format(CultureInfo.InvariantCulture,
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0} {1}] /CropBox [0 0 {0} {1}] /Resources << /Font << /F1 {2} 0 R >> >> /Contents {3} 0 R >>",
                F(width), F(height), fontObjectId, contentId));
            var bytes = Encoding.ASCII.GetBytes(pageContents[index]);
            objects.Add($"<< /Length {bytes.Length} >>\nstream\n{pageContents[index]}endstream");
        }

        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        using var output = new MemoryStream();
        WriteAscii(output, "%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        for (var index = 0; index < objects.Count; index++)
        {
            offsets.Add(checked((int)output.Position));
            WriteAscii(output, $"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }

        var xref = checked((int)output.Position);
        WriteAscii(output, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        for (var index = 1; index < offsets.Count; index++)
        {
            WriteAscii(output, $"{offsets[index]:D10} 00000 n \n");
        }

        WriteAscii(output, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        File.WriteAllBytes(path, output.ToArray());
    }

    private static void WriteAscii(Stream stream, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static string F(double value) => value.ToString("0.0000", CultureInfo.InvariantCulture);

    private static void Require(bool condition, string check)
    {
        if (!condition)
        {
            throw new InvalidDataException($"Synthetic layout check failed: {check}.");
        }
    }
}
