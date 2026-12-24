using CatalogSearch.Catalog;

namespace CatalogSearch.Chat;

/// <summary>Answer to one question. <paramref name="Products"/> always come from the catalog.</summary>
public sealed record ChatReply(string Text, IReadOnlyList<Product> Products, IReadOnlyList<ToolCall> ToolCalls, TokenUsage Usage);

/// <summary>Runs the tool-use loop: asks the model, runs the tools it calls, and repeats until it answers.</summary>
public sealed class ChatService(IChatModel model, CatalogTools tools, ILogger<ChatService> logger)
{
    /// <summary>Stops a model that keeps calling tools, since every round costs money.</summary>
    public const int MaxRounds = 6;

    /// <exception cref="ChatModelException">The model failed or did not reach an answer. The conversation is unchanged.</exception>
    public async Task<ChatReply> AskAsync(Conversation conversation, string question, CancellationToken cancellationToken)
    {
        // Work on copies: a question that fails halfway must not leave a broken history.
        List<ChatMessage> messages = [.. conversation.Messages, new UserMessage(question)];
        var known = new Dictionary<string, Product>(conversation.KnownProducts, StringComparer.OrdinalIgnoreCase);
        var calls = new List<ToolCall>();
        var usage = TokenUsage.None;

        for (var round = 0; round < MaxRounds; round++)
        {
            var turn = await model.CompleteAsync(messages, cancellationToken);
            messages.Add(turn);
            usage += turn.Usage;

            if (turn.ToolCalls.Count == 0)
            {
                var answer = turn.Answer ?? throw new ChatModelException("The model returned neither an answer nor a tool call.");
                var products = SelectKnown(answer.ProductIds, known);
                conversation.Save(messages, known);
                logger.LogInformation(
                    "Answered in {Rounds} rounds. Tokens: {Input} input, {Output} output, {CacheRead} cache read, {CacheWrite} cache write",
                    round + 1, usage.Input, usage.Output, usage.CacheRead, usage.CacheWrite);
                return new ChatReply(answer.Text, products, calls, usage);
            }

            var results = new List<ToolResult>();
            foreach (var call in turn.ToolCalls)
            {
                var (result, products) = tools.Execute(call);
                results.Add(result);
                calls.Add(call);
                foreach (var product in products)
                {
                    known[product.Id] = product;
                }
            }

            messages.Add(new ToolResultsMessage(results));
        }

        throw new ChatModelException($"The model did not answer after {MaxRounds} rounds of tool calls.");
    }

    // The guard against invented products: an ID that no tool returned is never shown.
    private List<Product> SelectKnown(IReadOnlyList<string> ids, Dictionary<string, Product> known)
    {
        var products = new List<Product>();
        foreach (var id in ids.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (known.TryGetValue(id, out var product))
            {
                products.Add(product);
            }
            else
            {
                logger.LogWarning("The model answered with a product ID that no tool returned; it was dropped");
            }
        }

        return products;
    }
}
