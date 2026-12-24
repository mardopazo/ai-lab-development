namespace CatalogSearch.Chat;

/// <summary>A language model that can call the catalog tools.</summary>
public interface IChatModel
{
    string Name { get; }

    /// <summary>True when no real model is behind it.</summary>
    bool IsSimulated { get; }

    /// <exception cref="ChatModelException">The model could not produce a usable reply.</exception>
    Task<ModelTurn> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken);
}

public sealed class ChatModelException(string message, Exception? inner = null) : Exception(message, inner);
