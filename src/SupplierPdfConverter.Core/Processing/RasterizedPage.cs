using SkiaSharp;

namespace SupplierPdfConverter.Core.Processing;

/// <summary>A rendered page and its verified physical dimensions.</summary>
public sealed class RasterizedPage(SKBitmap image, double widthPoints, double heightPoints) : IDisposable
{
    public SKBitmap Image { get; } = image ?? throw new ArgumentNullException(nameof(image));
    public double WidthPoints { get; } = widthPoints > 0 ? widthPoints : throw new ArgumentOutOfRangeException(nameof(widthPoints));
    public double HeightPoints { get; } = heightPoints > 0 ? heightPoints : throw new ArgumentOutOfRangeException(nameof(heightPoints));

    public void Dispose() => Image.Dispose();
}
