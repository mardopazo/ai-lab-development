using System.Diagnostics;
using System.Globalization;
using AiLab.Evals;
using CatalogSearch.Catalog;
using CatalogSearch.Chat;
using CatalogSearch.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Runs the dataset against the model chosen by Chat:Provider and prints a Markdown table.
// The exit code is 1 when any query fails.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddDotEnvFile(builder.Environment.ContentRootPath);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddProductCatalog().AddCatalogChat();
using var host = builder.Build();

var chat = host.Services.GetRequiredService<ChatService>();
var model = host.Services.GetRequiredService<IChatModel>();
var cases = EvalCase.Load(Path.Combine(AppContext.BaseDirectory, "dataset.sample.jsonl"));

Console.WriteLine($"Model: {model.Name}");
Console.WriteLine();
Console.WriteLine("| Query | Result | Tools called | Products | Seconds | Input tokens | Output tokens |");
Console.WriteLine("|---|---|---|---|---|---|---|");

var total = TokenUsage.None;
var passed = 0;
var answers = new List<string>();
foreach (var item in cases)
{
    var clock = Stopwatch.StartNew();
    try
    {
        var reply = await chat.AskAsync(new Conversation(), item.Query, CancellationToken.None);
        var problems = item.Grade(reply);
        passed += problems.Count == 0 ? 1 : 0;
        total += reply.Usage;

        var result = problems.Count == 0 ? "pass" : "FAIL: " + string.Join("; ", problems);
        var tools = reply.ToolCalls.Count == 0 ? "none" : string.Join(", ", reply.ToolCalls.CountBy(c => c.Name).Select(t => $"{t.Key} x{t.Value}"));
        var input = reply.Usage.Input + reply.Usage.CacheRead + reply.Usage.CacheWrite;
        Console.WriteLine($"| {item.Id} | {result} | {tools} | {reply.Products.Count} | {clock.Elapsed.TotalSeconds:0.0} | {input} | {reply.Usage.Output} |");
        answers.Add($"{item.Id}: {item.Query}\n  -> {reply.Text}");
        answers.AddRange(reply.ToolCalls.Select(c => $"     {c.Name} {c.Input.GetRawText()}"));
    }
    catch (ChatModelException ex)
    {
        Console.WriteLine($"| {item.Id} | FAIL: {ex.Message} | | | {clock.Elapsed.TotalSeconds:0.0} | | |");
    }
}

Console.WriteLine();
Console.WriteLine($"Passed: {passed} of {cases.Count}. Tokens: {total.Input} input, {total.Output} output, {total.CacheRead} cache read, {total.CacheWrite} cache write.");
Console.WriteLine();
Console.WriteLine(string.Join(Environment.NewLine, answers));
return passed == cases.Count ? 0 : 1;
