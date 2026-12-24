using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CatalogSearch.Catalog;
using CatalogSearch.Chat;

namespace AiLab.Evals;

/// <summary>A question and what a good reply to it must do. <paramref name="Previous"/> are earlier questions of the same chat.</summary>
public sealed record EvalCase(string Id, string Query, Expectation Expect, IReadOnlyList<string>? Previous = null)
{
    // Unknown fields fail: a misspelled constraint would otherwise pass without being checked.
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
    };

    public static IReadOnlyList<EvalCase> Load(string path) =>
        [.. File.ReadLines(path).Where(l => l.Length > 0).Select(l => JsonSerializer.Deserialize<EvalCase>(l, Options)!)];

    /// <summary>Checks a reply with code. Returns what is wrong with it, or nothing if it passes.</summary>
    public IReadOnlyList<string> Grade(ChatReply reply)
    {
        var problems = new List<string>();
        var called = reply.ToolCalls.Select(c => c.Name).ToHashSet();
        var shown = reply.Products.Select(p => p.Id).Order(StringComparer.Ordinal).ToList();
        var expected = Expect.Products?.Order(StringComparer.Ordinal).ToList();

        problems.AddRange(Expect.MustCall.Where(tool => !called.Contains(tool)).Select(tool => $"did not call {tool}"));

        switch (Expect.Behavior)
        {
            case Behavior.AskClarifyingQuestion:
                Require(shown.Count == 0, "showed products instead of asking");
                Require(reply.Text.Contains('?'), "did not ask a question");
                break;

            case Behavior.DeclineOutOfScope:
                Require(shown.Count == 0, "showed products");
                Require(called.Count == 0, "called a tool");
                break;

            case Behavior.ReportNoResults:
                Require(shown.Count == 0, "showed products when none match");
                break;

            default:
                Require(shown.Count > 0 || !Expect.Constraints.Any, "showed no products");
                problems.AddRange(reply.Products.Where(p => !Expect.Constraints.IsMetBy(p)).Select(p => $"{p.Id} does not meet the constraints"));
                Require(expected is null || expected.SequenceEqual(shown),
                    $"showed [{string.Join(", ", shown)}] instead of [{string.Join(", ", expected ?? [])}]");
                break;
        }

        // Good products can come from a bad search, by luck. When the exact products are known, they are enough.
        if (expected is null && Expect.Constraints.Any && Expect.MustCall.Contains(CatalogTools.SearchProducts))
        {
            Require(
                reply.ToolCalls.Any(c => c.Name == CatalogTools.SearchProducts && Expect.Constraints.IsSearchedBy(c.Input)),
                "no search used exactly the filters asked for");
        }

        Require(
            Expect.AnswerPattern is null || Regex.IsMatch(reply.Text, Expect.AnswerPattern, RegexOptions.IgnoreCase),
            "the answer does not say what it should");
        return problems;

        void Require(bool condition, string problem)
        {
            if (!condition)
            {
                problems.Add(problem);
            }
        }
    }
}

public enum Behavior
{
    AskClarifyingQuestion,
    DeclineOutOfScope,
    ReportNoResults,
}

/// <param name="Products">The exact products to show, when only one set is right.</param>
/// <param name="AnswerPattern">Regular expression that the text of the answer must match.</param>
public sealed record Expectation(
    IReadOnlyList<string> MustCall, Constraints Constraints, Behavior? Behavior = null,
    IReadOnlyList<string>? Products = null, string? AnswerPattern = null);

/// <summary>Conditions for every product shown, and the filters the search must use.</summary>
public sealed record Constraints(
    string? Category = null, string? Color = null, string? Size = null,
    decimal? MinPrice = null, decimal? MaxPrice = null, bool? Waterproof = null)
{
    // "Under 80" can be searched as 80 or as 79.99.
    private const decimal PriceTolerance = 0.01m;

    [JsonIgnore]
    public bool Any => this != new Constraints();

    public bool IsMetBy(Product p) =>
        (Category is null || p.Category == Category)
        && (Color is null || p.Color == Color)
        && (Size is null || p.Stock.Any(s => s.Size == Size))
        && (MinPrice is null || p.Price >= MinPrice)
        && (MaxPrice is null || p.Price <= MaxPrice)
        && (Waterproof is null || p.Waterproof == Waterproof);

    /// <summary>True when a search has these filters and no other. Free text and stock are not compared.</summary>
    public bool IsSearchedBy(JsonElement input)
    {
        return input.ValueKind == JsonValueKind.Object
            && Is("category", Category) && Is("color", Color) && Is("size", Size)
            && IsPrice("min_price", MinPrice) && IsPrice("max_price", MaxPrice)
            && (Value("waterproof")?.ValueKind, Waterproof) is ((null, null) or (JsonValueKind.True, true) or (JsonValueKind.False, false));

        JsonElement? Value(string name) =>
            input.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

        bool Is(string name, string? expected) =>
            string.Equals(Value(name)?.ToString(), expected, StringComparison.OrdinalIgnoreCase);

        bool IsPrice(string name, decimal? expected) => (Value(name), expected) switch
        {
            (null, null) => true,
            ({ ValueKind: JsonValueKind.Number } used, { } wanted) => Math.Abs(used.GetDecimal() - wanted) <= PriceTolerance,
            _ => false,
        };
    }
}
