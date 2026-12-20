using SupplierPdfConverter.Core;

namespace SupplierPdfConverter.App.ViewModels;

public sealed class NoteFieldViewModel(NoteFieldPlacement placement, double pageWidth, double pageHeight)
{
    public string OrderLineId { get; } = placement.OrderLineId;
    public NoteFieldPlacement Placement { get; } = placement;
    public double Left { get; } = placement.Left * pageWidth;
    public double Top { get; } = placement.Top * pageHeight;
    public double Width { get; } = placement.Width * pageWidth;
    public double Height { get; } = placement.Height * pageHeight;
    public double FontSize { get; } = placement.Height * pageHeight * 0.24;

    public string Text { get; set; } = placement.InitialText;
}
