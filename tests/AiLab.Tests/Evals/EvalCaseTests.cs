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

    private static EvalCase Case(Constraints constraints, params string[] mustCall) =>
        new("t1", "query", new Expectation(mustCall, constraints));

    private static readonly Constraints AllMet = new("jackets", "red", "M", 80m, 80m, true);

    [Fact]
    public void Grade_EverythingMet_HasNoProblems()
    {
        Assert.Empty(Case(AllMet, "search_products").Grade(Reply("Here", [Jacket], "search_products")));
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
            Case(new Constraints(), "check_stock").Grade(Reply("Nothing", [], "search_products")));
    }

    [Theory]
    [InlineData("ask_clarifying_question", "What for?", 0)]
    [InlineData("ask_clarifying_question", "Sure.", 1)]
    [InlineData("decline_out_of_scope", "I cannot help with that.", 0)]
    public void Grade_Behavior_ChecksTheAnswer(string behavior, string text, int problems)
    {
        Assert.Equal(problems, Case(new Constraints(Behavior: behavior)).Grade(Reply(text, [])).Count);
    }

    [Theory]
    [InlineData("ask_clarifying_question")]
    [InlineData("decline_out_of_scope")]
    public void Grade_BehaviorButProductsShown_Fails(string behavior)
    {
        Assert.NotEmpty(Case(new Constraints(Behavior: behavior)).Grade(Reply("This one?", [Jacket], "search_products")));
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
