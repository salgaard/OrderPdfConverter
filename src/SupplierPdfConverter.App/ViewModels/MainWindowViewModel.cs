using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using SupplierPdfConverter.Core.Processing;

namespace SupplierPdfConverter.App.ViewModels;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private string _statusMessage = string.Empty;
    private bool _isError;
    private bool _isWarning;
    private PreparedSupplierPreview? _preparedPreview;
    private string? _sourcePath;

    public event PropertyChangedEventHandler? PropertyChanged;

    public EditorViewModel? Editor { get; private set; }
    public bool IsEditorActive => Editor is not null;
    public bool IsBusy { get; private set; }
    public bool IsExportSafe => _preparedPreview?.IsExportSafe == true;
    public bool CanSave => _sourcePath is not null && Editor is not null && !IsBusy;
    public string SuggestedOutputFileName => _sourcePath is null
        ? "supplier.pdf"
        : $"{Path.GetFileNameWithoutExtension(_sourcePath)}_supplier.pdf";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetField(ref _statusMessage, value);
    }

    public bool IsError
    {
        get => _isError;
        private set => SetField(ref _isError, value);
    }

    public bool IsWarning
    {
        get => _isWarning;
        private set => SetField(ref _isWarning, value);
    }

    public void OpenPdf(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("Vælg en PDF-fil.", isError: true);
            return;
        }

        if (!File.Exists(path))
        {
            SetStatus("PDF-filen blev ikke fundet.", isError: true);
            return;
        }

        try
        {
            ClearPreparedPreview();
            IsBusy = true;
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(CanSave));
            SetStatus("Kontrollerer dokumentlayout og opretter leverandørvisning...");
            _preparedPreview = new SupplierPreviewService().Prepare(path);
            _sourcePath = Path.GetFullPath(path);
            Editor = new EditorViewModel(_preparedPreview.Pages);
            OnPropertyChanged(nameof(Editor));
            OnPropertyChanged(nameof(IsEditorActive));
            OnPropertyChanged(nameof(IsExportSafe));
            OnPropertyChanged(nameof(CanSave));
            SetStatus(_preparedPreview.IsExportSafe
                ? "Leverandørvisning klar. Noter kan redigeres direkte i dokumentet."
                : _preparedPreview.CanPlaceNotes
                    ? "Advarsel: brede redigeringsmasker bruges. Kontrollér siderne; noter kan stadig tilføjes, og du kan gemme PDF'en."
                    : "Advarsel: layout eller noteplacering kunne ikke verificeres. Notefelter er deaktiveret; kontrollér siderne, og du kan stadig gemme PDF'en.",
                isWarning: !_preparedPreview.IsExportSafe);
        }
        catch
        {
            ClearPreparedPreview();
            SetStatus("Dokumentets layout kunne ikke verificeres sikkert. Ingen fil blev ændret eller gemt.", isError: true);
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(CanSave));
        }
    }

    public bool SaveSupplierPdf(string destinationPath)
    {
        if (_sourcePath is null || Editor is null)
        {
            SetStatus("Indlæs en PDF, før du gemmer.", isWarning: true);
            return false;
        }

        try
        {
            var reviewWarning = !IsExportSafe;
            var exportHasWarning = new SupplierExportService().Export(
                _sourcePath,
                destinationPath,
                Editor.GetNotes(),
                reviewWarning,
                _preparedPreview?.CanPlaceNotes == true);
            if (exportHasWarning)
            {
                SetStatus("PDF gemt med advarsel. Kontrollér alle sider manuelt før brug.", isWarning: true);
                return true;
            }
            SetStatus("Leverandør-PDF gemt.");
            return true;
        }
        catch
        {
            SetStatus("PDF'en kunne ikke gemmes sikkert. Kilden er uændret, og der blev ikke oprettet en gyldig eksport.", isError: true);
            return false;
        }
    }

    public void ReturnToImport()
    {
        ClearPreparedPreview();
        Editor = null;
        OnPropertyChanged(nameof(Editor));
        OnPropertyChanged(nameof(IsEditorActive));
        SetStatus(string.Empty);
    }

    private void ClearPreparedPreview()
    {
        if (_preparedPreview is not null)
        {
            try { Directory.Delete(_preparedPreview.TemporaryDirectory, recursive: true); } catch { }
            _preparedPreview = null;
            OnPropertyChanged(nameof(IsExportSafe));
        }

        _sourcePath = null;
        OnPropertyChanged(nameof(CanSave));
    }

    private void SetStatus(string message, bool isError = false, bool isWarning = false)
    {
        StatusMessage = message;
        IsError = isError;
        IsWarning = isWarning;
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
