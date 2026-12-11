using System.Collections.ObjectModel;
using SupplierPdfConverter.Core;
using SupplierPdfConverter.Core.Processing;

namespace SupplierPdfConverter.App.ViewModels;

public sealed class EditorViewModel(IEnumerable<PreviewPage> pages)
{
    public ObservableCollection<PagePreviewViewModel> Pages { get; } =
        new(pages.Select(page => new PagePreviewViewModel(page)));

    public IReadOnlyList<SupplierNoteInput> GetNotes() => Pages
        .SelectMany(page => page.NoteFields.Select(field => new SupplierNoteInput(page.PageNumber, field.Placement, field.Text)))
        .ToArray();
}
