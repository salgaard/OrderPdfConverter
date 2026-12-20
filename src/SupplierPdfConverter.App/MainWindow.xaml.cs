using System.Windows;
using Microsoft.Win32;
using SupplierPdfConverter.App.ViewModels;

namespace SupplierPdfConverter.App;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Vælg en PDF",
            Filter = "PDF-filer (*.pdf)|*.pdf",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.OpenPdf(dialog.FileName);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Gem leverandør-PDF",
            Filter = "PDF-filer (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = _viewModel.SuggestedOutputFileName
        };

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.SaveSupplierPdf(dialog.FileName);
        }
    }

    private void Window_PreviewDragOver(object sender, DragEventArgs e) =>
        SetDropEffect(e);

    private void DropZone_PreviewDragOver(object sender, DragEventArgs e) =>
        SetDropEffect(e);

    private void SetDropEffect(DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } files)
        {
            _viewModel.OpenPdf(string.Empty);
            e.Handled = true;
            return;
        }

        _viewModel.OpenPdf(files[0]);
        e.Handled = true;
    }

    private void Back_Click(object sender, RoutedEventArgs e) =>
        _viewModel.ReturnToImport();

}
