using AiLab.Evals;
using CatalogSearch.Catalog;
using CatalogSearch.Chat;
using Microsoft.Extensions.Logging.Abstractions;

namespace AiLab.Tests.CatalogSearch;

public class SimulatedChatModelTests
{
    private static readonly ChatService Chat = new(
        new SimulatedChatModel(),
        new CatalogTools(new InMemoryProductCatalog(CatalogFile.Load(Path.Combine(AppContext.BaseDirectory, "catalog.json")))),
        NullLogger<ChatService>.Instance);

    private static Task<ChatReply> AskAsync(string question) =>
        Chat.AskAsync(new Conversation(), question, CancellationToken.None);

    [Theory]
    [InlineData("waterproof jacket under 80 dollars in size M", """{"category":"jackets","size":"M","max_price":80,"waterproof":true}""")]
    [InlineData("Campera impermeable hasta $79.99, talle m", """{"category":"jackets","size":"M","max_price":79.99,"waterproof":true}""")]
    [InlineData("t-shirts between 10 and 30.50", """{"category":"t-shirts","min_price":10,"max_price":30.50}""")]
    [InlineData("PANTALÓN gris con stock", """{"category":"pants","color":"gray","in_stock_only":true}""")]
    [InlineData("boots over $100, not waterproof", """{"category":"boots","min_price":100,"waterproof":false}""")]
    public async Task Question_BecomesTheRightSearch(string question, string expectedInput)
    {
        var reply = await AskAsync(question);

        Assert.Equal(expectedInput, reply.ToolCalls[0].Input.GetRawText());
    }

    [Fact]
    public async Task Availability_ChecksTheStockOfTheProductsFound()
    {
        var reply = await AskAsync("is the blue running shoe in size 42 available?");

        Assert.Equal(["search_products", "check_stock", "check_stock", "check_stock"], reply.ToolCalls.Select(c => c.Name));
        Assert.Equal(3, reply.Products.Count);
        Assert.StartsWith("Yes, there is stock in size 42", reply.Text);
    }

    [Theory]
    [InlineData("something nice for a gift", "What kind of product")]
    [InlineData("algo lindo para un regalo", "¿Qué tipo de producto")]
    [InlineData("what is the capital of France?", "only help you find products")]
    [InlineData("¿cuál es la capital de Francia?", "Solo puedo ayudarte")]
    [InlineData("red jacket under 1 dollar", "no products")]
    [InlineData("jackets between 90 and 20", "could not run that search")]
    public async Task NothingToShow_ExplainsItWithoutProducts(string question, string expected)
    {
        var reply = await AskAsync(question);

        Assert.Contains(expected, reply.Text);
        Assert.Empty(reply.Products);
    }

    /// <summary>Runs the eval suite without cost. The real model is graded with the same code.</summary>
    [Fact]
    public async Task SampleEvalQueries_PassTheirChecks()
    {
        var cases = EvalCase.Load(Path.Combine(AppContext.BaseDirectory, "dataset.sample.jsonl"));

        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            Assert.Empty(item.Grade(await AskAsync(item.Query)));
        }
    }
}
