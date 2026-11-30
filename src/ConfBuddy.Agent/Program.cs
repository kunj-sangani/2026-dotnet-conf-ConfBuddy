// ConfBuddy Agent — an AI agent in ~100 lines of C#.
//   agent = LLM + loop + tools.  The LLM comes from Microsoft.Extensions.AI (any provider),
//   the tools come from ANY MCP server, discovered at runtime.

using System.ClientModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using ModelContextProtocol.Extensions.Tasks;
using ModelContextProtocol.Protocol;
using OpenAI; 

DotNetEnv.Env.Load(Path.Combine(AppContext.BaseDirectory, ".env"));  // .env is copied to output by the csproj
// ── Config (env vars). Works with GitHub Models, Azure OpenAI (v1 endpoint), OpenAI, Foundry, or Ollama ──
var mcpEndpoint = Env("CONFBUDDY_MCP_URL") ?? "http://localhost:5050/mcp";
var aiEndpoint  = Env("AI_ENDPOINT") ?? "https://models.github.ai/inference";
var aiModel     = Env("AI_MODEL") ?? "openai/gpt-4.1-mini";
var aiKey       = Env("AI_API_KEY") ?? Env("GITHUB_TOKEN")
                  ?? throw new InvalidOperationException("Set AI_API_KEY (or GITHUB_TOKEN for GitHub Models).");

// ── 1. Connect to the MCP server. v2 client speaks 2026-07-28 first, falls back automatically. ──
await using var mcp = await McpClient.CreateAsync(
    new HttpClientTransport(new() { Endpoint = new Uri(mcpEndpoint), Name = "ConfBuddy" }),
    clientOptions: new()
    {
        Handlers = new()
        {
            // MRTR: when a tool says "input_required", the SDK calls this, then retries the tool for us.
            ElicitationHandler = AskTheHumanAsync,
        },
    });

// ── 2. Discover tools at runtime. McpClientTool IS an AIFunction — no glue code. ──
var tools = await mcp.ListToolsAsync();
Say(ConsoleColor.DarkGray, $"Connected to {mcpEndpoint} — {tools.Count} tools: {string.Join(", ", tools.Select(t => t.Name))}");

// ── 3. The LLM, with automatic tool calling. ──
IChatClient chat = new OpenAIClient(new ApiKeyCredential(aiKey), new OpenAIClientOptions { Endpoint = new Uri(aiEndpoint) })
    .GetChatClient(aiModel)
    .AsIChatClient()
    .AsBuilder()
    .UseFunctionInvocation(configure: f => f.FunctionInvoker = InvokeToolAsync)
    .Build();

List<ChatMessage> history =
[
    new(ChatRole.System, """
        You are ConfBuddy, the organizer's assistant for .NET Conf 2026 Pune (today).
        Use tools for anything about the agenda, attendees, lunch or certificates. Be brief and a bit fun.
        Never invent lunch numbers — the order_lunch tool will ask the organizer.
        """),
];

Say(ConsoleColor.Cyan, "ConfBuddy ready. Ask me anything about today. (Ctrl+C to quit)");

// ── 4. The agent loop. That's it. ──
while (true)
{
    Console.Write("\n🧑 > ");
    var input = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(input)) continue;

    history.Add(new(ChatRole.User, input));
    var response = await chat.GetResponseAsync(history, new() { Tools = [.. tools] });
    history.AddMessages(response);

    Say(ConsoleColor.Green, $"🤖 {response.Text}");
}

// ─────────────────────────────────────────────────────────────────────────────────────────────

// Every tool call the model makes goes through here, so the audience can SEE the agent think.
async ValueTask<object?> InvokeToolAsync(FunctionInvocationContext ctx, CancellationToken ct)
{
    Say(ConsoleColor.DarkYellow, $"   🔧 {ctx.Function.Name}({JsonSerializer.Serialize(ctx.Arguments)})");

    // Long-running tool? Run it as an MCP Task and poll, instead of holding the HTTP request open.
    if (ctx.Function.Name == "generate_certificates")
        return await RunAsTaskAsync(ctx, ct);

    return await ctx.Function.InvokeAsync(ctx.Arguments, ct);
}

// Tasks extension: start the tool as a background task, then poll tasks/get.
async ValueTask<object?> RunAsTaskAsync(FunctionInvocationContext ctx, CancellationToken ct)
{
    var args = ctx.Arguments.ToDictionary(kv => kv.Key, kv => JsonSerializer.SerializeToElement(kv.Value));
    var started = await mcp.CallToolAsTaskAsync(new CallToolRequestParams { Name = ctx.Function.Name, Arguments = args }, ct);

    if (!started.IsTask) return Text(started.Result!);            // server chose to run it inline

    var task = started.TaskCreated!;
    Say(ConsoleColor.DarkCyan, $"   ⏳ task {task.TaskId} started — polling every {task.PollIntervalMs ?? 1000} ms");

    for (var poll = 1; ; poll++)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(task.PollIntervalMs ?? 1000), ct);
        switch (await mcp.GetTaskAsync(task.TaskId, ct))
        {
            case CompletedTaskResult done:
                Say(ConsoleColor.DarkCyan, $"   ✅ task done after {poll} polls");
                return Text(done.Result.Deserialize<CallToolResult>()!);
            case FailedTaskResult failed:
                return $"Task failed: {failed.Error}";
            case CancelledTaskResult:
                return "Task was cancelled.";
            default:
                Say(ConsoleColor.DarkCyan, $"   ⏳ poll {poll}: still working…");
                break;
        }
    }
}

// MRTR / elicitation: render the server's form in the console.
static ValueTask<ElicitResult> AskTheHumanAsync(ElicitRequestParams? request, CancellationToken ct)
{
    if (request is null) return ValueTask.FromResult(new ElicitResult { Action = "cancel" });

    Say(ConsoleColor.Yellow, $"\n   🙋 The server needs a human: {request.Message}");
    Say(ConsoleColor.DarkGray, "      (press Enter to accept the default, type 'cancel' to decline)");

    var content = new Dictionary<string, JsonElement>();
    foreach (var (name, schema) in request.RequestedSchema?.Properties ?? new Dictionary<string, ElicitRequestParams.PrimitiveSchemaDefinition>())
    {
        var (hint, fallback) = schema switch
        {
            ElicitRequestParams.UntitledSingleSelectEnumSchema e => ($"[{string.Join(" / ", e.Enum)}]", (object?)e.Default),
            ElicitRequestParams.NumberSchema n => ("(number)", (object?)n.Default),
            ElicitRequestParams.BooleanSchema b => ("(y/n)", (object?)b.Default),
            ElicitRequestParams.StringSchema s => ("", (object?)s.Default),
            _ => ("", (object?)null),
        };

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.Write($"      {schema.Title ?? name} {hint}{(fallback is null ? "" : $" default={fallback}")}: ");
        Console.ResetColor();
        var answer = Console.ReadLine()?.Trim();

        if (string.Equals(answer, "cancel", StringComparison.OrdinalIgnoreCase))
            return ValueTask.FromResult(new ElicitResult { Action = "decline" });

        object? value = string.IsNullOrEmpty(answer) ? fallback : schema switch
        {
            ElicitRequestParams.NumberSchema => double.TryParse(answer, out var d) ? (object?)d : fallback,
            ElicitRequestParams.BooleanSchema => (object?)(answer.StartsWith('y') || answer.StartsWith('Y') || answer == "true"),
            _ => (object?)answer,
        };
        if (value is not null) content[name] = JsonSerializer.SerializeToElement(value);
    }

    return ValueTask.FromResult(new ElicitResult { Action = "accept", Content = content });
}

static string Text(CallToolResult result) =>
    string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));

static void Say(ConsoleColor color, string text)
{
    Console.ForegroundColor = color;
    Console.WriteLine(text);
    Console.ResetColor();
}

static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
