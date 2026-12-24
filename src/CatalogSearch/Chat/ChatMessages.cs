using System.Text.Json;

namespace CatalogSearch.Chat;

/// <summary>One entry of a conversation, independent of the model provider.</summary>
public abstract record ChatMessage;

public sealed record UserMessage(string Text) : ChatMessage;

/// <summary>What the model replied: tool calls to run, or the final answer.</summary>
public sealed record ModelTurn(IReadOnlyList<ToolCall> ToolCalls, ModelAnswer? Answer) : ChatMessage
{
    public TokenUsage Usage { get; init; } = TokenUsage.None;

    /// <summary>The reply as the provider sent it, for providers that need it back unchanged.</summary>
    public object? ProviderContent { get; init; }

    public static ModelTurn CallTools(params IReadOnlyList<ToolCall> calls) => new(calls, null);

    public static ModelTurn Final(string text, params IReadOnlyList<string> productIds) =>
        new([], new ModelAnswer(text, productIds));
}

/// <summary>Tokens billed. <paramref name="Input"/> leaves out the ones read from or written to the cache.</summary>
public sealed record TokenUsage(long Input, long Output, long CacheRead, long CacheWrite)
{
    public static readonly TokenUsage None = new(0, 0, 0, 0);

    public static TokenUsage operator +(TokenUsage a, TokenUsage b) =>
        new(a.Input + b.Input, a.Output + b.Output, a.CacheRead + b.CacheRead, a.CacheWrite + b.CacheWrite);
}

public sealed record ToolResultsMessage(IReadOnlyList<ToolResult> Results) : ChatMessage;

public sealed record ToolCall(string Id, string Name, JsonElement Input);

/// <summary>Result of a tool call. <paramref name="Content"/> is JSON, or a message when it is an error.</summary>
public sealed record ToolResult(string CallId, string Content, bool IsError);

/// <summary>Final text and the products to show with it, by ID.</summary>
/// <param name="Kind">What the model says it is answering, so it can be checked. Null when the model does not say.</param>
public sealed record ModelAnswer(string Text, IReadOnlyList<string> ProductIds, AnswerKind? Kind = null);

public enum AnswerKind
{
    Products,
    NoMatches,
    Question,
    OutOfScope,
}
