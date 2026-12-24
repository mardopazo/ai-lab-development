namespace CatalogSearch.Catalog;

internal static class CriteriaValidator
{
    /// <exception cref="ArgumentException">A filter has a value the catalog cannot match.</exception>
    public static void Validate(SearchCriteria c, IReadOnlyList<string> categories, IReadOnlyList<string> colors)
    {
        // An unknown category or color would silently return nothing; the message lists the valid
        // values so the caller (a person or a model) can correct the request.
        RequireKnown("category", c.Category, categories);
        RequireKnown("color", c.Color, colors);

        if (c.MinPrice < 0 || c.MaxPrice < 0)
        {
            throw new ArgumentException("Prices cannot be negative.");
        }

        if (c.MinPrice > c.MaxPrice)
        {
            throw new ArgumentException("The minimum price is greater than the maximum price.");
        }

        if (c.Limit is < 1 or > SearchCriteria.MaxLimit)
        {
            throw new ArgumentException($"The limit must be between 1 and {SearchCriteria.MaxLimit}.");
        }
    }

    private static void RequireKnown(string field, string? value, IReadOnlyList<string> known)
    {
        if (!string.IsNullOrWhiteSpace(value) && !known.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Unknown {field} '{value}'. Valid values: {string.Join(", ", known)}.");
        }
    }
}
