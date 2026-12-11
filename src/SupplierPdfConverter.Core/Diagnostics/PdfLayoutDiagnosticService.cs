using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using SupplierPdfConverter.Core.Layout;

namespace SupplierPdfConverter.Core.Diagnostics;

/// <summary>
/// Extracts layout-only facts from a local PDF. Source words are inspected in memory and are
/// never placed in the returned report, console output, or log messages.
/// </summary>
public sealed class PdfLayoutDiagnosticService
{
    private static readonly SharedDocumentLayoutProfile Profile = SharedDocumentLayoutProfile.Verified;

    private static readonly Regex DatePattern = new(
        @"^\d{1,2}[./-]\d{1,2}[./-]\d{2,4}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex NumericCellPattern = new(
        @"^-?\d+(?:[.,]\d+)*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public LayoutDiagnosticReport Analyze(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        using var document = PdfDocument.Open(sourcePath);
        var pages = new List<PageLayoutDiagnostic>();
        var bottomRowSnapshots = new List<BottomRowSnapshot>();
        TableColumnTemplate? reusableTemplate = null;
        FinancialColumnAnchorTemplate? reusableFinancialAnchor = null;

        foreach (var page in document.GetPages())
        {
            var mediaBox = ToBounds(page.MediaBox.Bounds);
            var cropBox = ToBounds(page.CropBox.Bounds);
            var rotation = page.Rotation.Value;
            var hasSelectableText = page.Letters.Count > 0;
            var words = hasSelectableText
                ? page.GetWords().Select(ToWordInfo).ToArray()
                : [];

            var geometryMatchesProfile = Profile.MatchesPageGeometry(
                page.Width, page.Height, rotation, mediaBox, cropBox);
            var labels = rotation == 0 ? FindLabels(words) : [];
            var rows = rotation == 0 ? GroupRows(words) : [];
            if (rotation == 0)
            {
                bottomRowSnapshots.AddRange(rows
                    .Where(row => row.Baseline <= page.Height * 0.15)
                    .Select(row => new BottomRowSnapshot(
                        page.Number,
                        RowSignature(row, page.Width, Profile.FooterTopBoundary(page.Height)),
                        GetTableRowBounds(row, 0, page.Width) ?? Hull(row.Words.Select(word => word.Bounds).ToArray()))));
            }
            var headerRows = rotation == 0 ? FindHeaderRows(rows) : [];
            var currentTemplate = geometryMatchesProfile ? headerRows
                .Select(row => TryCreateTemplate(row, page, cropBox, mediaBox, rotation))
                .FirstOrDefault(template => template is not null) : null;
            var tableHeaderPositionMismatch = headerRows.Count > 0 && currentTemplate is null;

            if (currentTemplate is not null)
            {
                reusableTemplate = currentTemplate;
            }

            var inheritedTemplate = currentTemplate is null && !tableHeaderPositionMismatch && reusableTemplate is not null &&
                                    reusableTemplate.Matches(page, cropBox, mediaBox, rotation)
                ? reusableTemplate
                : null;
            var activeTemplate = currentTemplate ?? inheritedTemplate;

            var detectedFinancialHeaders = rotation == 0 ? FindFinancialHeaderBounds(rows) : [];
            var financialHeaders = geometryMatchesProfile && activeTemplate is not null
                ? detectedFinancialHeaders.Where(header =>
                    Math.Abs(header.HeaderLabelBounds.CenterY - activeTemplate.HeaderBaseline) <= 2.5).ToArray()
                : [];
            var financialHeaderPositionMismatch = detectedFinancialHeaders.Count > financialHeaders.Length;
            FinancialColumnReference? financialColumnReference = null;
            if (financialHeaders.Length > 0)
            {
                var headerBounds = financialHeaders[0].HeaderLabelBounds;
                reusableFinancialAnchor = new FinancialColumnAnchorTemplate(
                    headerBounds,
                    page.Number,
                    new PageGeometry(page.Width, page.Height, rotation, cropBox, mediaBox));
                financialColumnReference = new FinancialColumnReference(headerBounds, page.Number, IsInherited: false);
            }
            else if (geometryMatchesProfile && !financialHeaderPositionMismatch && reusableFinancialAnchor is not null &&
                     reusableFinancialAnchor.Geometry.Matches(page, cropBox, mediaBox, rotation))
            {
                financialColumnReference = new FinancialColumnReference(
                    reusableFinancialAnchor.HeaderLabelBounds,
                    reusableFinancialAnchor.SourcePageNumber,
                    IsInherited: true);
            }

            IReadOnlyList<DiagnosticBounds> ambiguousAnchorRows = [];
            var lineCandidates = activeTemplate is null || rotation != 0 || !geometryMatchesProfile
                ? []
                : FindLineCandidates(rows, activeTemplate, currentTemplate is not null, out ambiguousAnchorRows);
            var leadingRows = activeTemplate is null || lineCandidates.Count == 0 || rotation != 0
                ? []
                : FindLeadingTableRows(rows, activeTemplate, lineCandidates[0].AnchorRowBounds.Top,
                    currentTemplate is not null ? activeTemplate.HeaderBaseline : null);

            var totalsLabels = rotation == 0
                ? labels.Where(label => Profile.FinancialSummaryLabels.Contains(label.Label)).ToArray()
                : [];

            var warnings = new List<string>();
            if (ambiguousAnchorRows.Count > 0)
            {
                warnings.Add("One or more possible order-line rows have conflicting anchor cells.");
            }
            if (!hasSelectableText)
            {
                warnings.Add("No selectable text was found. OCR is not used.");
            }

            if (rotation != 0)
            {
                warnings.Add("Page rotation is non-zero. Text-coordinate candidates were skipped.");
            }
            else if (activeTemplate is null)
            {
                warnings.Add("The expected table header was not recognized on this page or an earlier compatible page.");
            }

            if (!geometryMatchesProfile)
            {
                warnings.Add("Page geometry differs from the verified shared profile; no line-position inference was made.");
            }

            if (tableHeaderPositionMismatch)
            {
                warnings.Add("Table header positions differ from the verified shared profile.");
            }

            if (financialHeaderPositionMismatch)
            {
                warnings.Add("Financial header positions differ from the verified shared profile.");
            }

            if (financialColumnReference is null)
            {
                warnings.Add("Both financial column headers were not recognized together on one row.");
            }

            if (totalsLabels.Any(label => !Profile.MatchesFinancialSummaryLabel(label.Label, label.Bounds)))
            {
                warnings.Add("Financial summary label positions differ from the verified shared profile.");
            }

            if (page.Number == document.NumberOfPages && !HasRecognizedFinancialSummaryRow(rows))
            {
                warnings.Add("No financial summary row was recognized on the final page.");
            }

            if (lineCandidates.Count > 0 &&
                lineCandidates[^1].LowerBoundaryKind == "NoLowerBoundaryDetected")
            {
                warnings.Add("The final line candidate has no verified lower boundary. It may continue on another page or be followed by non-line content; do not use it as a note or export bound.");
            }

            pages.Add(new PageLayoutDiagnostic(
                page.Number,
                page.Width,
                page.Height,
                rotation,
                mediaBox,
                cropBox,
                page.Letters.Count,
                words.Length,
                hasSelectableText,
                labels,
                activeTemplate?.SourcePageNumber,
                financialHeaders,
                financialColumnReference,
                lineCandidates,
                totalsLabels,
                warnings)
            {
                LeadingTableRowsBeforeFirstLine = leadingRows,
                StructuralRows = rows.Select(row => CreateStructuralRow(row, page.Width, page.Height, activeTemplate))
                    .ToArray(),
                AmbiguousLineAnchorRows = ambiguousAnchorRows,
                RelativeRecognizedLabels = labels.Select(label => new RelativeLabelCandidate(
                    label.Label,
                    label.Bounds,
                    ToRelativeBounds(label.Bounds, page.Width, page.Height))).ToArray(),
                UnanchoredTextRows = lineCandidates.Count == 0
                    ? rows.Select(row => new UnanchoredTextRowDiagnostic(
                        Hull(row.Words.Select(word => word.Bounds).ToArray()),
                        row.Words.Count))
                        .ToArray()
                    : []
            });
        }

        var repeatedBottomRows = bottomRowSnapshots
            .GroupBy(snapshot => snapshot.Signature, StringComparer.Ordinal)
            .Where(group => group.Key.Length > 0 && group.Select(snapshot => snapshot.PageNumber).Distinct().Count() >= 2)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

        var pagesWithFooterCandidates = pages.Select(page =>
        {
            var repeatedCandidates = repeatedBottomRows.Values
                .Where(group => group.Any(snapshot => snapshot.PageNumber == page.PageNumber))
                .SelectMany(group => group.Where(snapshot => snapshot.PageNumber == page.PageNumber))
                .Select(snapshot => new RepeatedBottomRowCandidate(
                    snapshot.Bounds,
                    repeatedBottomRows[snapshot.Signature].Select(item => item.PageNumber).Distinct().Count()))
                .ToArray();
            var footerOnlyCandidate = page.OrderLineCandidates.Count == 0 &&
                page.UnanchoredTextRows.Count > 0 &&
                page.UnanchoredTextRows.All(row => row.Bounds.Top <= Profile.FooterTopBoundary(page.HeightPoints) + 0.5) &&
                repeatedCandidates.Any(candidate => candidate.MatchingPageCount == pages.Count &&
                    page.UnanchoredTextRows.Any(row => BoundsMatch(row.Bounds, candidate.Bounds)));
            var footerBoundedPage = TryBoundFinalLineAtFooterBand(page);

            return footerBoundedPage with
            {
                RepeatedBottomRowCandidates = repeatedCandidates,
                IsFooterOnlyPageCandidate = footerOnlyCandidate,
                PageClassifications = ClassifyPage(footerBoundedPage, footerOnlyCandidate),
                UnexplainedRows = FindUnexplainedRows(footerBoundedPage, repeatedCandidates, footerOnlyCandidate)
            };
        }).ToArray();

        var continuationReviews = new List<CrossPageContinuationReview>();
        for (var index = 0; index < pagesWithFooterCandidates.Length - 1; index++)
        {
            var page = pagesWithFooterCandidates[index];
            var nextPage = pagesWithFooterCandidates[index + 1];
            var finalCandidate = page.OrderLineCandidates.LastOrDefault();
            if (finalCandidate is null || finalCandidate.LowerBoundaryKind is not
                ("NoLowerBoundaryDetected" or "FooterBandBoundary"))
            {
                continue;
            }

            continuationReviews.Add(new CrossPageContinuationReview(
                page.PageNumber,
                finalCandidate.CandidateIndex,
                finalCandidate.UnassignedTrailingTableRows,
                nextPage.PageNumber,
                nextPage.LeadingTableRowsBeforeFirstLine,
                HasPossibleContinuationRows: nextPage.LeadingTableRowsBeforeFirstLine.Count > 0));
        }

        return new LayoutDiagnosticReport(
            SchemaVersion: 11,
            PageCount: pagesWithFooterCandidates.Length,
            PagesWithSelectableText: pagesWithFooterCandidates.Count(page => page.HasSelectableText),
            Pages: pagesWithFooterCandidates,
            CrossPageContinuationReviews: continuationReviews);
    }

    private static PageLayoutDiagnostic TryBoundFinalLineAtFooterBand(PageLayoutDiagnostic page)
    {
        var finalLine = page.OrderLineCandidates.LastOrDefault();
        var footerTop = Profile.FooterTopBoundary(page.HeightPoints);
        if (finalLine is null || finalLine.LowerBoundaryKind != "NoLowerBoundaryDetected" ||
            finalLine.AnchorRowBounds.Top <= footerTop ||
            !page.StructuralRows.Any(row => row.IsFooterBandCandidate && !row.IsPageNumberCandidate))
        {
            return page;
        }

        var trailingBodyRows = finalLine.UnassignedTrailingTableRows
            .Where(bounds => bounds.Top > footerTop && bounds.Bottom > footerTop)
            .ToArray();
        var groupBounds = finalLine.AssociatedTableRowsBounds;
        if (groupBounds is null)
        {
            return page;
        }

        var boundedLine = finalLine with
        {
            LowerBoundaryKind = "FooterBandBoundary",
            CandidateVerticalSlotBounds = new DiagnosticBounds(
                0,
                footerTop,
                page.WidthPoints,
                finalLine.AnchorRowBounds.Top),
            AssociatedTableRowsBounds = trailingBodyRows.Length == 0
                ? groupBounds
                : Hull(groupBounds, Hull(trailingBodyRows)),
            UnassignedTrailingTableRows = []
        };
        var lines = page.OrderLineCandidates.Take(page.OrderLineCandidates.Count - 1)
            .Append(boundedLine)
            .ToArray();
        var warnings = page.Warnings
            .Where(warning => !warning.StartsWith("The final line candidate has no verified lower boundary.", StringComparison.Ordinal))
            .ToArray();
        return page with { OrderLineCandidates = lines, Warnings = warnings };
    }

    private static IReadOnlyList<DiagnosticBounds> FindLeadingTableRows(
        IReadOnlyList<WordRow> rows,
        TableColumnTemplate template,
        double firstAnchorTop,
        double? headerBaseline)
    {
        return rows
            .Where(row => row.Baseline > firstAnchorTop &&
                          (headerBaseline is null || row.Baseline < headerBaseline.Value))
            .Select(row => GetTableRowBounds(row, template.TableLeft, template.TableRight))
            .Where(bounds => bounds is not null)
            .Select(bounds => bounds!)
            .ToArray();
    }

    private static string RowSignature(WordRow row, double pageWidth, double footerTop) => string.Join(" ", row.Words
        .OrderBy(word => word.Bounds.Left)
        .Select(word => word.Bounds.CenterX >= pageWidth * 0.8 && row.Baseline <= footerTop &&
                        NumericCellPattern.IsMatch(word.Normalized)
            ? "<page-number>"
            : word.Normalized)
        .Where(value => value.Length > 0));

    private static StructuralRowDiagnostic CreateStructuralRow(
        WordRow row,
        double pageWidth,
        double pageHeight,
        TableColumnTemplate? template)
    {
        var bounds = Hull(row.Words.Select(word => word.Bounds).ToArray());
        var normalizedWords = row.Words.Select(word => word.Normalized).ToArray();
        var tableHeaders = Profile.TableHeaderPositions
            .Where(pair => normalizedWords.Contains(NormalizeForMatch(pair.Key), StringComparer.OrdinalIgnoreCase))
            .Select(pair => pair.Key)
            .ToArray();
        var fixedLabels = row.Words
            .Where(word => Profile.FixedLabelAliases.ContainsKey(word.Normalized))
            .Select(word => Profile.FixedLabelAliases[word.Normalized])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var hasDateCandidate = row.Words.Any(word => DatePattern.IsMatch(word.Normalized));
        var numericCandidates = row.Words.Where(word => NumericCellPattern.IsMatch(word.Normalized)).ToArray();
        var quantityCandidates = template is null
            ? []
            : numericCandidates.Where(word => template.QuantityBand.Contains(word.Bounds.CenterX)).ToArray();
        var dateCandidates = template is null
            ? []
            : row.Words.Where(word => template.DeliveryBand.Contains(word.Bounds.CenterX) &&
                                      DatePattern.IsMatch(word.Normalized)).ToArray();
        var unitCenter = template?.UnitCenter ?? Profile.TableHeaderPositions["Enhed"].CenterX;
        var unitCandidates = row.Words.Count(word =>
            (template?.UnitBand.Contains(word.Bounds.CenterX) ?? Math.Abs(word.Bounds.CenterX - unitCenter) <= 16) &&
            !NumericCellPattern.IsMatch(word.Normalized) &&
            !DatePattern.IsMatch(word.Normalized));
        var cellCandidates = new List<StructuralCellCandidate>();
        foreach (var word in row.Words)
        {
            string? role = null;
            if (DatePattern.IsMatch(word.Normalized) &&
                (template is null || template.DeliveryBand.Contains(word.Bounds.CenterX)))
            {
                role = "date";
            }
            else if (NumericCellPattern.IsMatch(word.Normalized) &&
                     template is not null && template.QuantityBand.Contains(word.Bounds.CenterX))
            {
                role = "quantity";
            }
            else if (NumericCellPattern.IsMatch(word.Normalized) &&
                     word.Bounds.CenterX < (template?.LineNumberRight ?? Profile.TableHeaderPositions["Varenummer"].Left) &&
                     Regex.IsMatch(word.Normalized, @"^\d{1,3}$", RegexOptions.CultureInvariant))
            {
                role = "line-number";
            }
            else if ((template?.UnitBand.Contains(word.Bounds.CenterX) ?? Math.Abs(word.Bounds.CenterX - unitCenter) <= 16) &&
                     !NumericCellPattern.IsMatch(word.Normalized) &&
                     !DatePattern.IsMatch(word.Normalized))
            {
                role = "unit";
            }

            if (role is not null)
            {
                cellCandidates.Add(new StructuralCellCandidate(
                    role,
                    word.Bounds,
                    ToRelativeBounds(word.Bounds, pageWidth, pageHeight)));
            }
        }

        return new StructuralRowDiagnostic(
            bounds,
            ToRelativeBounds(bounds, pageWidth, pageHeight),
            row.Words.Count,
            numericCandidates.Length,
            hasDateCandidate,
            dateCandidates.Length > 0,
            quantityCandidates.Length > 0,
            unitCandidates > 0,
            row.Words.Any(word => word.Bounds.CenterX < (template?.LineNumberRight ?? Profile.TableHeaderPositions["Varenummer"].Left) &&
                                  Regex.IsMatch(word.Normalized, @"^\d{1,3}$", RegexOptions.CultureInvariant)),
            bounds.Top <= Profile.FooterTopBoundary(pageHeight) + 0.5,
            bounds.Bottom <= pageHeight * 0.02 && bounds.Right >= pageWidth * 0.8 &&
            bounds.Width <= pageWidth * 0.2 && numericCandidates.Length > 0,
            tableHeaders,
            fixedLabels,
            cellCandidates);
    }

    private static IReadOnlyList<PageClassificationCandidate> ClassifyPage(
        PageLayoutDiagnostic page,
        bool footerOnlyCandidate)
    {
        var classifications = new List<PageClassificationCandidate>();
        if (page.OrderLineCandidates.Count > 0)
        {
            classifications.Add(new PageClassificationCandidate(
                page.TableHeaderSourcePage == page.PageNumber ? "order-content" : "continuation-content",
                true,
                page.TableHeaderSourcePage == page.PageNumber
                    ? "At least one row has aligned, corroborating line-anchor evidence."
                    : "Line candidates use aligned, corroborating cells and a compatible inherited header."));
        }

        var recognizedTotals = page.FinancialSummaryLabelCandidates
            .Select(label => label.Label)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hasSomeTotals = recognizedTotals.Count > 0;
        if (hasSomeTotals)
        {
            var complete = Profile.RequiredFinancialSummaryLabels.IsSubsetOf(recognizedTotals);
            classifications.Add(new PageClassificationCandidate(
                complete ? "totals" : "partial-totals",
                complete,
                complete
                    ? "All required whitelisted financial-summary labels were found on this page."
                    : "Some whitelisted financial-summary labels were found, but the required set is incomplete."));
        }

        if (footerOnlyCandidate)
        {
            classifications.Add(new PageClassificationCandidate(
                "footer-only",
                true,
                "No line anchors were found; all text rows fall in the footer band and a matching footer row repeats on every page."));
        }

        if (classifications.Count == 0)
        {
            classifications.Add(new PageClassificationCandidate(
                page.HasSelectableText ? "unclassified-text" : "no-selectable-text",
                false,
                page.HasSelectableText
                    ? "Selectable text exists, but no verified order-line, totals, or footer-only classification applies."
                    : "No selectable text was found."));
        }

        return classifications;
    }

    private static IReadOnlyList<UnexplainedStructuralRow> FindUnexplainedRows(
        PageLayoutDiagnostic page,
        IReadOnlyList<RepeatedBottomRowCandidate> repeatedFooterCandidates,
        bool footerOnlyCandidate)
    {
        if (footerOnlyCandidate)
        {
            return [];
        }

        var recognizedLabels = page.RecognizedFixedLabels.Select(label => label.Bounds).ToArray();
        var headers = page.StructuralRows
            .Where(row => row.TableHeaderLabels.Count > 0)
            .Select(row => row.Bounds)
            .ToArray();
        var lineRows = page.OrderLineCandidates
            .SelectMany(candidate => candidate.AssociatedTableRowsBounds is { } associated
                ? new[] { candidate.AnchorRowBounds, associated }
                : new[] { candidate.AnchorRowBounds })
            .ToArray();
        var totalsRows = page.FinancialSummaryLabelCandidates.Select(label => label.Bounds).ToArray();
        var footerRows = repeatedFooterCandidates.Select(candidate => candidate.Bounds).ToArray();

        return page.StructuralRows
            .Where(row => !row.IsPageNumberCandidate &&
                          !row.IsFooterBandCandidate &&
                          !headers.Any(bounds => VerticallyOverlaps(bounds, row.Bounds)) &&
                          !lineRows.Any(bounds => VerticallyOverlaps(bounds, row.Bounds)) &&
                          !totalsRows.Any(bounds => VerticallyOverlaps(bounds, row.Bounds)) &&
                          !footerRows.Any(bounds => VerticallyOverlaps(bounds, row.Bounds)) &&
                          !recognizedLabels.Any(bounds => VerticallyOverlaps(bounds, row.Bounds)))
            .Select(row => new UnexplainedStructuralRow(row.Bounds, row.RelativeBounds, row.WordCount))
            .ToArray();
    }

    private static bool VerticallyOverlaps(DiagnosticBounds first, DiagnosticBounds second) =>
        first.Bottom <= second.Top && second.Bottom <= first.Top;

    private static RelativeDiagnosticBounds ToRelativeBounds(DiagnosticBounds bounds, double width, double height) =>
        new(bounds.Left / width, bounds.Bottom / height, bounds.Right / width, bounds.Top / height);

    private static bool BoundsMatch(DiagnosticBounds first, DiagnosticBounds second) =>
        Math.Abs(first.Left - second.Left) <= 0.5 &&
        Math.Abs(first.Bottom - second.Bottom) <= 0.5 &&
        Math.Abs(first.Right - second.Right) <= 0.5 &&
        Math.Abs(first.Top - second.Top) <= 0.5;

    private static WordInfo ToWordInfo(Word word)
    {
        var text = word.Text;
        return new WordInfo(text, NormalizeForMatch(text), ToBounds(word.BoundingBox));
    }

    private static string NormalizeForMatch(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormKC).Trim();
        while (normalized.Length > 0 && !char.IsLetterOrDigit(normalized[0]))
        {
            normalized = normalized[1..];
        }

        while (normalized.Length > 0 && !char.IsLetterOrDigit(normalized[^1]))
        {
            normalized = normalized[..^1];
        }

        return normalized;
    }

    private static IReadOnlyList<RecognizedLabel> FindLabels(IReadOnlyList<WordInfo> words)
    {
        var labels = new List<RecognizedLabel>();
        foreach (var word in words)
        {
            if (Profile.FixedLabelAliases.TryGetValue(word.Normalized, out var label))
            {
                labels.Add(new RecognizedLabel(label, word.Bounds));
            }
        }

        foreach (var row in GroupRows(words))
        {
            var sorted = row.Words.OrderBy(word => word.Bounds.Left).ToArray();
            AddWhitelistedPhrase(sorted, ["bekræft", "venligst", "ordren", "på", "mail"],
                "Bekræft venligst ordren på mail", labels);
            AddWhitelistedPhrase(sorted, ["fakturering", "bedes", "tilsendt"],
                "Fakturering bedes tilsendt", labels);

            for (var index = 0; index + 2 < sorted.Length; index++)
            {
                if (!string.Equals(sorted[index].Normalized, "subtotalbeløb", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(sorted[index + 1].Normalized, "for", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(sorted[index + 2].Normalized, "salg", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var firstGap = sorted[index + 1].Bounds.Left - sorted[index].Bounds.Right;
                var secondGap = sorted[index + 2].Bounds.Left - sorted[index + 1].Bounds.Right;
                var maximumGap = Math.Max(2, row.MedianWordHeight * 3);
                if (firstGap <= maximumGap && secondGap <= maximumGap)
                {
                    labels.Add(new RecognizedLabel(
                        "Subtotalbeløb for salg",
                        Hull(sorted[index].Bounds, Hull(sorted[index + 1].Bounds, sorted[index + 2].Bounds))));
                }
            }

            for (var index = 0; index + 1 < sorted.Length; index++)
            {
                if (!string.Equals(sorted[index].Normalized, "i", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(sorted[index + 1].Normalized, "alt", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var gap = sorted[index + 1].Bounds.Left - sorted[index].Bounds.Right;
                if (gap <= Math.Max(2, row.MedianWordHeight * 1.5))
                {
                    labels.Add(new RecognizedLabel("I alt", Hull(sorted[index].Bounds, sorted[index + 1].Bounds)));
                }
            }
        }

        return labels
            .DistinctBy(label => (label.Label, label.Bounds.Left, label.Bounds.Bottom))
            .OrderBy(label => label.Bounds.Bottom)
            .ThenBy(label => label.Bounds.Left)
            .ToArray();
    }

    private static void AddWhitelistedPhrase(
        IReadOnlyList<WordInfo> sortedWords,
        IReadOnlyList<string> phraseWords,
        string label,
        ICollection<RecognizedLabel> labels)
    {
        for (var start = 0; start + phraseWords.Count <= sortedWords.Count; start++)
        {
            var matches = true;
            for (var offset = 0; offset < phraseWords.Count; offset++)
            {
                if (!string.Equals(sortedWords[start + offset].Normalized, phraseWords[offset], StringComparison.OrdinalIgnoreCase))
                {
                    matches = false;
                    break;
                }
            }

            if (!matches)
            {
                continue;
            }

            var phraseBounds = sortedWords[start].Bounds;
            for (var offset = 1; offset < phraseWords.Count; offset++)
            {
                phraseBounds = Hull(phraseBounds, sortedWords[start + offset].Bounds);
            }

            labels.Add(new RecognizedLabel(label, phraseBounds));
            return;
        }
    }

    private static IReadOnlyList<WordRow> GroupRows(IReadOnlyList<WordInfo> words)
    {
        if (words.Count == 0)
        {
            return [];
        }

        var medianHeight = words.Select(word => word.Bounds.Height).Order().ElementAt(words.Count / 2);
        var tolerance = Math.Clamp(medianHeight * 0.35, 0.75, 2.5);
        var rows = new List<WordRow>();

        foreach (var word in words.OrderByDescending(word => word.Bounds.CenterY).ThenBy(word => word.Bounds.Left))
        {
            var row = rows
                .Where(candidate => Math.Abs(candidate.Baseline - word.Bounds.CenterY) <= tolerance)
                .MinBy(candidate => Math.Abs(candidate.Baseline - word.Bounds.CenterY));

            if (row is null)
            {
                rows.Add(new WordRow(word));
            }
            else
            {
                row.Add(word);
            }
        }

        return rows
            .OrderByDescending(row => row.Baseline)
            .Select(row => row.Finish())
            .ToArray();
    }

    private static IReadOnlyList<WordRow> FindHeaderRows(IReadOnlyList<WordRow> rows) =>
        rows.Where(row =>
                row.Words.Any(word => word.Normalized.Equals("beskrivelse", StringComparison.OrdinalIgnoreCase)) &&
                row.Words.Any(word => word.Normalized.Equals("levering", StringComparison.OrdinalIgnoreCase)) &&
                row.Words.Any(word => word.Normalized.Equals("antal", StringComparison.OrdinalIgnoreCase)) &&
                row.Words.Any(word => word.Normalized.Equals("enhed", StringComparison.OrdinalIgnoreCase)))
            .ToArray();

    private static bool HeaderMatchesVerifiedPositions(WordRow row, double pageWidth, double pageHeight)
    {
        var knownHeaders = Profile.TableHeaderPositions
            .Select(pair => (pair.Key, Expected: pair.Value))
            .ToArray();
        var actualHeaders = new List<(string Label, DiagnosticBounds Bounds, double ExpectedCenter)>();
        foreach (var item in knownHeaders)
        {
            var word = FindWord(row, NormalizeForMatch(item.Key));
            if (word is null || word.Bounds.Left < 0 || word.Bounds.Right > pageWidth ||
                word.Bounds.Bottom < 0 || word.Bounds.Top > pageHeight)
            {
                return false;
            }

            actualHeaders.Add((item.Key, word.Bounds, item.Expected.CenterX / Profile.PageWidthPoints));
        }

        if (actualHeaders.Zip(actualHeaders.Skip(1), (left, right) => left.Bounds.CenterX < right.Bounds.CenterX)
            .Any(isOrdered => !isOrdered))
        {
            return false;
        }

        var first = actualHeaders[0];
        var last = actualHeaders[^1];
        var expectedSpan = last.ExpectedCenter - first.ExpectedCenter;
        var actualSpan = (last.Bounds.CenterX - first.Bounds.CenterX) / pageWidth;
        if (expectedSpan <= 0)
        {
            return false;
        }

        var scale = actualSpan / expectedSpan;
        var translation = first.Bounds.CenterX / pageWidth - scale * first.ExpectedCenter;
        if (Math.Abs(scale - 1) > Profile.SupportedHeaderScaleDelta ||
            Math.Abs(translation) > Profile.SupportedHeaderTranslationRatio)
        {
            return false;
        }

        foreach (var item in actualHeaders)
        {
            var predicted = (scale * item.ExpectedCenter + translation) * pageWidth;
            if (Math.Abs(item.Bounds.CenterX - predicted) > pageWidth * Profile.HeaderFitResidualRatio)
            {
                return false;
            }
        }

        var expectedHeaderY = knownHeaders.Average(item => (item.Expected.Bottom + item.Expected.Top) / 2) /
                              Profile.PageHeightPoints;
        return Math.Abs(row.Baseline / pageHeight - expectedHeaderY) <= Profile.HeaderVerticalPositionToleranceRatio;
    }

    private static bool HasRecognizedFinancialSummaryRow(IReadOnlyList<WordRow> rows)
    {
        foreach (var row in rows)
        {
            var labels = FindLabels(row.Words)
                .Where(label => Profile.FinancialSummaryLabels.Contains(label.Label) &&
                                Profile.MatchesFinancialSummaryLabel(label.Label, label.Bounds))
                .Select(label => label.Label)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (labels.Contains("Valuta") && labels.Contains("I alt") && labels.Count >= 5)
            {
                return true;
            }
        }

        return false;
    }

    private static TableColumnTemplate? TryCreateTemplate(
        WordRow header,
        Page page,
        DiagnosticBounds cropBox,
        DiagnosticBounds mediaBox,
        int rotation)
    {
        if (!HeaderMatchesVerifiedPositions(header, page.Width, page.Height))
        {
            return null;
        }

        var description = FindWord(header, "beskrivelse");
        var delivery = FindWord(header, "levering");
        var quantity = FindWord(header, "antal");
        var unit = FindWord(header, "enhed");
        var itemNumber = FindWord(header, "varenummer");
        var unitPrice = FindWord(header, "enhedspris");
        if (description is null || delivery is null || quantity is null || unit is null ||
            itemNumber is null || unitPrice is null)
        {
            return null;
        }

        if (!(description.Bounds.CenterX < delivery.Bounds.CenterX &&
              delivery.Bounds.CenterX < quantity.Bounds.CenterX &&
              quantity.Bounds.CenterX < unit.Bounds.CenterX))
        {
            return null;
        }

        var dateBand = new HorizontalBand(
            (description.Bounds.CenterX + delivery.Bounds.CenterX) / 2,
            (delivery.Bounds.CenterX + quantity.Bounds.CenterX) / 2);
        var quantityBand = new HorizontalBand(
            dateBand.Right,
            (quantity.Bounds.CenterX + unit.Bounds.CenterX) / 2);
        var unitBand = new HorizontalBand(
            quantityBand.Right,
            (unit.Bounds.CenterX + unitPrice.Bounds.CenterX) / 2);
        if (dateBand.Width <= 0 || quantityBand.Width <= 0 || unitBand.Width <= 0)
        {
            return null;
        }

        return new TableColumnTemplate(
            page.Number,
            page.Width,
            page.Height,
            rotation,
            cropBox,
            mediaBox,
            header.Baseline,
            cropBox.Left,
            unit.Bounds.Right,
            dateBand,
            quantityBand,
            unitBand,
            itemNumber.Bounds.Left,
            new HorizontalBand(
                itemNumber.Bounds.Left,
                (itemNumber.Bounds.Right + description.Bounds.Left) / 2));
    }

    private static WordInfo? FindWord(WordRow row, string normalizedLabel) =>
        row.Words.FirstOrDefault(word => word.Normalized.Equals(normalizedLabel, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<FinancialHeaderBounds> FindFinancialHeaderBounds(IReadOnlyList<WordRow> rows)
    {
        var results = new List<FinancialHeaderBounds>();
        foreach (var row in rows)
        {
            var unitPrice = FindWord(row, "enhedspris");
            var amount = FindWord(row, "beløb");
            if (unitPrice is not null && amount is not null)
            {
                results.Add(new FinancialHeaderBounds(Hull(unitPrice.Bounds, amount.Bounds)));
            }
        }

        return results;
    }

    private static IReadOnlyList<OrderLineCandidate> FindLineCandidates(
        IReadOnlyList<WordRow> rows,
        TableColumnTemplate template,
        bool headerPresentOnPage,
        out IReadOnlyList<DiagnosticBounds> ambiguousAnchorRows)
    {
        var anchors = new List<(WordRow Row, DiagnosticBounds Bounds)>();
        var ambiguous = new List<DiagnosticBounds>();
        foreach (var row in rows)
        {
            if (headerPresentOnPage && row.Baseline >= template.HeaderBaseline)
            {
                continue;
            }

            var dateCells = row.Words.Where(word =>
                template.DeliveryBand.Contains(word.Bounds.CenterX) && DatePattern.IsMatch(word.Normalized)).ToArray();
            var quantityCells = row.Words.Where(word =>
                template.QuantityBand.Contains(word.Bounds.CenterX) && NumericCellPattern.IsMatch(word.Normalized)).ToArray();
            var unitCells = row.Words.Where(word =>
                template.UnitBand.Contains(word.Bounds.CenterX) &&
                !NumericCellPattern.IsMatch(word.Normalized) &&
                !DatePattern.IsMatch(word.Normalized)).ToArray();
            var lineNumberCells = row.Words.Where(word =>
                word.Bounds.CenterX < template.LineNumberRight &&
                Regex.IsMatch(word.Normalized, @"^\d{1,3}$", RegexOptions.CultureInvariant)).ToArray();

            if (dateCells.Length > 1 || quantityCells.Length > 1 || lineNumberCells.Length > 1)
            {
                var bounds = GetTableRowBounds(row, template.TableLeft, template.TableRight);
                if (bounds is not null &&
                    (dateCells.Length > 0 || quantityCells.Length > 0 || lineNumberCells.Length > 0))
                {
                    ambiguous.Add(bounds);
                }
                continue;
            }

            var hasDate = dateCells.Length == 1;
            var hasQuantity = quantityCells.Length == 1;
            var hasLineNumber = lineNumberCells.Length == 1;
            var hasUnit = unitCells.Length == 1;
            if (!(hasDate && hasQuantity || hasLineNumber && (hasDate || hasQuantity || hasUnit)))
            {
                continue;
            }

            var anchorBounds = GetTableRowBounds(row, template.TableLeft, template.TableRight);
            if (anchorBounds is null)
            {
                continue;
            }

            anchors.Add((row, anchorBounds));
        }

        var candidates = new List<OrderLineCandidate>();
        for (var index = 0; index < anchors.Count; index++)
        {
            var anchor = anchors[index];
            var lowerBoundary = index + 1 < anchors.Count
                ? (Y: (double?)anchors[index + 1].Bounds.Top, Kind: "NextLineAnchor")
                : FindNearestSummaryBoundary(rows, anchor.Row.Baseline);

            var trailingRows = lowerBoundary.Y is null && index == anchors.Count - 1
                ? rows
                    .Where(row => row.Baseline < anchor.Row.Baseline)
                    .Select(row => GetTableRowBounds(row, template.TableLeft, template.TableRight))
                    .Where(bounds => bounds is not null)
                    .Select(bounds => bounds!)
                    .ToArray()
                : [];

            var groupedRows = lowerBoundary.Y is null
                ? new List<DiagnosticBounds> { anchor.Bounds }
                    .Concat(trailingRows.Where(bounds => bounds.Top > Profile.FooterTopBoundary(template.PageHeight)))
                    .ToList()
                : rows
                    .Where(row => row.Baseline <= anchor.Row.Baseline + 1 && row.Baseline > lowerBoundary.Y.Value)
                    .Select(row => GetTableRowBounds(row, template.TableLeft, template.TableRight))
                    .Where(bounds => bounds is not null)
                    .Select(bounds => bounds!)
                    .ToList();

            var slotBounds = lowerBoundary.Y is double bottom && anchor.Bounds.Top > bottom
                ? new DiagnosticBounds(template.TableLeft, bottom, template.TableRight, anchor.Bounds.Top)
                : null;

            candidates.Add(new OrderLineCandidate(
                index + 1,
                anchor.Bounds,
                groupedRows.Count,
                groupedRows.Count > 0 ? Hull(groupedRows) : null,
                lowerBoundary.Kind,
                slotBounds,
                trailingRows)
            {
                AnchorEvidence = BuildAnchorEvidence(anchor.Row, template),
                PrefilledNoteText = FindPrefilledNoteText(groupedRows, rows, anchor.Row, lowerBoundary.Y, template)
            });
        }

        ambiguousAnchorRows = ambiguous;
        return candidates;
    }

    private static IReadOnlyList<string> BuildAnchorEvidence(WordRow row, TableColumnTemplate template)
    {
        var evidence = new List<string>();
        if (row.Words.Any(word => word.Bounds.CenterX < template.LineNumberRight &&
                                  Regex.IsMatch(word.Normalized, @"^\d{1,3}$", RegexOptions.CultureInvariant)))
        {
            evidence.Add("line-number");
        }
        if (row.Words.Any(word => template.DeliveryBand.Contains(word.Bounds.CenterX) &&
                                  DatePattern.IsMatch(word.Normalized)))
        {
            evidence.Add("delivery-date");
        }
        if (row.Words.Any(word => template.QuantityBand.Contains(word.Bounds.CenterX) &&
                                  NumericCellPattern.IsMatch(word.Normalized)))
        {
            evidence.Add("quantity");
        }
        if (row.Words.Any(word => template.UnitBand.Contains(word.Bounds.CenterX) &&
                                  !NumericCellPattern.IsMatch(word.Normalized) &&
                                  !DatePattern.IsMatch(word.Normalized)))
        {
            evidence.Add("unit");
        }

        return evidence;
    }

    private static string FindPrefilledNoteText(
        IReadOnlyList<DiagnosticBounds> groupedRows,
        IReadOnlyList<WordRow> rows,
        WordRow anchorRow,
        double? lowerBoundary,
        TableColumnTemplate template)
    {
        // Prefer the numeric Varenummer entry on the row closest to the order-line anchor.
        // The same cell may contain lower sub-lines with additional numeric information.
        // Keep the source value out of the diagnostic report.
        var lineRows = lowerBoundary is null
            ? rows.Where(row => row.Baseline <= anchorRow.Baseline + 1 &&
                                row.Baseline >= Profile.FooterTopBoundary(template.PageHeight))
            : rows.Where(row => row.Baseline <= anchorRow.Baseline + 1 && row.Baseline > lowerBoundary.Value);
        var itemNumberRows = lineRows
            .Select(row => new
            {
                Row = row,
                Values = row.Words
                    .Where(word => template.ItemNumberBand.Contains(word.Bounds.CenterX))
                    .Select(word => word.Normalized)
                    .Where(value => Regex.IsMatch(value, @"^\d+$", RegexOptions.CultureInvariant))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray()
            })
            .Where(item => item.Values.Length > 0)
            .ToArray();

        if (groupedRows.Count == 0 || itemNumberRows.Length == 0)
        {
            return string.Empty;
        }

        var closestDistance = itemNumberRows.Min(item => Math.Abs(item.Row.Baseline - anchorRow.Baseline));
        var closestRows = itemNumberRows
            .Where(item => Math.Abs(Math.Abs(item.Row.Baseline - anchorRow.Baseline) - closestDistance) < 0.01)
            .ToArray();
        if (closestRows.Length != 1 || closestRows[0].Values.Length != 1)
        {
            return string.Empty;
        }

        return NotePrefillRules.GetTextForItemNumber(closestRows[0].Values[0]);
    }

    private static DiagnosticBounds? GetTableRowBounds(WordRow row, double tableLeft, double tableRight)
    {
        var bounds = row.Words
            .Where(word => word.Bounds.CenterX >= tableLeft && word.Bounds.CenterX <= tableRight)
            .Select(word => word.Bounds)
            .ToArray();
        return bounds.Length == 0 ? null : Hull(bounds);
    }

    private static (double? Y, string Kind) FindNearestSummaryBoundary(IReadOnlyList<WordRow> rows, double baseline)
    {
        var summaryRow = rows
            .Where(row => row.Baseline < baseline && ContainsSummaryLabel(row))
            .MaxBy(row => row.Baseline);

        var instructionRow = rows
            .Where(row => row.Baseline < baseline && FindLabels(row.Words).Any(label =>
                label.Label is "Bekræft venligst ordren på mail" or "Fakturering bedes tilsendt"))
            .MaxBy(row => row.Baseline);

        if (instructionRow is not null && (summaryRow is null || instructionRow.Baseline > summaryRow.Baseline))
        {
            return (instructionRow.Words.Max(word => word.Bounds.Top), "PreservedInstructionRow");
        }

        return summaryRow is null
            ? (null, "NoLowerBoundaryDetected")
            : (summaryRow.Words.Max(word => word.Bounds.Top), "FinancialSummaryRow");
    }

    private static bool ContainsSummaryLabel(WordRow row)
    {
        return FindLabels(row.Words).Any(label =>
            Profile.FinancialSummaryLabels.Contains(label.Label) &&
            Profile.MatchesFinancialSummaryLabel(label.Label, label.Bounds));
    }

    private static DiagnosticBounds ToBounds(PdfRectangle rectangle)
    {
        var points = new[] { rectangle.TopLeft, rectangle.TopRight, rectangle.BottomLeft, rectangle.BottomRight };
        return new DiagnosticBounds(
            points.Min(point => point.X),
            points.Min(point => point.Y),
            points.Max(point => point.X),
            points.Max(point => point.Y));
    }

    private static DiagnosticBounds Hull(DiagnosticBounds first, DiagnosticBounds second) =>
        new(
            Math.Min(first.Left, second.Left),
            Math.Min(first.Bottom, second.Bottom),
            Math.Max(first.Right, second.Right),
            Math.Max(first.Top, second.Top));

    private static DiagnosticBounds Hull(IReadOnlyList<DiagnosticBounds> bounds) =>
        new(
            bounds.Min(box => box.Left),
            bounds.Min(box => box.Bottom),
            bounds.Max(box => box.Right),
            bounds.Max(box => box.Top));

    private sealed record WordInfo(string Text, string Normalized, DiagnosticBounds Bounds);

    private sealed class WordRow(WordInfo first)
    {
        private readonly List<WordInfo> _words = [first];
        private double _baselineSum = first.Bounds.CenterY;

        public IReadOnlyList<WordInfo> Words => _words;
        public double Baseline => _baselineSum / _words.Count;
        public double MedianWordHeight => _words.Select(word => word.Bounds.Height).Order().ElementAt(_words.Count / 2);

        public void Add(WordInfo word)
        {
            _words.Add(word);
            _baselineSum += word.Bounds.CenterY;
        }

        public WordRow Finish() => this;
    }

    private sealed record HorizontalBand(double Left, double Right)
    {
        public double Width => Right - Left;
        public bool Contains(double x) => x >= Left && x <= Right;
    }

    private sealed record TableColumnTemplate(
        int SourcePageNumber,
        double PageWidth,
        double PageHeight,
        int Rotation,
        DiagnosticBounds CropBox,
        DiagnosticBounds MediaBox,
        double HeaderBaseline,
        double TableLeft,
        double TableRight,
        HorizontalBand DeliveryBand,
        HorizontalBand QuantityBand,
        HorizontalBand UnitBand,
        double LineNumberRight,
        HorizontalBand ItemNumberBand)
    {
        public double UnitCenter => (UnitBand.Left + UnitBand.Right) / 2;

        public bool Matches(Page page, DiagnosticBounds cropBox, DiagnosticBounds mediaBox, int rotation) =>
            rotation == Rotation &&
            Math.Abs(page.Width - PageWidth) <= 0.5 &&
            Math.Abs(page.Height - PageHeight) <= 0.5 &&
            SameBox(CropBox, cropBox) &&
            SameBox(MediaBox, mediaBox);

        private static bool SameBox(DiagnosticBounds first, DiagnosticBounds second) =>
            Math.Abs(first.Left - second.Left) <= 0.5 &&
            Math.Abs(first.Bottom - second.Bottom) <= 0.5 &&
            Math.Abs(first.Right - second.Right) <= 0.5 &&
            Math.Abs(first.Top - second.Top) <= 0.5;
    }

    private sealed record PageGeometry(
        double PageWidth,
        double PageHeight,
        int Rotation,
        DiagnosticBounds CropBox,
        DiagnosticBounds MediaBox)
    {
        public bool Matches(Page page, DiagnosticBounds cropBox, DiagnosticBounds mediaBox, int rotation) =>
            rotation == Rotation &&
            Math.Abs(page.Width - PageWidth) <= 0.5 &&
            Math.Abs(page.Height - PageHeight) <= 0.5 &&
            SameBox(CropBox, cropBox) &&
            SameBox(MediaBox, mediaBox);

        private static bool SameBox(DiagnosticBounds first, DiagnosticBounds second) =>
            Math.Abs(first.Left - second.Left) <= 0.5 &&
            Math.Abs(first.Bottom - second.Bottom) <= 0.5 &&
            Math.Abs(first.Right - second.Right) <= 0.5 &&
            Math.Abs(first.Top - second.Top) <= 0.5;
    }

    private sealed record FinancialColumnAnchorTemplate(
        DiagnosticBounds HeaderLabelBounds,
        int SourcePageNumber,
        PageGeometry Geometry);
}

public sealed record LayoutDiagnosticReport(
    int SchemaVersion,
    int PageCount,
    int PagesWithSelectableText,
    IReadOnlyList<PageLayoutDiagnostic> Pages,
    IReadOnlyList<CrossPageContinuationReview> CrossPageContinuationReviews);

public sealed record PageLayoutDiagnostic(
    int PageNumber,
    double WidthPoints,
    double HeightPoints,
    int RotationDegrees,
    DiagnosticBounds MediaBox,
    DiagnosticBounds CropBox,
    int LetterCount,
    int WordCount,
    bool HasSelectableText,
    IReadOnlyList<RecognizedLabel> RecognizedFixedLabels,
    int? TableHeaderSourcePage,
    IReadOnlyList<FinancialHeaderBounds> FinancialColumnHeaderCandidates,
    FinancialColumnReference? FinancialColumnReference,
    IReadOnlyList<OrderLineCandidate> OrderLineCandidates,
    IReadOnlyList<RecognizedLabel> FinancialSummaryLabelCandidates,
    IReadOnlyList<string> Warnings)
{
    public IReadOnlyList<RepeatedBottomRowCandidate> RepeatedBottomRowCandidates { get; init; } = [];
    public IReadOnlyList<DiagnosticBounds> LeadingTableRowsBeforeFirstLine { get; init; } = [];
    public IReadOnlyList<UnanchoredTextRowDiagnostic> UnanchoredTextRows { get; init; } = [];
    public IReadOnlyList<StructuralRowDiagnostic> StructuralRows { get; init; } = [];
    public IReadOnlyList<DiagnosticBounds> AmbiguousLineAnchorRows { get; init; } = [];
    public IReadOnlyList<RelativeLabelCandidate> RelativeRecognizedLabels { get; init; } = [];
    public IReadOnlyList<UnexplainedStructuralRow> UnexplainedRows { get; init; } = [];
    public IReadOnlyList<PageClassificationCandidate> PageClassifications { get; init; } = [];
    public bool IsFooterOnlyPageCandidate { get; init; }
}

public sealed record UnanchoredTextRowDiagnostic(DiagnosticBounds Bounds, int WordCount);
public sealed record StructuralRowDiagnostic(
    DiagnosticBounds Bounds,
    RelativeDiagnosticBounds RelativeBounds,
    int WordCount,
    int NumericCellCandidateCount,
    bool HasDateLikeCellCandidate,
    bool HasDateCandidateInDeliveryBand,
    bool HasQuantityCandidateInQuantityBand,
    bool HasUnitCandidateNearUnitColumn,
    bool HasLeadingIntegerCandidate,
    bool IsFooterBandCandidate,
    bool IsPageNumberCandidate,
    IReadOnlyList<string> TableHeaderLabels,
    IReadOnlyList<string> WhitelistedLabels,
    IReadOnlyList<StructuralCellCandidate> CandidateCells);
public sealed record StructuralCellCandidate(
    string Role,
    DiagnosticBounds Bounds,
    RelativeDiagnosticBounds RelativeBounds);
public sealed record RelativeLabelCandidate(
    string Label,
    DiagnosticBounds Bounds,
    RelativeDiagnosticBounds RelativeBounds);
public sealed record UnexplainedStructuralRow(
    DiagnosticBounds Bounds,
    RelativeDiagnosticBounds RelativeBounds,
    int WordCount);
public sealed record PageClassificationCandidate(string Classification, bool SupportedByCurrentEvidence, string Reason);
public sealed record RelativeDiagnosticBounds(double Left, double Bottom, double Right, double Top);

public sealed record DiagnosticBounds(double Left, double Bottom, double Right, double Top)
{
    public double Width => Right - Left;
    public double Height => Top - Bottom;
    public double CenterX => (Left + Right) / 2;
    public double CenterY => (Bottom + Top) / 2;
}

public sealed record RecognizedLabel(string Label, DiagnosticBounds Bounds);
public sealed record FinancialHeaderBounds(DiagnosticBounds HeaderLabelBounds);
public sealed record FinancialColumnReference(DiagnosticBounds HeaderLabelBounds, int SourcePageNumber, bool IsInherited);
public sealed record OrderLineCandidate(
    int CandidateIndex,
    DiagnosticBounds AnchorRowBounds,
    int AssociatedTableRowCount,
    DiagnosticBounds? AssociatedTableRowsBounds,
    string LowerBoundaryKind,
    DiagnosticBounds? CandidateVerticalSlotBounds,
    IReadOnlyList<DiagnosticBounds> UnassignedTrailingTableRows)
{
    public IReadOnlyList<string> AnchorEvidence { get; init; } = [];
    public string PrefilledNoteText { get; init; } = string.Empty;
}
public sealed record RepeatedBottomRowCandidate(DiagnosticBounds Bounds, int MatchingPageCount);
public sealed record CrossPageContinuationReview(
    int PreviousPageNumber,
    int PreviousFinalCandidateIndex,
    IReadOnlyList<DiagnosticBounds> PreviousTrailingRows,
    int NextPageNumber,
    IReadOnlyList<DiagnosticBounds> NextLeadingRows,
    bool HasPossibleContinuationRows);

internal sealed record BottomRowSnapshot(int PageNumber, string Signature, DiagnosticBounds Bounds);
