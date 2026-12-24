using System.Text.Json;

namespace CatalogSearch.Chat;

/// <summary>One entry of a conversation, independent of the model provider.</summary>
public abstract record ChatMessage;

public sealed record UserMessage(string Text) : ChatMessage;

/// <summary>What the model replied: tool calls to run, or the final answer.</summary>
public sealed record ModelTurn(IReadOnlyList<ToolCall> ToolCalls, ModelAnswer? Answer) : ChatMessage
{
    public static ModelTurn CallTools(params IReadOnlyList<ToolCall> calls) => new(calls, null);

    public static ModelTurn Final(string text, params IReadOnlyList<string> productIds) =>
        new([], new ModelAnswer(text, productIds));
}

public sealed record ToolResultsMessage(IReadOnlyList<ToolResult> Results) : ChatMessage;

public sealed record ToolCall(string Id, string Name, JsonElement Input);

/// <summary>Result of a tool call. <paramref name="Content"/> is JSON, or a message when it is an error.</summary>
public sealed record ToolResult(string CallId, string Content, bool IsError);

/// <summary>Final text and the products to show with it, by ID.</summary>
public sealed record ModelAnswer(string Text, IReadOnlyList<string> ProductIds);
