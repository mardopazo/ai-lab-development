using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CatalogSearch.Chat;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AiLab.Tests.CatalogSearch;

public class ChatEndpointTests(CatalogSearchFactory factory) : IClassFixture<CatalogSearchFactory>
{
    private sealed class FailingModel : IChatModel
    {
        public string Name => "failing";
        public bool IsSimulated => true;

        public Task<ModelTurn> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken) =>
            throw new ChatModelException("internal detail");
    }

    private readonly HttpClient _client = factory.CreateClient();

    private Task<HttpResponseMessage> PostAsync(string? message, string? conversationId = null) =>
        _client.PostAsJsonAsync("/api/chat", new { message, conversationId });

    [Fact]
    public async Task Chat_Question_ReturnsAnswerProductsAndToolCalls()
    {
        var json = await (await PostAsync("waterproof jacket under 80 dollars in size M"))
            .Content.ReadFromJsonAsync<JsonElement>();

        Assert.NotEmpty(json.GetProperty("answer").GetString()!);
        Assert.All(json.GetProperty("products").EnumerateArray(), p => Assert.Equal("jackets", p.GetProperty("category").GetString()));
        Assert.NotEqual(0, json.GetProperty("products").GetArrayLength());
        Assert.Equal("search_products", json.GetProperty("toolCalls")[0].GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Chat_EmptyMessage_Returns400(string? message)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(message)).StatusCode);
    }

    [Fact]
    public async Task Chat_MessageTooLong_Returns400()
    {
        var response = await PostAsync(new string('a', ChatEndpoints.MaxMessageLength + 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Chat_UnknownConversation_Returns404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync("red boots", "nope")).StatusCode);
    }

    [Fact]
    public async Task Chat_TooManyQuestions_Returns409()
    {
        string? id = null;
        for (var i = 0; i < ChatEndpoints.MaxQuestions; i++)
        {
            var json = await (await PostAsync("red boots", id)).Content.ReadFromJsonAsync<JsonElement>();
            id = json.GetProperty("conversationId").GetString();
        }

        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync("red boots", id)).StatusCode);
    }

    [Fact]
    public async Task Chat_ModelFails_Returns502WithoutInternalDetails()
    {
        await using var failing = factory.WithWebHostBuilder(b => b.ConfigureTestServices(
            services => services.AddSingleton<IChatModel, FailingModel>()));

        var response = await failing.CreateClient().PostAsJsonAsync("/api/chat", new { message = "red boots" });

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.DoesNotContain("internal detail", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void Provider_Unknown_StopsTheStartupWithoutShowingTheValue()
    {
        using var wrong = factory.WithWebHostBuilder(b => b.UseSetting("Chat:Provider", "pasted-secret"));

        var error = Assert.ThrowsAny<Exception>(() => wrong.CreateClient()).ToString();

        Assert.Contains("Unknown Chat:Provider", error);
        Assert.DoesNotContain("pasted-secret", error);
    }

    [Fact]
    public async Task Provider_Claude_UsesTheConfiguredModel()
    {
        await using var claude = factory.WithWebHostBuilder(b => b
            .UseSetting("Chat:Provider", "Claude")
            .UseSetting("ANTHROPIC_API_KEY", "test-key")
            .UseSetting("CATALOG_SEARCH_MODEL", "claude-haiku-5-5"));

        // Asking for the name does not call the API.
        var json = await claude.CreateClient().GetFromJsonAsync<JsonElement>("/api/chat/model");

        Assert.Equal("claude-haiku-5-5", json.GetProperty("name").GetString());
        Assert.False(json.GetProperty("isSimulated").GetBoolean());
    }

    [Fact]
    public void Model_NotAClaudeName_StopsTheStartupWithoutShowingTheValue()
    {
        using var wrong = factory.WithWebHostBuilder(b => b
            .UseSetting("Chat:Provider", "Claude")
            .UseSetting("CATALOG_SEARCH_MODEL", "pasted-secret"));

        var error = Assert.ThrowsAny<Exception>(() => wrong.CreateClient()).ToString();

        Assert.Contains("CATALOG_SEARCH_MODEL", error);
        Assert.DoesNotContain("pasted-secret", error);
    }

    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/chat.js", "text/javascript")]
    [InlineData("/chat.css", "text/css")]
    public async Task Page_IsServed(string path, string contentType)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType!.MediaType);
    }
}
