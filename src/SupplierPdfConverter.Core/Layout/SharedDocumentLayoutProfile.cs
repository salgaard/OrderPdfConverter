using SupplierPdfConverter.Core.Diagnostics;

namespace SupplierPdfConverter.Core.Layout;

/// <summary>
/// Shared bounds and tolerances for the known purchase/return order format. Export masks are
/// created only from the page-specific bounds verified by the diagnostic service.
/// </summary>
public sealed class SharedDocumentLayoutProfile
{
    private static readonly IReadOnlyDictionary<string, ExpectedLabelPosition> ExpectedTableHeaders =
        new Dictionary<string, ExpectedLabelPosition>(StringComparer.OrdinalIgnoreCase)
        {
            ["Varenummer"] = new(52.891029, 101.739909, 518.483488676, 524.120207426, CheckVertical: true),
            ["Beskrivelse"] = new(127.989601, 169.441441, 518.483488676, 524.519113676, CheckVertical: true),
            ["Levering"] = new(285.180389, 316.384709, 518.483488676, 524.371691801, CheckVertical: true),
            ["Antal"] = new(349.792267, 369.594667, 518.483488676, 524.519113676, CheckVertical: true),
            ["Enhed"] = new(373.624512, 396.730272, 518.483488676, 524.519113676, CheckVertical: true),
            ["Enhedspris"] = new(449.766907, 490.064347, 518.483488676, 524.519113676, CheckVertical: true),
            ["Beløb"] = new(571.305969, 592.538049, 518.483488676, 524.519113676, CheckVertical: true)
        };

    private static readonly IReadOnlyDictionary<string, ExpectedLabelPosition> ExpectedSummaryLabels =
        new Dictionary<string, ExpectedLabelPosition>(StringComparer.OrdinalIgnoreCase)
        {
            ["Valuta"] = new(9.865804, 33.921724, 0, 0, CheckVertical: false),
            ["Subtotalbeløb for salg"] = new(71.602966, 152.916640, 0, 0, CheckVertical: false),
            ["Slutrabat"] = new(193.999969, 228.010369, 0, 0, CheckVertical: false),
            ["Gebyrer"] = new(241.913605, 271.785925, 0, 0, CheckVertical: false),
            ["Nettobeløb"] = new(283.511597, 325.789277, 0, 0, CheckVertical: false),
            ["Moms"] = new(346.280151, 369.581271, 0, 0, CheckVertical: false),
            ["Afrunding"] = new(375.025330, 411.832930, 0, 0, CheckVertical: false),
            ["I alt"] = new(578.512329, 592.539850, 0, 0, CheckVertical: false)
        };

    public static SharedDocumentLayoutProfile Verified { get; } = new();

    public double PageWidthPoints => 595.44;
    public double PageHeightPoints => 841.68;
    public int PageRotationDegrees => 0;
    public double GeometryTolerancePoints => 0.5;
    public double SupportedPageScaleDelta => 0.03;
    public double SupportedHeaderScaleDelta => 0.03;
    public double SupportedHeaderTranslationRatio => 0.015;
    public double HeaderFitResidualRatio => 0.005;
    public double HeaderVerticalPositionToleranceRatio => 0.015;
    public double SummaryLabelHorizontalTolerancePoints => 1.0;
    /// <summary>Top of the repeated company footer, measured from the local return-order reports.</summary>
    public double FooterTopBoundaryPoints => 23.8;
    /// <summary>Extent below the totals-label row, checked against the anonymized red reference masks.</summary>
    public double TotalsMaskDepthBelowLabelsPoints => 32.0;
    public double FinancialMaskPaddingPoints => 2.0;
    public double FinancialColumnHorizontalPaddingPoints => 6.0;
    public double FinancialColumnBottomPaddingPoints => 14.0;
    public double FooterTopBoundary(double pageHeightPoints) =>
        FooterTopBoundaryPoints * pageHeightPoints / PageHeightPoints;
    public double ExpectedTableHeaderTop(double pageHeightPoints) =>
        TableHeaderPositions.Values.Max(position => position.Top) * pageHeightPoints / PageHeightPoints;
    public double TotalsMaskDepthBelowLabels(double pageHeightPoints) =>
        TotalsMaskDepthBelowLabelsPoints * pageHeightPoints / PageHeightPoints;
    public IReadOnlyDictionary<string, ExpectedLabelPosition> TableHeaderPositions => ExpectedTableHeaders;
    public IReadOnlyDictionary<string, ExpectedLabelPosition> FinancialSummaryLabelPositions => ExpectedSummaryLabels;

    public IReadOnlyDictionary<string, string> FixedLabelAliases { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["indkøbsordre"] = "Indkøbsordre",
            ["returordre"] = "Returordre",
            ["linjenummer"] = "Linjenummer",
            ["varenummer"] = "Varenummer",
            ["beskrivelse"] = "Beskrivelse",
            ["levering"] = "Levering",
            ["antal"] = "Antal",
            ["enhed"] = "Enhed",
            ["enhedspris"] = "Enhedspris",
            ["beløb"] = "Beløb",
            ["valuta"] = "Valuta",
            ["subtotal"] = "Subtotal",
            ["slutrabat"] = "Slutrabat",
            ["rabat"] = "Rabat",
            ["gebyr"] = "Gebyr",
            ["gebyrer"] = "Gebyrer",
            ["nettobeløb"] = "Nettobeløb",
            ["moms"] = "Moms",
            ["afrunding"] = "Afrunding"
        };

    public IReadOnlySet<string> FinancialSummaryLabels { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Valuta", "Subtotal", "Subtotalbeløb for salg", "Slutrabat", "Rabat", "Gebyr", "Gebyrer",
        "Nettobeløb", "Moms", "Afrunding", "I alt"
    };

    public IReadOnlySet<string> RequiredFinancialSummaryLabels { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Valuta", "Subtotalbeløb for salg", "Slutrabat", "Gebyrer", "Nettobeløb", "Moms", "Afrunding", "I alt"
    };

    public bool MatchesPageGeometry(
        double widthPoints,
        double heightPoints,
        int rotationDegrees,
        DiagnosticBounds mediaBox,
        DiagnosticBounds cropBox) =>
        rotationDegrees == PageRotationDegrees &&
        IsSupportedPageSize(widthPoints, heightPoints) &&
        MatchesPageExtent(mediaBox, widthPoints, heightPoints) &&
        MatchesPageExtent(cropBox, widthPoints, heightPoints);

    public bool IsSupportedPageSize(double widthPoints, double heightPoints)
    {
        if (widthPoints <= 0 || heightPoints <= 0 ||
            !double.IsFinite(widthPoints) || !double.IsFinite(heightPoints))
        {
            return false;
        }

        var widthScale = widthPoints / PageWidthPoints;
        var heightScale = heightPoints / PageHeightPoints;
        var aspectScale = widthScale / heightScale;
        return Math.Abs(widthScale - 1) <= SupportedPageScaleDelta &&
               Math.Abs(heightScale - 1) <= SupportedPageScaleDelta &&
               Math.Abs(aspectScale - 1) <= 0.005;
    }

    public bool MatchesFinancialSummaryLabel(string label, DiagnosticBounds bounds) =>
        FinancialSummaryLabelPositions.TryGetValue(label, out var expected) &&
        Matches(expected, bounds, SummaryLabelHorizontalTolerancePoints);

    private static bool Matches(
        ExpectedLabelPosition expected,
        DiagnosticBounds actual,
        double tolerance) =>
        Math.Abs(actual.Left - expected.Left) <= tolerance &&
        Math.Abs(actual.Right - expected.Right) <= tolerance &&
        (!expected.CheckVertical ||
         (Math.Abs(actual.Bottom - expected.Bottom) <= tolerance &&
          Math.Abs(actual.Top - expected.Top) <= tolerance));

    private bool MatchesPageExtent(DiagnosticBounds actual, double width, double height) =>
        Math.Abs(actual.Left) <= GeometryTolerancePoints &&
        Math.Abs(actual.Bottom) <= GeometryTolerancePoints &&
        Math.Abs(actual.Right - width) <= GeometryTolerancePoints &&
        Math.Abs(actual.Top - height) <= GeometryTolerancePoints;
}

public sealed record ExpectedLabelPosition(
    double Left,
    double Right,
    double Bottom,
    double Top,
    bool CheckVertical)
{
    public double CenterX => (Left + Right) / 2;
}
