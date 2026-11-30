// ConfBuddy — an MCP server that helps organize .NET Conf 2026 Pune.
// Built with the official MCP C# SDK v2.x (spec revision 2026-07-28).

using ConfBuddy.Server;
using ModelContextProtocol.Extensions.Tasks;

var builder = WebApplication.CreateBuilder(args);

// Our "database". The protocol is stateless; our data doesn't have to be.
builder.Services.AddSingleton<EventStore>();

// Used to sign the MRTR requestState we hand to the client (it's untrusted input!)
builder.Services.AddDataProtection();

builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)   // v2 default — set explicitly so it never changes under you
    .WithToolsFromAssembly()                      // every [McpServerTool] in this project
    .WithPromptsFromAssembly()                    // every [McpServerPrompt] in this project
    .WithTasks(new InMemoryMcpTaskStore());       // long-running tools become pollable tasks (opt-in per call)

var app = builder.Build();

app.MapMcp("/mcp");
app.MapGet("/", () => "ConfBuddy MCP server is up. Point your MCP client at /mcp");

app.Run("http://localhost:5050");
