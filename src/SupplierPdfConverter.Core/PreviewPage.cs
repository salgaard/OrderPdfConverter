namespace SupplierPdfConverter.Core;

/// <summary>
/// A rendered page prepared by the verified document pipeline. Coordinates for note fields
/// are normalized to the image bounds and must come from layout analysis, never guessed.
/// </summary>
public sealed class PreviewPage
{
    public PreviewPage(
        int pageNumber,
        double widthPixels,
        double heightPixels,
        string imagePath,
        IReadOnlyList<NoteFieldPlacement> noteFields)
    {
        if (pageNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber));
        }

        if (!double.IsFinite(widthPixels) || widthPixels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(widthPixels));
        }

        if (!double.IsFinite(heightPixels) || heightPixels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(heightPixels));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        ArgumentNullException.ThrowIfNull(noteFields);

        if (noteFields.Any(field => !field.FitsWithinPage))
        {
            throw new ArgumentException("Every note field must fit within its page.", nameof(noteFields));
        }

        PageNumber = pageNumber;
        WidthPixels = widthPixels;
        HeightPixels = heightPixels;
        ImagePath = imagePath;
        NoteFields = noteFields;
    }

    public int PageNumber { get; }
    public double WidthPixels { get; }
    public double HeightPixels { get; }
    public string ImagePath { get; }
    public IReadOnlyList<NoteFieldPlacement> NoteFields { get; }
}

/// <summary>Normalized note bounds associated with a detected order line.</summary>
public sealed record NoteFieldPlacement(
    string OrderLineId,
    double Left,
    double Top,
    double Width,
    double Height,
    string InitialText = "")
{
    public bool FitsWithinPage =>
        !string.IsNullOrWhiteSpace(OrderLineId) &&
        double.IsFinite(Left) && double.IsFinite(Top) &&
        double.IsFinite(Width) && double.IsFinite(Height) &&
        Left >= 0 && Top >= 0 && Width > 0 && Height > 0 &&
        Left + Width <= 1 && Top + Height <= 1;
}
