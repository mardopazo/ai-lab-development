using System.Net;
using System.Text;
using System.Text.Json;
using Anthropic;
using CatalogSearch.Catalog;
using CatalogSearch.Chat;
using Microsoft.Extensions.Logging.Abstractions;

namespace AiLab.Tests.CatalogSearch;

/// <summary>Checks the requests and how replies are read, against a fake API. No test calls the real one.</summary>
public class ClaudeChatModelTests
{
    private sealed class FakeApi(params (HttpStatusCode Status, string Body)[] replies) : HttpMessageHandler
    {
        public List<JsonElement> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(cancellationToken)));
            var (status, body) = replies[Math.Min(Requests.Count, replies.Length) - 1];
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private const string Thinking = """{"type":"thinking","thinking":"","signature":"sig-1"}""";
    private const string SearchCall =
        """{"type":"tool_use","id":"toolu_1","name":"search_products","input":{"color":"red"},"caller":{"type":"direct"}}""";

    private static readonly InMemoryProductCatalog Catalog = new(
        [new Product("A-1", "Red Boot", "boots", "red", 50m, true, "Test.", [new SizeStock("42", 3)])]);

    private static (HttpStatusCode, string) Reply(string stopReason, params string[] blocks) => (HttpStatusCode.OK,
        $$$"""
        {"id":"msg_1","type":"message","role":"assistant","model":"m","content":[{{{string.Join(",", blocks)}}}],
         "stop_reason":"{{{stopReason}}}","stop_sequence":null,"usage":{"input_tokens":100,"output_tokens":10}}
        """);

    private static string Text(string text) => JsonSerializer.Serialize(new { type = "text", text });

    private static readonly string Answer = Text("""{"message":"Here it is","kind":"products","product_ids":["A-1"]}""");

    /// <summary>An answer that is right without a search.</summary>
    private static readonly string Asks = Text("""{"message":"Which size?","kind":"question","product_ids":[]}""");

    private static Task<ChatReply> AskAsync(
        FakeApi api, string model = ClaudeChatModel.DefaultModel, Conversation? conversation = null)
    {
        var client = new AnthropicClient
        {
            ApiKey = "test-key", BaseUrl = "http://fake.test", HttpClient = new HttpClient(api), MaxRetries = 0,
        };
        return new ChatService(new ClaudeChatModel(client, model, Catalog), new CatalogTools(Catalog), NullLogger<ChatService>.Instance)
            .AskAsync(conversation ?? new Conversation(), "red boots", CancellationToken.None);
    }

    [Fact]
    public async Task Question_RunsTheToolAndReadsTheAnswer()
    {
        var api = new FakeApi(Reply("tool_use", Thinking, SearchCall), Reply("end_turn", Answer));

        var reply = await AskAsync(api);

        Assert.Equal("Here it is", reply.Text);
        Assert.Equal("A-1", Assert.Single(reply.Products).Id);
        Assert.Equal(new TokenUsage(200, 20, 0, 0), reply.Usage);
    }

    [Fact]
    public async Task SecondRequest_ReturnsTheReplyUnchangedWithTheToolResult()
    {
        var api = new FakeApi(Reply("tool_use", Thinking, SearchCall), Reply("end_turn", Answer));

        await AskAsync(api);

        var messages = api.Requests[1].GetProperty("messages");
        Assert.Equal(["user", "assistant", "user"], messages.EnumerateArray().Select(m => m.GetProperty("role").GetString()));
        Assert.True(JsonElement.DeepEquals(
            JsonSerializer.Deserialize<JsonElement>($"[{Thinking},{SearchCall}]"), messages[1].GetProperty("content")));
        var result = messages[2].GetProperty("content")[0];
        Assert.Equal("toolu_1", result.GetProperty("tool_use_id").GetString());
        Assert.False(result.GetProperty("is_error").GetBoolean());
        Assert.Contains("A-1", result.GetProperty("content").ToString());
    }

    [Fact]
    public async Task Request_DescribesTheToolsWithTheValuesOfTheCatalog()
    {
        var api = new FakeApi(Reply("end_turn", Asks));

        await AskAsync(api);

        var request = api.Requests[0];
        Assert.Equal("claude-haiku-5-5", request.GetProperty("model").GetString());
        var tools = request.GetProperty("tools").EnumerateArray().ToList();
        Assert.Equal(["search_products", "check_stock"], tools.Select(t => t.GetProperty("name").GetString()));
        Assert.All(tools, t => Assert.False(t.GetProperty("strict").GetBoolean()));
        var properties = tools[0].GetProperty("input_schema").GetProperty("properties");
        Assert.Equal("boots", Assert.Single(properties.GetProperty("category").GetProperty("enum").EnumerateArray()).GetString());

        // Every parameter offered to the model must be one the tool accepts.
        var accepted = JsonNamingPolicy.SnakeCaseLower;
        Assert.Equal(
            typeof(SearchInput).GetProperties().Select(p => accepted.ConvertName(p.Name)).Order(),
            properties.EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact]
    public async Task Request_CachesTheInstructionsAndTheConversation()
    {
        var api = new FakeApi(Reply("tool_use", SearchCall), Reply("end_turn", Answer));

        await AskAsync(api);

        Assert.All(api.Requests, request =>
        {
            Assert.Equal("ephemeral", request.GetProperty("cache_control").GetProperty("type").GetString());
            var system = Assert.Single(request.GetProperty("system").EnumerateArray());
            Assert.Equal("ephemeral", system.GetProperty("cache_control").GetProperty("type").GetString());
        });

        // The cache only works while the start of every request is identical.
        foreach (var part in new[] { "system", "tools", "output_config" })
        {
            Assert.Equal(api.Requests[0].GetProperty(part).GetRawText(), api.Requests[1].GetProperty(part).GetRawText());
        }
    }

    [Theory]
    [InlineData("claude-opus-5-6", true)]
    [InlineData("claude-haiku-5-5", false)]
    public async Task Request_AsksForAFallbackOnlyWhereItExists(string model, bool expected)
    {
        var api = new FakeApi(Reply("end_turn", Asks));

        await AskAsync(api, model);

        Assert.Equal(expected, api.Requests[0].TryGetProperty("fallbacks", out _));
    }

    [Fact]
    public async Task ClaimWithoutASearch_IsReturnedUnchangedWithTheCorrection()
    {
        var api = new FakeApi(
            Reply("end_turn", Thinking, Answer), Reply("tool_use", SearchCall), Reply("end_turn", Answer));

        var reply = await AskAsync(api);

        Assert.Equal("A-1", Assert.Single(reply.Products).Id);
        var messages = api.Requests[1].GetProperty("messages");
        Assert.Equal(["user", "assistant", "user"], messages.EnumerateArray().Select(m => m.GetProperty("role").GetString()));
        Assert.True(JsonElement.DeepEquals(
            JsonSerializer.Deserialize<JsonElement>($"[{Thinking},{Answer}]"), messages[1].GetProperty("content")));
    }

    [Fact]
    public async Task SchemaFailure_IsDiscardedAndAskedAgainOnce()
    {
        var api = new FakeApi(Reply("schema_enforcement_failed", SearchCall), Reply("end_turn", Asks));

        var reply = await AskAsync(api);

        Assert.Equal("Which size?", reply.Text);
        Assert.Empty(reply.ToolCalls);
        Assert.Equal(200, reply.Usage.Input);
        Assert.Equal(1, api.Requests[1].GetProperty("messages").GetArrayLength());
    }

    [Theory]
    [InlineData("refusal")]
    [InlineData("max_tokens")]
    [InlineData("schema_enforcement_failed")]
    public async Task UnfinishedReply_FailsWithoutRunningItsTools(string stopReason)
    {
        var conversation = new Conversation();

        var error = await Assert.ThrowsAsync<ChatModelException>(
            () => AskAsync(new FakeApi(Reply(stopReason, SearchCall)), conversation: conversation));

        Assert.Contains(stopReason, error.Message);
        Assert.Empty(conversation.KnownProducts);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"message":"","kind":"question","product_ids":[]}""")]
    [InlineData("""{"message":"Hi","product_ids":[]}""")]
    [InlineData("""{"message":"Hi","kind":"other","product_ids":[]}""")]
    public async Task UnreadableAnswer_Fails(string text)
    {
        await Assert.ThrowsAsync<ChatModelException>(() => AskAsync(new FakeApi(Reply("end_turn", Text(text)))));
    }

    [Fact]
    public async Task ApiError_ReportsTheStatusButNotTheBody()
    {
        var api = new FakeApi((HttpStatusCode.Unauthorized,
            """{"type":"error","error":{"type":"authentication_error","message":"private detail"}}"""));

        var error = await Assert.ThrowsAsync<ChatModelException>(() => AskAsync(api));

        Assert.Contains("401", error.Message);
        Assert.DoesNotContain("private detail", error.ToString());
    }
}
