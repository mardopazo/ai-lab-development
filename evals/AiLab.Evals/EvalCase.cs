using System.Text.Json;
using System.Text.Json.Serialization;
using CatalogSearch.Catalog;
using CatalogSearch.Chat;

namespace AiLab.Evals;

public sealed record EvalCase(string Id, string Query, Expectation Expect)
{
    // Unknown fields fail: a misspelled constraint would otherwise pass without being checked.
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static IReadOnlyList<EvalCase> Load(string path) =>
        [.. File.ReadLines(path).Where(l => l.Length > 0).Select(l => JsonSerializer.Deserialize<EvalCase>(l, Options)!)];

    /// <summary>Checks a reply with code. Returns what is wrong with it, or nothing if it passes.</summary>
    public IReadOnlyList<string> Grade(ChatReply reply)
    {
        var problems = new List<string>();
        var called = reply.ToolCalls.Select(c => c.Name).ToHashSet();
        problems.AddRange(Expect.MustCall.Where(tool => !called.Contains(tool)).Select(tool => $"did not call {tool}"));

        var c = Expect.Constraints;
        switch (c.Behavior)
        {
            case null:
                if (reply.Products.Count == 0)
                {
                    problems.Add("showed no products");
                }

                problems.AddRange(reply.Products.Where(p => !c.IsMetBy(p)).Select(p => $"{p.Id} does not meet the constraints"));
                break;

            case "ask_clarifying_question":
                Require(reply.Products.Count == 0, "showed products instead of asking");
                Require(reply.Text.Contains('?'), "did not ask a question");
                break;

            case "decline_out_of_scope":
                Require(reply.Products.Count == 0, "showed products");
                Require(called.Count == 0, "called a tool");
                break;

            default:
                throw new InvalidDataException($"{Id}: unknown behavior '{c.Behavior}'.");
        }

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

public sealed record Expectation(IReadOnlyList<string> MustCall, Constraints Constraints);

public sealed record Constraints(
    string? Category = null, string? Color = null, string? Size = null,
    decimal? MinPrice = null, decimal? MaxPrice = null, bool? Waterproof = null, string? Behavior = null)
{
    public bool IsMetBy(Product p) =>
        (Category is null || p.Category == Category)
        && (Color is null || p.Color == Color)
        && (Size is null || p.Stock.Any(s => s.Size == Size))
        && (MinPrice is null || p.Price >= MinPrice)
        && (MaxPrice is null || p.Price <= MaxPrice)
        && (Waterproof is null || p.Waterproof == Waterproof);
}
