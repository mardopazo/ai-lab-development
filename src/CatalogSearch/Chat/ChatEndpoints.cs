using System.Text.Json;
using CatalogSearch.Catalog;

namespace CatalogSearch.Chat;

public sealed record ChatRequest(string? Message, string? ConversationId = null);

public sealed record ChatResponse(
    string ConversationId, string Answer, IReadOnlyList<Product> Products, IReadOnlyList<ToolCallSummary> ToolCalls);

/// <summary>A tool call shown to the user, so they can see how the question was understood.</summary>
public sealed record ToolCallSummary(string Name, JsonElement Input);

public static class ChatEndpoints
{
    public const int MaxMessageLength = 500;

    /// <summary>The whole history is sent to the model on every question, so long chats get expensive.</summary>
    public const int MaxQuestions = 20;

    public static void MapChat(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/chat/model", (IChatModel model) => new { model.Name, model.IsSimulated });
        app.MapPost("/api/chat", AskAsync);
    }

    private static async Task<IResult> AskAsync(
        ChatRequest request, ChatService chat, ConversationStore store, ILogger<ChatService> logger,
        CancellationToken cancellationToken)
    {
        var message = request.Message?.Trim();
        if (string.IsNullOrEmpty(message) || message.Length > MaxMessageLength)
        {
            return Problem(StatusCodes.Status400BadRequest, $"The message must have between 1 and {MaxMessageLength} characters.");
        }

        var conversation = request.ConversationId is { } id ? store.Find(id) : new Conversation();
        if (conversation is null)
        {
            return Problem(StatusCodes.Status404NotFound, "This chat has expired. Start a new one.");
        }

        await conversation.Lock.WaitAsync(cancellationToken);
        try
        {
            if (conversation.Messages.OfType<UserMessage>().Count() >= MaxQuestions)
            {
                return Problem(StatusCodes.Status409Conflict, $"This chat reached {MaxQuestions} questions. Start a new one.");
            }

            var reply = await chat.AskAsync(conversation, message, cancellationToken);
            store.Save(conversation);
            return Results.Ok(new ChatResponse(
                conversation.Id, reply.Text, reply.Products,
                [.. reply.ToolCalls.Select(c => new ToolCallSummary(c.Name, c.Input))]));
        }
        catch (ChatModelException ex)
        {
            // The question is not logged: it is free text and may contain personal data.
            logger.LogError(ex, "The chat model failed");
            return Problem(StatusCodes.Status502BadGateway, "The model could not answer. Try again.");
        }
        finally
        {
            conversation.Lock.Release();
        }
    }

    private static IResult Problem(int status, string detail) => Results.Problem(detail, statusCode: status);
}
