using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using AiLab.Evals;
using CatalogSearch.Catalog;
using CatalogSearch.Chat;
using CatalogSearch.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Runs the dataset against the model chosen by Chat:Provider and prints a Markdown table and the failures.
// Evals:Runs repeats every query, because a model does not always answer the same.
// The exit code is 1 when any query fails.
const int Parallelism = 4;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = Encoding.UTF8;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddDotEnvFile(builder.Environment.ContentRootPath);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddProductCatalog().AddCatalogChat();
using var host = builder.Build();

var chat = host.Services.GetRequiredService<ChatService>();
var model = host.Services.GetRequiredService<IChatModel>();
var runs = Math.Max(1, builder.Configuration.GetValue("Evals:Runs", 1));
var showAnswers = builder.Configuration.GetValue("Evals:ShowAnswers", false);
var cases = EvalCase.Load(Path.Combine(AppContext.BaseDirectory, "dataset.jsonl"));

var outcomes = new ConcurrentBag<Outcome>();
await Parallel.ForEachAsync(
    Enumerable.Range(1, runs).SelectMany(_ => cases),
    new ParallelOptions { MaxDegreeOfParallelism = Parallelism },
    async (item, cancellationToken) => outcomes.Add(await RunAsync(item, cancellationToken)));

Console.WriteLine($"Model: {model.Name}, runs: {runs}");
Console.WriteLine();
Console.WriteLine("| Query | Passed | Average tool calls | Average seconds | Average input tokens | Average output tokens |");
Console.WriteLine("|---|---|---|---|---|---|");
foreach (var item in cases)
{
    var group = outcomes.Where(o => o.Case == item).ToList();
    Console.WriteLine(
        $"| {item.Id} | {group.Count(o => o.Passed)} of {runs} | {group.Average(o => o.ToolCalls.Count):0.0} | {group.Average(o => o.Seconds):0.0} "
        + $"| {group.Average(o => o.Usage.Input + o.Usage.CacheRead + o.Usage.CacheWrite):0} | {group.Average(o => o.Usage.Output):0} |");
}

var total = outcomes.Aggregate(TokenUsage.None, (sum, o) => sum + o.Usage);
var passed = outcomes.Count(o => o.Passed);
Console.WriteLine();
Console.WriteLine($"Passed: {passed} of {outcomes.Count}. Tokens: {total.Input} input, {total.Output} output, {total.CacheRead} cache read, {total.CacheWrite} cache write.");

foreach (var outcome in outcomes.Where(o => showAnswers || !o.Passed).OrderBy(o => o.Case.Id, StringComparer.Ordinal))
{
    Console.WriteLine();
    Console.WriteLine($"{outcome.Case.Id} {(outcome.Passed ? "pass" : "FAIL: " + string.Join("; ", outcome.Problems))}");
    Console.WriteLine($"  > {string.Join(" / ", [.. outcome.Case.Previous ?? [], outcome.Case.Query])}");
    Console.WriteLine($"  < {outcome.Answer}");
    foreach (var call in outcome.ToolCalls)
    {
        Console.WriteLine($"    {call.Name} {call.Input.GetRawText()}");
    }
}

return passed == outcomes.Count ? 0 : 1;

async Task<Outcome> RunAsync(EvalCase item, CancellationToken cancellationToken)
{
    var clock = Stopwatch.StartNew();
    var usage = TokenUsage.None;
    try
    {
        var conversation = new Conversation();
        foreach (var question in item.Previous ?? [])
        {
            usage += (await chat.AskAsync(conversation, question, cancellationToken)).Usage;
        }

        var reply = await chat.AskAsync(conversation, item.Query, cancellationToken);
        return new Outcome(item, item.Grade(reply), reply.Text, reply.ToolCalls, usage + reply.Usage, clock.Elapsed.TotalSeconds);
    }
    catch (ChatModelException ex)
    {
        return new Outcome(item, [ex.Message], "(no answer)", [], usage, clock.Elapsed.TotalSeconds);
    }
}

internal sealed record Outcome(
    EvalCase Case, IReadOnlyList<string> Problems, string Answer, IReadOnlyList<ToolCall> ToolCalls, TokenUsage Usage, double Seconds)
{
    public bool Passed => Problems.Count == 0;
}
