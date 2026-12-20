using SupplierPdfConverter.Core.Diagnostics;
using SupplierPdfConverter.Core.Layout;

namespace SupplierPdfConverter.Core.Processing;

/// <summary>Builds conservative image-mask candidates from verified text positions.</summary>
public sealed class RedactionPlanBuilder
{
    private static readonly SharedDocumentLayoutProfile Profile = SharedDocumentLayoutProfile.Verified;

    public IReadOnlyList<PageRedactionPlan> Build(LayoutDiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.PageCount == 0 || report.Pages.Count != report.PageCount ||
            report.Pages.Any(page => page.Warnings.Any(warning =>
                warning.Contains("geometry differs", StringComparison.OrdinalIgnoreCase) ||
                warning.Contains("position differs", StringComparison.OrdinalIgnoreCase) ||
                warning.Contains("not recognized", StringComparison.OrdinalIgnoreCase) ||
                warning.Contains("conflicting anchor", StringComparison.OrdinalIgnoreCase))) ||
            report.Pages.Any(page => page.PageClassifications.Any(candidate => !candidate.SupportedByCurrentEvidence)))
        {
            throw new InvalidDataException("The document layout could not be verified on every page.");
        }

        var plans = new List<PageRedactionPlan>(report.Pages.Count);
        foreach (var page in report.Pages)
        {
            if (!Profile.MatchesPageGeometry(
                    page.WidthPoints,
                    page.HeightPoints,
                    page.RotationDegrees,
                    page.MediaBox,
                    page.CropBox) ||
                page.FinancialColumnReference is null)
            {
                throw new InvalidDataException($"Financial column position was not verified on page {page.PageNumber}.");
            }

            var priceHeader = page.FinancialColumnReference.HeaderLabelBounds;
            if (priceHeader.Left < page.WidthPoints * 0.65 || priceHeader.Right > page.WidthPoints || priceHeader.Top >= page.HeightPoints)
            {
                throw new InvalidDataException($"Financial column bounds are unexpected on page {page.PageNumber}.");
            }

            if (page.OrderLineCandidates.Count == 0)
            {
                var totalsOnlyLabels = page.FinancialSummaryLabelCandidates;
                var totalsOnlyNames = totalsOnlyLabels
                    .Select(label => label.Label)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (Profile.RequiredFinancialSummaryLabels.IsSubsetOf(totalsOnlyNames))
                {
                    var totalsBottom = totalsOnlyLabels.Min(label => label.Bounds.Bottom) -
                                       Profile.TotalsMaskDepthBelowLabels(page.HeightPoints);
                    var totalsTop = totalsOnlyLabels.Max(label => label.Bounds.Top) +
                                    Profile.FinancialMaskPaddingPoints;
                    if (totalsBottom <= 0 || totalsTop >= page.HeightPoints)
                    {
                        throw new InvalidDataException($"Financial summary bounds exceed the verified page area on page {page.PageNumber}.");
                    }

                    var totalsOnlyMask = new DiagnosticBounds(0, totalsBottom, page.WidthPoints, totalsTop);
                    ValidateUnexplainedRows(page, [totalsOnlyMask], page.HeightPoints, []);
                    plans.Add(new PageRedactionPlan(page.PageNumber, [totalsOnlyMask]));
                    continue;
                }

                if (page.PageNumber != report.PageCount || !page.IsFooterOnlyPageCandidate ||
                    !HasEarlierVerifiedOrderAndTotals(report, page.PageNumber))
                {
                    throw new InvalidDataException($"No order line was verified on page {page.PageNumber}.");
                }

                // This final page contains only the repeated footer and page number. It has
                // no financial or order content to mask; preserve its rendered page as-is.
                plans.Add(new PageRedactionPlan(page.PageNumber, []));
                continue;
            }

            if (page.AmbiguousLineAnchorRows.Count > 0 ||
                page.OrderLineCandidates.Any(candidate => candidate.CandidateVerticalSlotBounds is null))
            {
                throw new InvalidDataException($"An order line or its vertical slot is ambiguous on page {page.PageNumber}.");
            }

            var headerPage = report.Pages.SingleOrDefault(candidate =>
                candidate.PageNumber == page.TableHeaderSourcePage);
            var tableHeaderTop = headerPage?.StructuralRows
                .Where(row => row.TableHeaderLabels.Count > 0)
                .Select(row => row.Bounds.Top)
                .DefaultIfEmpty(0)
                .Max() ?? 0;
            if (tableHeaderTop <= 0)
            {
                throw new InvalidDataException($"Table header bounds were not verified for page {page.PageNumber}.");
            }

            // First pages have a verified table header. Continuation-page reference masks
            // cover the right financial strip from the page top, so inherited header y is
            // deliberately not reused as a vertical mask boundary.
            var priceMaskTop = page.TableHeaderSourcePage == page.PageNumber
                ? Math.Min(page.HeightPoints, priceHeader.Top + Profile.FinancialMaskPaddingPoints)
                : page.HeightPoints - Profile.FinancialMaskPaddingPoints;
            var finalLine = page.OrderLineCandidates.LastOrDefault()
                ?? throw new InvalidDataException($"No order line was verified on page {page.PageNumber}.");
            var lineBodyBottom = finalLine.AssociatedTableRowsBounds?.Bottom ?? finalLine.AnchorRowBounds.Bottom;
            if (finalLine.LowerBoundaryKind == "NoLowerBoundaryDetected")
            {
                var bodyContinuationRows = finalLine.UnassignedTrailingTableRows
                    .Where(bounds => bounds.Top > Profile.FooterTopBoundary(page.HeightPoints) &&
                                    bounds.Bottom > Profile.FooterTopBoundary(page.HeightPoints))
                    .ToArray();
                if (bodyContinuationRows.Length > 0)
                {
                    lineBodyBottom = Math.Min(lineBodyBottom, bodyContinuationRows.Min(bounds => bounds.Bottom));
                }
            }
            var priceMaskBottom = Math.Max(
                Profile.FooterTopBoundary(page.HeightPoints),
                lineBodyBottom - Profile.FinancialColumnBottomPaddingPoints);
            if (priceMaskTop <= priceMaskBottom)
            {
                throw new InvalidDataException($"Financial column vertical bounds are invalid on page {page.PageNumber}.");
            }

            var masks = new List<DiagnosticBounds>
            {
                new(
                    Math.Max(0, priceHeader.Left - Profile.FinancialColumnHorizontalPaddingPoints),
                    priceMaskBottom,
                    page.WidthPoints,
                    priceMaskTop)
            };

            var totals = page.FinancialSummaryLabelCandidates;
            var recognizedTotals = totals.Select(label => label.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var hasAnyTotalsLabels = totals.Count > 0;
            var hasRequiredTotals = Profile.RequiredFinancialSummaryLabels.IsSubsetOf(recognizedTotals);

            if (hasAnyTotalsLabels && !hasRequiredTotals)
            {
                throw new InvalidDataException($"The financial summary was only partially verified on page {page.PageNumber}.");
            }

            if (hasRequiredTotals)
            {
                var bottom = totals.Min(label => label.Bounds.Bottom) - Profile.TotalsMaskDepthBelowLabels(page.HeightPoints);
                var top = totals.Max(label => label.Bounds.Top) + Profile.FinancialMaskPaddingPoints;
                if (bottom <= 0 || top >= page.HeightPoints)
                {
                    throw new InvalidDataException("Financial summary bounds exceed the verified page area.");
                }

                var instructionLabels = page.RecognizedFixedLabels
                    .Where(label => label.Label is "Bekræft venligst ordren på mail" or "Fakturering bedes tilsendt")
                    .ToArray();
                if (instructionLabels.Length != 2 || instructionLabels.Any(label => label.Bounds.Bottom <= top))
                {
                    throw new InvalidDataException("The preserved instruction lines could not be verified above the totals mask.");
                }

                masks.Add(new DiagnosticBounds(0, bottom, page.WidthPoints, top));
            }
            else if (page.PageNumber == report.PageCount)
            {
                throw new InvalidDataException("All expected financial summary labels were not verified on the final content page.");
            }

            var continuationRows = report.CrossPageContinuationReviews
                .Where(review => review.NextPageNumber == page.PageNumber && review.HasPossibleContinuationRows)
                .SelectMany(review => review.NextLeadingRows)
                .ToArray();
            ValidateUnexplainedRows(page, masks, tableHeaderTop, continuationRows);

            plans.Add(new PageRedactionPlan(page.PageNumber, masks));
        }

        return plans;
    }

    public RedactionPlanReview BuildForUserReview(LayoutDiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        try
        {
            return new RedactionPlanReview(Build(report), IsFullyVerified: true);
        }
        catch (InvalidDataException)
        {
            if (report.PageCount <= 0 || report.Pages.Count != report.PageCount)
            {
                throw;
            }

            var fallbackPlans = report.Pages.Select(page => BuildFallbackPlan(report, page)).ToArray();
            return new RedactionPlanReview(fallbackPlans, IsFullyVerified: false);
        }
    }

    private static PageRedactionPlan BuildFallbackPlan(LayoutDiagnosticReport report, PageLayoutDiagnostic page)
    {
        if (!Profile.MatchesPageGeometry(
                page.WidthPoints,
                page.HeightPoints,
                page.RotationDegrees,
                page.MediaBox,
                page.CropBox) ||
            page.FinancialColumnReference is null)
        {
            return new PageRedactionPlan(page.PageNumber,
                [new DiagnosticBounds(0, 0, page.WidthPoints, page.HeightPoints)]);
        }

        // Keep the page header above the table visible. On continuation pages, begin at
        // the first detected table row; if rows are unavailable, use the known profile band.
        var headerSourcePageNumber = page.TableHeaderSourcePage ?? page.FinancialColumnReference.SourcePageNumber;
        var headerPage = report.Pages.SingleOrDefault(candidate => candidate.PageNumber == headerSourcePageNumber);
        var detectedTableTop = headerPage?.StructuralRows
            .Where(row => row.TableHeaderLabels.Count > 0)
            .Select(row => row.Bounds.Top)
            .DefaultIfEmpty(0)
            .Max() ?? 0;
        var tableContentTop = page.StructuralRows
            .Where(row => row.HasDateCandidateInDeliveryBand || row.HasQuantityCandidateInQuantityBand)
            .Select(row => row.Bounds.Top)
            .Concat(page.LeadingTableRowsBeforeFirstLine.Select(bounds => bounds.Top))
            .DefaultIfEmpty(0)
            .Max();
        var priceMaskTop = page.TableHeaderSourcePage == page.PageNumber && detectedTableTop > 0
            ? detectedTableTop + Profile.FinancialMaskPaddingPoints
            : tableContentTop > 0
                ? tableContentTop + Profile.FinancialMaskPaddingPoints
                : Profile.ExpectedTableHeaderTop(page.HeightPoints) + Profile.FinancialMaskPaddingPoints;
        if (priceMaskTop <= 0 || priceMaskTop > page.HeightPoints)
        {
            return new PageRedactionPlan(page.PageNumber,
                [new DiagnosticBounds(0, 0, page.WidthPoints, page.HeightPoints)]);
        }

        // The detected summary labels locate the whole lower totals row when available.
        // If they are absent, retain the established broad lower-page fallback.
        var summaryLabelTop = page.FinancialSummaryLabelCandidates
            .Select(label => label.Bounds.Top)
            .DefaultIfEmpty(0)
            .Max();
        var totalsMaskTop = Math.Max(
            page.HeightPoints * 0.42,
            summaryLabelTop > 0
                ? summaryLabelTop + Profile.FinancialMaskPaddingPoints
                : page.HeightPoints * 0.50);

        // Unknown line/totals boundaries still favor price removal, but the table header
        // and document content above it remain visible. The app warns about the fallback.
        var rightStart = Math.Max(0, page.FinancialColumnReference.HeaderLabelBounds.Left - 24);
        return new PageRedactionPlan(page.PageNumber,
        [
            new DiagnosticBounds(rightStart, 0, page.WidthPoints, priceMaskTop),
            new DiagnosticBounds(0, 0, page.WidthPoints, totalsMaskTop)
        ]);
    }

    private static bool HasEarlierVerifiedOrderAndTotals(LayoutDiagnosticReport report, int pageNumber)
    {
        foreach (var priorPage in report.Pages.Where(page => page.PageNumber < pageNumber))
        {
            var labels = priorPage.FinancialSummaryLabelCandidates
                .Where(label => Profile.MatchesFinancialSummaryLabel(label.Label, label.Bounds))
                .Select(label => label.Label)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (priorPage.OrderLineCandidates.Count > 0 &&
                Profile.RequiredFinancialSummaryLabels.IsSubsetOf(labels))
            {
                return true;
            }
        }

        return false;
    }

    private static void ValidateUnexplainedRows(
        PageLayoutDiagnostic page,
        IReadOnlyList<DiagnosticBounds> masks,
        double tableHeaderTop,
        IReadOnlyList<DiagnosticBounds> continuationRows)
    {
        var footerTop = Profile.FooterTopBoundary(page.HeightPoints);
        foreach (var row in page.UnexplainedRows)
        {
            if (row.Bounds.Bottom >= tableHeaderTop)
            {
                continue; // Document header content above the known table.
            }

            if (row.Bounds.Top <= footerTop + 0.5 && page.StructuralRows.Any(structural =>
                    structural.IsFooterBandCandidate && BoundsOverlap(structural.Bounds, row.Bounds)))
            {
                continue; // The confirmed company footer and page number occupy this fixed band.
            }

            if (continuationRows.Any(continuation => BoundsOverlap(continuation, row.Bounds)))
            {
                continue; // Geometry links this leading row to an unbounded line on the prior page.
            }

            if (masks.Any(mask => Contains(mask, row.Bounds)))
            {
                continue; // The row is fully covered by an opaque, verified financial mask.
            }

            throw new InvalidDataException($"Unclassified page content remains outside verified masks on page {page.PageNumber}.");
        }
    }

    private static bool Contains(DiagnosticBounds outer, DiagnosticBounds inner) =>
        inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5 &&
        inner.Bottom >= outer.Bottom - 0.5 && inner.Top <= outer.Top + 0.5;

    private static bool BoundsOverlap(DiagnosticBounds first, DiagnosticBounds second) =>
        first.Left <= second.Right && second.Left <= first.Right &&
        first.Bottom <= second.Top && second.Bottom <= first.Top;
}

public sealed record PageRedactionPlan(int PageNumber, IReadOnlyList<DiagnosticBounds> OpaqueMasks);
public sealed record RedactionPlanReview(IReadOnlyList<PageRedactionPlan> Plans, bool IsFullyVerified);
