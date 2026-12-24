using System.Text.Json;
using CatalogSearch.Catalog;
using CatalogSearch.Chat;
using Microsoft.Extensions.Logging.Abstractions;

namespace AiLab.Tests.CatalogSearch;

public class ChatServiceTests
{
    /// <summary>Replies with a fixed list of turns and records what it was sent.</summary>
    private sealed class ScriptedModel(params ModelTurn[] turns) : IChatModel
    {
        public List<IReadOnlyList<ChatMessage>> Requests { get; } = [];
        public string Name => "scripted";
        public bool IsSimulated => true;

        public Task<ModelTurn> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken)
        {
            Requests.Add([.. messages]);
            // The last turn repeats, for a model that never stops.
            return Task.FromResult(turns[Math.Min(Requests.Count, turns.Length) - 1]);
        }
    }

    private static readonly InMemoryProductCatalog Catalog = new(
    [
        new Product("A-1", "Red Boot", "boots", "red", 50m, true, "Test.", [new SizeStock("42", 3)]),
        new Product("A-2", "Blue Boot", "boots", "blue", 60m, true, "Test.", [new SizeStock("42", 0)]),
    ]);

    private readonly Conversation _conversation = new();

    private static ToolCall Call(string name, object input) => new("call-1", name, JsonSerializer.SerializeToElement(input));

    private static readonly ModelTurn SearchRed = ModelTurn.CallTools(Call("search_products", new { color = "red" }));

    private Task<ChatReply> AskAsync(IChatModel model, string question = "hi") =>
        new ChatService(model, new CatalogTools(Catalog), NullLogger<ChatService>.Instance)
            .AskAsync(_conversation, question, CancellationToken.None);

    private static ToolResult LastResult(ScriptedModel model) =>
        Assert.Single(Assert.IsType<ToolResultsMessage>(model.Requests[^1][^1]).Results);

    [Fact]
    public async Task Ask_ToolCall_RunsItAndReturnsTheProductsOfTheAnswer()
    {
        var model = new ScriptedModel(SearchRed, ModelTurn.Final("Here", "A-1"));

        var reply = await AskAsync(model);

        Assert.Equal("Here", reply.Text);
        Assert.Equal("A-1", Assert.Single(reply.Products).Id);
        Assert.Equal("search_products", Assert.Single(reply.ToolCalls).Name);
        Assert.Contains("\"total_matches\":1", LastResult(model).Content);
    }

    [Theory]
    [InlineData("FAKE-9")]
    [InlineData("A-2")] // Exists in the catalog, but no tool returned it.
    public async Task Ask_AnswerWithAnIdNoToolReturned_DropsIt(string id)
    {
        var reply = await AskAsync(new ScriptedModel(SearchRed, ModelTurn.Final("Here", id, "A-1")));

        Assert.Equal("A-1", Assert.Single(reply.Products).Id);
    }

    [Fact]
    public async Task Ask_FollowUp_KeepsHistoryAndAlreadyFoundProducts()
    {
        await AskAsync(new ScriptedModel(SearchRed, ModelTurn.Final("Here", "A-1")), "first");
        var model = new ScriptedModel(ModelTurn.Final("Same one", "A-1"));

        var reply = await AskAsync(model, "second");

        Assert.Equal("A-1", Assert.Single(reply.Products).Id);
        Assert.Equal(["first", "second"], model.Requests[0].OfType<UserMessage>().Select(m => m.Text));
    }

    [Fact]
    public async Task Ask_ProductFromAStockCheck_CanBeShown()
    {
        var reply = await AskAsync(new ScriptedModel(
            ModelTurn.CallTools(Call("check_stock", new { product_id = "A-2", size = "42" })), ModelTurn.Final("Sold out", "A-2")));

        Assert.Equal("A-2", Assert.Single(reply.Products).Id);
    }

    public static TheoryData<string, string, string> BadCalls => new()
    {
        { "drop_table", "{}", "Unknown tool" },
        { "search_products", """{"colour":"red"}""", "Invalid input" },
        { "search_products", """{"max_price":"cheap"}""", "Invalid input" },
        { "search_products", """{"category":"laptops"}""", "Valid values: boots" },
        { "check_stock", """{"product_id":"A-1"}""", "required" },
    };

    [Theory]
    [MemberData(nameof(BadCalls))]
    public async Task Ask_BadToolCall_SendsTheErrorBackToTheModel(string tool, string input, string expected)
    {
        var call = new ToolCall("call-1", tool, JsonSerializer.Deserialize<JsonElement>(input));
        var model = new ScriptedModel(ModelTurn.CallTools(call), ModelTurn.Final("Sorry"));

        var reply = await AskAsync(model);

        Assert.True(LastResult(model).IsError);
        Assert.Contains(expected, LastResult(model).Content);
        Assert.Equal("Sorry", reply.Text);
    }

    private static ModelTurn Answer(AnswerKind kind, params string[] ids) => new([], new ModelAnswer("Answer", ids, kind));

    [Theory]
    [InlineData(AnswerKind.Products)]
    [InlineData(AnswerKind.Products, "FAKE-9")]
    [InlineData(AnswerKind.NoMatches)]
    public async Task Ask_AnswerWithoutTheSearchItClaims_IsSentBackAndNeverShown(AnswerKind kind, params string[] ids)
    {
        var model = new ScriptedModel(Answer(kind, ids), SearchRed, ModelTurn.Final("Real answer", "A-1"));

        var reply = await AskAsync(model);

        Assert.Equal("Real answer", reply.Text);
        Assert.Contains("Call search_products now", Assert.IsType<UserMessage>(model.Requests[1][^1]).Text);
    }

    [Fact]
    public async Task Ask_ClaimsASearchTwice_FailsAndLeavesTheConversationUnchanged()
    {
        var model = new ScriptedModel(Answer(AnswerKind.Products));

        await Assert.ThrowsAsync<ChatModelException>(() => AskAsync(model));

        Assert.Equal(2, model.Requests.Count);
        Assert.Empty(_conversation.Messages);
    }

    [Theory]
    [InlineData(AnswerKind.Question)]
    [InlineData(AnswerKind.OutOfScope)]
    public async Task Ask_AnswerThatNeedsNoSearch_IsAccepted(AnswerKind kind)
    {
        var model = new ScriptedModel(Answer(kind));

        Assert.Equal("Answer", (await AskAsync(model)).Text);
        Assert.Single(model.Requests);
    }

    [Fact]
    public async Task Ask_NoMatchesAfterASearch_IsAccepted()
    {
        var model = new ScriptedModel(SearchRed, Answer(AnswerKind.NoMatches));

        Assert.Empty((await AskAsync(model)).Products);
        Assert.Equal(2, model.Requests.Count);
    }

    [Fact]
    public async Task Ask_NoMatchesOnlyFromAnEarlierSearch_IsSentBack()
    {
        await AskAsync(new ScriptedModel(SearchRed, Answer(AnswerKind.Products, "A-1")), "first");
        var model = new ScriptedModel(Answer(AnswerKind.NoMatches), SearchRed, Answer(AnswerKind.NoMatches));

        await AskAsync(model, "second");

        Assert.Equal(3, model.Requests.Count);
    }

    [Fact]
    public async Task Ask_ModelNeverAnswers_StopsAndLeavesTheConversationUnchanged()
    {
        var model = new ScriptedModel(SearchRed);

        await Assert.ThrowsAsync<ChatModelException>(() => AskAsync(model));

        Assert.Equal(ChatService.MaxRounds, model.Requests.Count);
        Assert.Empty(_conversation.Messages);
        Assert.Empty(_conversation.KnownProducts);
    }
}
