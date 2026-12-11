using SupplierPdfConverter.Core;

namespace SupplierPdfConverter.App.ViewModels;

public sealed class NoteFieldViewModel(NoteFieldPlacement placement, double pageWidth, double pageHeight)
{
    public string OrderLineId { get; } = placement.OrderLineId;
    public NoteFieldPlacement Placement { get; } = placement;
    public double LeftPixels { get; } = placement.Left * pageWidth;
    public double TopPixels { get; } = placement.Top * pageHeight;
    public double WidthPixels { get; } = placement.Width * pageWidth;
    public double HeightPixels { get; } = placement.Height * pageHeight;
    public double FontSizePixels { get; } = placement.Height * pageHeight * 0.24;

    public string Text { get; set; } = placement.InitialText;
}
