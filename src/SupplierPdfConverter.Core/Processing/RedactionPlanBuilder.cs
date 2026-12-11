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
                warning.Contains("not recognized", StringComparison.OrdinalIgnoreCase))))
        {
            throw new InvalidDataException("The document layout could not be verified on every page.");
        }

        var plans = new List<PageRedactionPlan>(report.Pages.Count);
        foreach (var page in report.Pages)
        {
            if (page.RotationDegrees != Profile.PageRotationDegrees ||
                Math.Abs(page.WidthPoints - Profile.PageWidthPoints) > Profile.GeometryTolerancePoints ||
                Math.Abs(page.HeightPoints - Profile.PageHeightPoints) > Profile.GeometryTolerancePoints ||
                page.FinancialColumnReference is null)
            {
                throw new InvalidDataException($"Financial column position was not verified on page {page.PageNumber}.");
            }

            var priceHeader = page.FinancialColumnReference.HeaderLabelBounds;
            if (priceHeader.Left < 400 || priceHeader.Right > page.WidthPoints || priceHeader.Top >= page.HeightPoints)
            {
                throw new InvalidDataException($"Financial column bounds are unexpected on page {page.PageNumber}.");
            }

            if (page.OrderLineCandidates.Count == 0)
            {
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
                    .Where(bounds => bounds.Top > Profile.FooterTopBoundaryPoints && bounds.Bottom > Profile.FooterTopBoundaryPoints)
                    .ToArray();
                if (bodyContinuationRows.Length > 0)
                {
                    lineBodyBottom = Math.Min(lineBodyBottom, bodyContinuationRows.Min(bounds => bounds.Bottom));
                }
            }
            var priceMaskBottom = Math.Max(
                Profile.FooterTopBoundaryPoints,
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
                var bottom = totals.Min(label => label.Bounds.Bottom) - Profile.TotalsMaskDepthBelowLabelsPoints;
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

            plans.Add(new PageRedactionPlan(page.PageNumber, masks));
        }

        return plans;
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
}

public sealed record PageRedactionPlan(int PageNumber, IReadOnlyList<DiagnosticBounds> OpaqueMasks);
