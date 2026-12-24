using Anthropic;
using CatalogSearch.Catalog;

namespace CatalogSearch.Chat;

public static class ChatRegistration
{
    /// <summary>Registers the chat with the model chosen by the "Chat:Provider" setting.</summary>
    public static IServiceCollection AddCatalogChat(this IServiceCollection services) => services
        .AddSingleton<CatalogTools>()
        .AddSingleton<ChatService>()
        .AddSingleton<ConversationStore>()
        .AddSingleton(CreateModel);

    private static IChatModel CreateModel(IServiceProvider services)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("CatalogSearch.Chat");

        // Errors never show the value received: it can come from .env, where a key may be on the wrong line.
        switch (configuration["Chat:Provider"]?.Trim().ToLowerInvariant())
        {
            case null or "" or "simulated":
                logger.LogInformation("Chat model: simulated (no AI, no credentials needed)");
                return new SimulatedChatModel();

            case "claude":
                var model = configuration["CATALOG_SEARCH_MODEL"] is { Length: > 0 } name ? name : ClaudeChatModel.DefaultModel;
                if (!model.StartsWith("claude-", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("CATALOG_SEARCH_MODEL must be a Claude model name, such as claude-haiku-5-5.");
                }

                logger.LogInformation("Chat model: {Model} (every question is billed)", model);
                return new ClaudeChatModel(
                    CreateClient(configuration["ANTHROPIC_API_KEY"]), model, services.GetRequiredService<IProductCatalog>());

            default:
                throw new InvalidOperationException("Unknown Chat:Provider. Valid values: Simulated, Claude.");
        }
    }

    // Without a key, the SDK looks for other credentials, such as an "ant auth login" session.
    private static AnthropicClient CreateClient(string? apiKey) => string.IsNullOrEmpty(apiKey)
        ? new AnthropicClient { Timeout = RequestTimeout }
        : new AnthropicClient { Timeout = RequestTimeout, ApiKey = apiKey };

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(2);
}
