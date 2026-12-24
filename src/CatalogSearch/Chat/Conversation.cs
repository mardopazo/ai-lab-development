using CatalogSearch.Catalog;
using Microsoft.Extensions.Caching.Memory;

namespace CatalogSearch.Chat;

/// <summary>History of one chat. It lives on the server, so the browser cannot alter it.</summary>
public sealed class Conversation
{
    public string Id { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Held while a question is answered, so two questions do not mix.</summary>
    public SemaphoreSlim Lock { get; } = new(1, 1);

    public IReadOnlyList<ChatMessage> Messages { get; private set; } = [];

    /// <summary>Products returned by a tool in this chat, by ID. Only these can be shown.</summary>
    public IReadOnlyDictionary<string, Product> KnownProducts { get; private set; } = new Dictionary<string, Product>();

    public void Save(IReadOnlyList<ChatMessage> messages, IReadOnlyDictionary<string, Product> knownProducts)
    {
        Messages = messages;
        KnownProducts = knownProducts;
    }
}

/// <summary>Chats in memory. They are lost on restart and after a while without use.</summary>
public sealed class ConversationStore : IDisposable
{
    private const int MaxConversations = 500;
    private static readonly TimeSpan IdleTime = TimeSpan.FromMinutes(30);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = MaxConversations });

    public Conversation? Find(string id) => _cache.Get<Conversation>(id);

    public void Save(Conversation conversation) =>
        _cache.Set(conversation.Id, conversation, new MemoryCacheEntryOptions { Size = 1, SlidingExpiration = IdleTime });

    public void Dispose() => _cache.Dispose();
}
