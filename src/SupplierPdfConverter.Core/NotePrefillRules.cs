namespace SupplierPdfConverter.Core;

/// <summary>Centralized suffix rules for initial supplier note text.</summary>
public static class NotePrefillRules
{
    private static readonly IReadOnlyDictionary<string, string> TextByItemNumberSuffix =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["111"] = "Beech, Color no defect, Raw.",
            ["110"] = "Beech, Light steamed, Raw."
        };

    public static string GetTextForItemNumber(string itemNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemNumber);

        foreach (var (suffix, text) in TextByItemNumberSuffix)
        {
            if (itemNumber.EndsWith(suffix, StringComparison.Ordinal))
            {
                return text;
            }
        }

        return string.Empty;
    }
}
