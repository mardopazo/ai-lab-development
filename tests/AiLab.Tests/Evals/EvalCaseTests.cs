using System.Text.Json;
using AiLab.Evals;
using CatalogSearch.Catalog;
using CatalogSearch.Chat;

namespace AiLab.Tests.Evals;

public class EvalCaseTests
{
    private static readonly Product Jacket =
        new("J-1", "Jacket", "jackets", "red", 80m, true, "Test.", [new SizeStock("M", 0)]);

    private static ChatReply Reply(string text, Product[] products, params string[] tools) =>
        new(text, products, [.. tools.Select(t => new ToolCall("1", t, default))], TokenUsage.None);

    private static ChatReply Searched(string input, params Product[] products) =>
        new("Here", products, [new ToolCall("1", "search_products", JsonDocument.Parse(input).RootElement)], TokenUsage.None);

    private static EvalCase Behaves(Behavior behavior) =>
        new("t1", "query", new Expectation([], new Constraints(), behavior));

    private static EvalCase Case(Constraints constraints, params string[] mustCall) =>
        new("t1", "query", new Expectation(mustCall, constraints));

    private static readonly Constraints AllMet = new("jackets", "red", "M", 80m, 80m, true);

    [Fact]
    public void Grade_EverythingMet_HasNoProblems()
    {
        const string input = """{"category":"jackets","color":"red","size":"m","min_price":80,"max_price":79.99,"waterproof":true,"in_stock_only":true}""";

        Assert.Empty(Case(AllMet, "search_products").Grade(Searched(input, Jacket)));
    }

    public static TheoryData<Constraints> OneNotMet =>
    [
        AllMet with { Category = "boots" }, AllMet with { Color = "blue" }, AllMet with { Size = "L" },
        AllMet with { MinPrice = 81m }, AllMet with { MaxPrice = 79m }, AllMet with { Waterproof = false },
    ];

    [Theory]
    [MemberData(nameof(OneNotMet))]
    public void Grade_ProductOutsideOneConstraint_Fails(Constraints constraints)
    {
        Assert.Single(Case(constraints).Grade(Reply("Here", [Jacket])));
    }

    [Fact]
    public void Grade_MissingToolAndNoProducts_ReportsBoth()
    {
        Assert.Equal(
            ["did not call check_stock", "showed no products"],
            Case(new Constraints("jackets"), "check_stock").Grade(Reply("Nothing", [], "search_products")));
    }

    [Theory]
    [InlineData(Behavior.AskClarifyingQuestion, "What for?", 0)]
    [InlineData(Behavior.AskClarifyingQuestion, "Sure.", 1)]
    [InlineData(Behavior.DeclineOutOfScope, "I cannot help with that.", 0)]
    [InlineData(Behavior.ReportNoResults, "Nothing matches.", 0)]
    public void Grade_Behavior_ChecksTheAnswer(Behavior behavior, string text, int problems)
    {
        Assert.Equal(problems, Behaves(behavior).Grade(Reply(text, [])).Count);
    }

    [Theory]
    [InlineData(Behavior.AskClarifyingQuestion)]
    [InlineData(Behavior.DeclineOutOfScope)]
    [InlineData(Behavior.ReportNoResults)]
    public void Grade_BehaviorButProductsShown_Fails(Behavior behavior)
    {
        Assert.NotEmpty(Behaves(behavior).Grade(Reply("This one?", [Jacket], "search_products")));
    }

    [Theory]
    [InlineData("""{"category":"jackets"}""")] // the price is missing
    [InlineData("""{"category":"jackets","max_price":80,"color":"red"}""")] // nobody asked for a color
    [InlineData("""{"category":"jackets","max_price":70}""")]
    [InlineData("""{"category":"jackets","max_price":"80"}""")]
    [InlineData("""{"category":"jackets","max_price":80,"waterproof":false}""")]
    public void Grade_RightProductsFromTheWrongSearch_Fails(string input)
    {
        var item = Case(new Constraints("jackets", MaxPrice: 80m), "search_products");

        Assert.Equal(["no search used exactly the filters asked for"], item.Grade(Searched(input, Jacket)));
    }

    [Theory]
    [InlineData("J-1", 0)]
    [InlineData("J-2", 1)]
    public void Grade_ExactProducts_ComparesThem(string expected, int problems)
    {
        var item = new EvalCase("t1", "query", new Expectation([], new Constraints("jackets"), Products: [expected]));

        Assert.Equal(problems, item.Grade(Reply("Here", [Jacket])).Count);
    }

    [Theory]
    [InlineData("It is SOLD OUT.", 0)]
    [InlineData("Yes, we have it.", 1)]
    public void Grade_AnswerPattern_ChecksTheText(string text, int problems)
    {
        var item = new EvalCase("t1", "query", new Expectation([], new Constraints(), AnswerPattern: "sold out"));

        Assert.Equal(problems, item.Grade(Reply(text, [])).Count);
    }

    /// <summary>A wrong expectation would fail a good model, so the dataset is checked against the catalog.</summary>
    [Fact]
    public void Dataset_ExpectationsMatchTheCatalog()
    {
        var all = CatalogFile.Load(Path.Combine(AppContext.BaseDirectory, "catalog.json")).ToDictionary(p => p.Id);
        var cases = EvalCase.Load(Path.Combine(AppContext.BaseDirectory, "dataset.jsonl"));

        Assert.Equal(20, cases.Select(c => c.Id).Distinct().Count());
        foreach (var item in cases.Where(c => c.Expect.Constraints.Any))
        {
            var matches = all.Values.Count(item.Expect.Constraints.IsMetBy);
            Assert.True(item.Expect.Behavior == Behavior.ReportNoResults ? matches == 0 : matches > 0, item.Id);
            Assert.All(item.Expect.Products ?? [], id => Assert.True(item.Expect.Constraints.IsMetBy(all[id]), $"{item.Id} {id}"));
        }
    }

    [Fact]
    public void Load_MisspelledConstraint_FailsInsteadOfIgnoringIt()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """{"id":"x","query":"q","expect":{"must_call":[],"constraints":{"colour":"red"}}}""");

            Assert.Throws<JsonException>(() => EvalCase.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
