using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CatalogSearch.Catalog;

namespace CatalogSearch.Chat;

/// <summary>
/// Stands in for a real model, so the chat runs without credentials or cost. It recognizes a fixed list of
/// English and Spanish words and follows the same protocol: it calls the tools and answers from their results.
/// Each question is read on its own, without the previous ones.
/// </summary>
public sealed class SimulatedChatModel : IChatModel
{
    private const int MaxStockChecks = 3;

    private static readonly (string Value, string Pattern)[] Categories =
    [
        ("jackets", "jackets?|coats?|camperas?|chaquetas?|abrigos?"),
        ("running-shoes", "(running )?shoes?|sneakers?|zapatillas?"),
        ("boots", "boots?|botas?"),
        ("t-shirts", "t[ -]?shirts?|tees?|remeras?|camisetas?"),
        ("pants", "pants?|trousers|pantalon(es)?"),
        ("backpacks", "backpacks?|mochilas?"),
        ("hats", "hats?|caps?|gorr[oa]s?|sombreros?"),
        ("socks", "socks?|medias|calcetines"),
    ];

    private static readonly (string Value, string Pattern)[] Colors =
    [
        ("black", "black|negr[oa]s?"), ("blue", "blue|azul(es)?"), ("red", "red|roj[oa]s?"),
        ("green", "green|verdes?"), ("gray", "gr[ae]y|gris(es)?"), ("white", "white|blanc[oa]s?"),
        ("yellow", "yellow|amarill[oa]s?"), ("orange", "orange|naranjas?"),
    ];

    private const string Number = @"(?:usd |us)?\$? ?(\d+(?:\.\d{1,2})?)";

    private const string SpanishWords =
        "el|la|los|las|de|un|una|algo|que|para|con|sin|en|menos|hasta|talle|talla|hola|quiero|busco|necesito|cual|"
        + "camperas?|chaquetas?|abrigos?|zapatillas?|botas?|remeras?|camisetas?|pantalon(es)?|mochilas?|gorr[oa]s?|"
        + "sombreros?|medias|calcetines|impermeables?|disponibles?|regalo";

    public string Name => "simulated";

    public bool IsSimulated => true;

    public Task<ModelTurn> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken) =>
        Task.FromResult(Complete(messages));

    private static ModelTurn Complete(IReadOnlyList<ChatMessage> messages)
    {
        var start = messages.ToList().FindLastIndex(m => m is UserMessage);
        var query = Query.Parse(((UserMessage)messages[start]).Text);
        var results = messages.Skip(start + 1).OfType<ToolResultsMessage>().ToList();

        // It keeps no state, like the real API: the results already in the conversation tell which step comes next.
        if (results.Count == 0)
        {
            return query.Filters == new SearchInput()
                ? ModelTurn.Final(WithoutFilters(query))
                : ModelTurn.CallTools(Call("search", CatalogTools.SearchProducts, query.Filters));
        }

        var search = results[0].Results[0];
        if (search.IsError)
        {
            return ModelTurn.Final((query.Spanish ? "No pude hacer esa búsqueda: " : "I could not run that search: ") + search.Content);
        }

        var found = JsonSerializer.Deserialize<SearchOutput>(search.Content, CatalogTools.JsonOptions)!;
        if (query is { AsksAvailability: true, Filters.Size: { } size } && found.Products.Count > 0)
        {
            var toCheck = found.Products.Take(MaxStockChecks).ToList();
            return results.Count == 1
                ? ModelTurn.CallTools([.. toCheck.Select(p =>
                    Call($"stock-{p.Id}", CatalogTools.CheckStock, new CheckStockInput(p.Id, size)))])
                : ModelTurn.Final(Availability(query, size, toCheck, results[1]), [.. toCheck.Select(p => p.Id)]);
        }

        return ModelTurn.Final(Summary(query, found), [.. found.Products.Select(p => p.Id)]);
    }

    private static ToolCall Call<T>(string id, string name, T input) =>
        new(id, name, JsonSerializer.SerializeToElement(input, CatalogTools.JsonOptions));

    private static string WithoutFilters(Query query) => (query.IsVague, query.Spanish) switch
    {
        (true, true) => "¡Claro! ¿Qué tipo de producto buscás? Tengo camperas, zapatillas, botas, remeras, pantalones, mochilas, gorros y medias. También podés decirme un precio máximo o un color.",
        (true, false) => "Happy to help! What kind of product are you after? I have jackets, running shoes, boots, t-shirts, pants, backpacks, hats and socks. A maximum price or a color helps too.",
        (false, true) => "Solo puedo ayudarte a buscar productos de este catálogo. Probá con algo como \"campera impermeable hasta 80 dólares\".",
        (false, false) => "I can only help you find products in this catalog. Try something like \"waterproof jacket under 80 dollars\".",
    };

    private static string Summary(Query query, SearchOutput found)
    {
        if (found.TotalMatches == 0)
        {
            return query.Spanish
                ? "No encontré productos con esas características. Probá con otro color, talle o precio."
                : "I found no products like that. Try another color, size or price.";
        }

        var cheapest = found.Products[0];
        var price = cheapest.Price.ToString("0.00", CultureInfo.InvariantCulture);
        return (found.TotalMatches, query.Spanish) switch
        {
            (1, true) => $"Encontré un producto: {cheapest.Name}, a ${price}.",
            (1, false) => $"I found one product: {cheapest.Name}, at ${price}.",
            (var total, true) => $"Encontré {total} productos. El más barato es {cheapest.Name}, a ${price}.",
            var (total, _) => $"I found {total} products. The cheapest is {cheapest.Name}, at ${price}.",
        };
    }

    private static string Availability(
        Query query, string size, IReadOnlyList<ProductOutput> products, ToolResultsMessage results)
    {
        var available = products.Zip(results.Results)
            .Select(pair => (pair.First.Name, Units: JsonSerializer.Deserialize<StockCheck>(
                pair.Second.Content, CatalogTools.JsonOptions)!.Quantity))
            .Where(p => p.Units > 0)
            .Select(p => query.Spanish ? $"{p.Name} ({p.Units} unidades)" : $"{p.Name} ({p.Units} units)")
            .ToList();

        return (available.Count, query.Spanish) switch
        {
            (0, true) => $"No queda stock en talle {size}.",
            (0, false) => $"There is no stock left in size {size}.",
            (_, true) => $"Sí, hay stock en talle {size}: {string.Join(", ", available)}.",
            (_, false) => $"Yes, there is stock in size {size}: {string.Join(", ", available)}.",
        };
    }

    private sealed record Query(SearchInput Filters, bool AsksAvailability, bool IsVague, bool Spanish)
    {
        public static Query Parse(string question)
        {
            var text = Normalize(question);
            var between = Regex.Match(text, $@"\b(?:between|entre) {Number} (?:and|y) {Number}");
            var filters = new SearchInput(
                Category: FirstMatch(text, Categories),
                Color: FirstMatch(text, Colors),
                Size: Capture(text, @"\b(?:size|talle|talla|numero) (xxl|xl|s|m|l|\d{2})\b")?.ToUpperInvariant(),
                MinPrice: between.Success
                    ? ToPrice(between.Groups[1].Value)
                    : ToPrice(Capture(text, $@"\b(?:over|above|more than|from|mas de|desde) {Number}")),
                MaxPrice: between.Success
                    ? ToPrice(between.Groups[2].Value)
                    : ToPrice(Capture(text, $@"\b(?:under|below|up to|less than|max|maximo|menos de|hasta) {Number}")),
                Waterproof: Has(text, "(not|non|no) (waterproof|impermeables?)") ? false
                    : Has(text, "waterproof|impermeables?") ? true : null,
                InStockOnly: Has(text, "(in|en|con) stock") ? true : null);

            return new Query(
                filters,
                AsksAvailability: Has(text, "available|availability|disponibles?|disponibilidad"),
                IsVague: Has(text, "something|gift|present|recommend|algo|regalo|regalar|recomend[a-z]+"),
                Spanish: Has(text, SpanishWords));
        }

        /// <summary>Lower case, single spaces and no accents.</summary>
        private static string Normalize(string text)
        {
            var letters = text.ToLowerInvariant().Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
            return Regex.Replace(string.Concat(letters), @"[\s-]+", " ").Trim();
        }

        private static bool Has(string text, string pattern) => Regex.IsMatch(text, $@"\b(?:{pattern})\b");

        private static string? FirstMatch(string text, (string Value, string Pattern)[] options) =>
            options.FirstOrDefault(o => Has(text, o.Pattern)).Value;

        private static string? Capture(string text, string pattern) =>
            Regex.Match(text, pattern) is { Success: true } match ? match.Groups[1].Value : null;

        private static decimal? ToPrice(string? value) =>
            decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) ? price : null;
    }
}
