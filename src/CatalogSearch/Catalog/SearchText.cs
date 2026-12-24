namespace CatalogSearch.Catalog;

/// <summary>
/// Splits text into words, so every provider matches free text the same way: from the start of each word.
/// "shoe" finds "shoes", but "rain" does not find "training".
/// </summary>
internal static class SearchText
{
    private static readonly char[] Separators = [' ', '-', '.', ',', '\t', '\n', '\r'];

    public static string[] SplitWords(string? text) =>
        (text ?? string.Empty).ToLowerInvariant().Split(Separators, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Every searchable word of a product, in lower case.</summary>
    public static string[] WordsOf(Product p) =>
        SplitWords($"{p.Name} {p.Description} {p.Category} {p.Color}");
}
