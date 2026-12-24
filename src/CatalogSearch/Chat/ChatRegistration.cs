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
        var provider = services.GetRequiredService<IConfiguration>()["Chat:Provider"]?.Trim();
        if (!string.IsNullOrEmpty(provider) && !provider.Equals("Simulated", StringComparison.OrdinalIgnoreCase))
        {
            // The value is left out: it can come from .env, where a key may have been pasted on the wrong line.
            throw new InvalidOperationException("Unknown Chat:Provider. Valid values: Simulated.");
        }

        services.GetRequiredService<ILoggerFactory>().CreateLogger("CatalogSearch.Chat")
            .LogInformation("Chat model: simulated (no AI, no credentials needed)");
        return new SimulatedChatModel();
    }
}
