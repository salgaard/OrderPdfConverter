using System.IO;
using System.Windows.Media.Imaging;
using SupplierPdfConverter.Core;

namespace SupplierPdfConverter.App.ViewModels;

public sealed class PagePreviewViewModel
{
    public PagePreviewViewModel(PreviewPage page)
    {
        PageNumber = page.PageNumber;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(Path.GetFullPath(page.ImagePath));
        image.EndInit();
        image.Freeze();

        if (image.PixelWidth != page.WidthPixels || image.PixelHeight != page.HeightPixels)
        {
            throw new InvalidDataException("Preview image dimensions do not match the page model.");
        }

        PageImage = image;
        WidthPixels = image.PixelWidth;
        HeightPixels = image.PixelHeight;
        NoteFields = page.NoteFields
            .Select(field => new NoteFieldViewModel(field, WidthPixels, HeightPixels))
            .ToArray();
    }

    public int PageNumber { get; }
    public double WidthPixels { get; }
    public double HeightPixels { get; }
    public BitmapSource PageImage { get; }
    public IReadOnlyList<NoteFieldViewModel> NoteFields { get; }
}
