using System.Text.Json;
using System.Text.Json.Serialization;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using CatalogSearch.Catalog;

namespace CatalogSearch.Chat;

/// <summary>Answers with Claude through the official SDK. <see cref="ChatService"/> runs the tools.</summary>
public sealed class ClaudeChatModel : IChatModel
{
    public const string DefaultModel = "claude-haiku-5-5";

    // Room for the thinking and the short answer. It is a cap, not a target.
    private const int MaxTokens = 8000;

    // Any change here needs an eval run (see evals/README.md). Keep it free of data that varies, such as the
    // date: the cache only works when the beginning of every request is identical.
    private const string SystemPrompt =
        """
        You help customers find products in the catalog of a small fictional store that sells clothing, shoes and accessories.

        Finding products:
        - Every fact about a product must come from search_products or check_stock, never from your own knowledge.
        - Use only the filters the customer asked for. Prices are in US dollars.
        - When the customer asks whether something is available in a size, find it with search_products and confirm the units with check_stock.
        - If nothing matches, say so. You may offer to search with one filter changed, but do not change it on your own.

        When not to search:
        - If the request gives no product type, color, price, size or feature, ask one short question instead of searching.
        - If it is not about finding products in this catalog, say that you can only help with that.

        Your reply:
        - message: plain text without Markdown, one to three sentences, in the language of the customer's last message. The page shows the products in a table below it, so do not list their details.
        - kind: "products" if you are presenting or describing products, "no_matches" if a search found nothing, "question" if you are only asking for more details, "out_of_scope" if you cannot help with the request.
        - product_ids: the IDs of the products you are presenting, best match first, or an empty list.
        """;

    private static readonly JsonSerializerOptions AnswerOptions = new(CatalogTools.JsonOptions)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
    };

    private static readonly JsonElement ObjectType = Json("object");

    private readonly IAnthropicClient _client;
    private readonly IReadOnlyList<BetaToolUnion> _tools;

    public ClaudeChatModel(IAnthropicClient client, string model, IProductCatalog catalog)
    {
        _client = client;
        Name = model;
        _tools = [SearchTool(catalog), StockTool()];
    }

    public string Name { get; }

    public bool IsSimulated => false;

    public async Task<ModelTurn> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken)
    {
        var request = CreateRequest(messages);
        var response = await SendAsync(request, cancellationToken);
        var usage = UsageOf(response);

        if (response.StopReason?.Raw() == "schema_enforcement_failed")
        {
            // The output did not fit the schema and must be discarded. Asking again can work.
            response = await SendAsync(request, cancellationToken);
            usage += UsageOf(response);
        }

        // Any other stop reason (refusal, max_tokens) can leave a tool call or the answer cut short.
        return response.StopReason?.Raw() switch
        {
            "tool_use" => new ModelTurn(ToolCallsOf(response), null) { Usage = usage, ProviderContent = response.Content },
            "end_turn" => new ModelTurn([], AnswerOf(response)) { Usage = usage, ProviderContent = response.Content },
            var reason => throw new ChatModelException($"Claude stopped without an answer: {reason}."),
        };
    }

    private MessageCreateParams CreateRequest(IReadOnlyList<ChatMessage> messages)
    {
        var request = new MessageCreateParams
        {
            Model = Name,
            MaxTokens = MaxTokens,
            // Two cache points: this one follows the conversation as it grows, and the one on the instructions
            // covers the tools too and is shared by every chat. Reading from the cache costs a tenth.
            CacheControl = new BetaCacheControlEphemeral(),
            System = new List<BetaTextBlockParam> { new() { Text = SystemPrompt, CacheControl = new BetaCacheControlEphemeral() } },
            Tools = _tools,
            OutputConfig = new BetaOutputConfig { Effort = Effort.Medium, Format = AnswerFormat() },
            Messages = [.. messages.Select(ToParam)],
        };

        // If a safety classifier declines the request, the API retries it with another model. Haiku has no fallback.
        return Name.StartsWith("claude-haiku", StringComparison.Ordinal)
            ? request
            : request with { Fallbacks = new Default(), Betas = ["server-side-fallback-2026-07-01"] };
    }

    private async Task<BetaMessage> SendAsync(MessageCreateParams request, CancellationToken cancellationToken)
    {
        try
        {
            return await _client.Beta.Messages.Create(request, cancellationToken);
        }
        catch (AnthropicApiException ex)
        {
            // Only the status: the body of an API error could quote the conversation, and this gets logged.
            throw new ChatModelException($"The Claude API returned {(int)ex.StatusCode} ({ex.StatusCode}).");
        }
        catch (Exception ex) when (ex is AnthropicException or HttpRequestException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new ChatModelException($"The call to the Claude API failed: {ex.GetType().Name}.");
        }
    }

    private static BetaMessageParam ToParam(ChatMessage message) => message switch
    {
        UserMessage user => new BetaUserMessageParam { Content = user.Text },
        // Sent back exactly as received: the API checks that thinking blocks were not changed.
        ModelTurn { ProviderContent: IReadOnlyList<BetaContentBlock> content } => new BetaAssistantMessageParam
        {
            Content = content.Select(b => new BetaContentBlockParam(b.Json)).ToList(),
        },
        ToolResultsMessage results => new BetaUserMessageParam
        {
            Content = results.Results.Select(r => (BetaContentBlockParam)new BetaToolResultBlockParam
            {
                ToolUseID = r.CallId,
                Content = r.Content,
                IsError = r.IsError,
            }).ToList(),
        },
        _ => throw new ArgumentException($"Cannot send a {message.GetType().Name} from another model to Claude."),
    };

    private static List<ToolCall> ToolCallsOf(BetaMessage response)
    {
        var calls = new List<ToolCall>();
        foreach (var block in response.Content)
        {
            if (block.TryPickToolUse(out var use))
            {
                calls.Add(new ToolCall(use.ID, use.Name, Json(use.Input)));
            }
        }

        return calls;
    }

    private static ModelAnswer AnswerOf(BetaMessage response)
    {
        string? json = null;
        foreach (var block in response.Content)
        {
            if (block.TryPickText(out var text))
            {
                json = text.Text; // The last text block is the answer.
            }
        }

        try
        {
            var answer = JsonSerializer.Deserialize<Answer>(json ?? "null", AnswerOptions);
            return answer is { Message: { Length: > 0 } message, Kind: { } kind }
                ? new ModelAnswer(message, answer.ProductIds ?? [], kind)
                : throw new ChatModelException("Claude returned an incomplete answer.");
        }
        catch (JsonException)
        {
            throw new ChatModelException("Claude returned an answer that is not valid JSON.");
        }
    }

    private static TokenUsage UsageOf(BetaMessage response) => new(
        response.Usage.InputTokens,
        response.Usage.OutputTokens,
        response.Usage.CacheReadInputTokens ?? 0,
        response.Usage.CacheCreationInputTokens ?? 0);

    private static BetaToolUnion SearchTool(IProductCatalog catalog) => Tool(
        CatalogTools.SearchProducts,
        $"Searches the catalog. Filters are optional and combined with AND. Returns the total number of matches and up to {SearchCriteria.DefaultLimit} products, cheapest first, with the units in stock per size.",
        [],
        new()
        {
            ["text"] = Json(new { type = "string", description = "English words that must all appear in the name or description, for a detail no other filter covers, such as \"trail\" or \"padded\"." }),
            ["category"] = Json(new { type = "string", @enum = catalog.Categories }),
            ["color"] = Json(new { type = "string", @enum = catalog.Colors }),
            ["size"] = Json(new { type = "string", description = "Clothing: S, M, L, XL, XXL. Shoes and boots: 38 to 46. Socks: S, M, L. Hats and backpacks: one-size. Keeps products made in that size, even if sold out." }),
            ["min_price"] = Json(new { type = "number", description = "Lowest price, inclusive." }),
            ["max_price"] = Json(new { type = "number", description = "Highest price, inclusive." }),
            ["waterproof"] = Json(new { type = "boolean" }),
            ["in_stock_only"] = Json(new { type = "boolean", description = "True to leave out sold-out products. With a size, only units of that size count." }),
        });

    private static BetaToolUnion StockTool() => Tool(
        CatalogTools.CheckStock,
        "Returns the units in stock of one product in one size.",
        ["product_id", "size"],
        new()
        {
            ["product_id"] = Json(new { type = "string", description = "An ID returned by search_products, such as JKT-001." }),
            ["size"] = Json(new { type = "string" }),
        });

    private static BetaToolUnion Tool(
        string name, string description, IReadOnlyList<string> required, Dictionary<string, JsonElement> properties) =>
        new BetaTool
        {
            Name = name,
            Description = description,
            // Not strict on purpose: with strict schemas, claude-haiku-5-5 left the price and size out of every
            // search in our tests (see evals/README.md). CatalogTools validates the input anyway.
            Strict = false,
            InputSchema = InputSchema.FromRawUnchecked(ObjectSchema(required, properties)),
        };

    private static BetaJsonOutputFormat AnswerFormat() => new()
    {
        Schema = ObjectSchema(["message", "kind", "product_ids"], new()
        {
            ["message"] = Json(new { type = "string" }),
            ["kind"] = Json(new { type = "string", @enum = Enum.GetValues<AnswerKind>().Select(k => JsonNamingPolicy.SnakeCaseLower.ConvertName(k.ToString())) }),
            ["product_ids"] = Json(new { type = "array", items = new { type = "string" } }),
        }),
    };

    private static Dictionary<string, JsonElement> ObjectSchema(
        IReadOnlyList<string> required, Dictionary<string, JsonElement> properties) => new()
    {
        ["type"] = ObjectType,
        ["properties"] = Json(properties),
        ["required"] = Json(required),
        ["additionalProperties"] = Json(false),
    };

    private static JsonElement Json<T>(T value) => JsonSerializer.SerializeToElement(value);

    private sealed record Answer(string? Message, AnswerKind? Kind, IReadOnlyList<string>? ProductIds);
}
