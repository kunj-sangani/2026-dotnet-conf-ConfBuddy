# ConfBuddy: an AI agent for .NET Conf 2026 Pune

The demo for **"Building AI Agents with MCP C# SDK v2.0"**.

| Project | What it shows |
|---|---|
| `src/ConfBuddy.Server` | An MCP server built on ASP.NET Core: tools, a prompt, **stateless HTTP**, **`[McpHeader]`**, **MRTR** (InputRequiredException) and **Tasks** |
| `src/ConfBuddy.Agent` | A console agent that runs the LLM, the loop and the tools, using Microsoft.Extensions.AI and McpClient. It renders elicitation forms and polls tasks |
| `.vscode/mcp.json` | Plugs the same server into GitHub Copilot agent mode in VS Code |
| `demo.http` | Raw 2026-07-28 wire requests: no handshake, the routing headers, a HeaderMismatch, and the raw `input_required` response |

## Prerequisites
- .NET 10 SDK
- An LLM endpoint. The default is **GitHub Models** (`GITHUB_TOKEN`), and any OpenAI-compatible endpoint also works.

## Do this tonight (not on stage)
```bash
dotnet restore            # pulls ModelContextProtocol 2.x and Microsoft.Extensions.AI 10.x
dotnet build              # check it compiles against the exact versions you got
```
> The demo targets the **2.x** packages (`Version="2.*"`). I wrote the code against the v2 SDK source, but I couldn't compile it in my environment. Build it once tonight and fix anything small before you're on stage.

## Run
```bash
# Terminal 1: the server
dotnet run --project src/ConfBuddy.Server        # http://localhost:5050/mcp

# Terminal 2: the agent
# GitHub Models (default):
export GITHUB_TOKEN=...                          # PowerShell: $env:GITHUB_TOKEN="..."
# Azure OpenAI / Foundry (v1 endpoint):
#   AI_ENDPOINT=https://<resource>.openai.azure.com/openai/v1/  AI_API_KEY=...  AI_MODEL=<deployment>
# Ollama (offline backup!):
#   AI_ENDPOINT=http://localhost:11434/v1  AI_API_KEY=ollama  AI_MODEL=llama3.1
dotnet run --project src/ConfBuddy.Agent
```

## Visual demo with MCP Inspector
Shows the audience the server's tools, prompts and raw calls in a browser UI. You need Node.js; the server code doesn't change.
```bash
# Terminal 1: the server
dotnet run --project src/ConfBuddy.Server

# Terminal 2: the Inspector (opens http://localhost:6274)
npx @modelcontextprotocol/inspector@latest
```
In the Inspector, set **Transport Type** to `Streamable HTTP` and **URL** to `http://localhost:5050/mcp`, and leave **Connection Type** on `Via Proxy`. Click **Connect**, then use the **Tools** and **Prompts** tabs to list and run items. The History pane shows each JSON-RPC request and response.
> Run `npx` once tonight so the package is cached, because conference Wi-Fi may be slow. If you switch the Inspector to `Direct`, the server needs CORS enabled.

## Stage script (the short version)
1. **Demo 1 (VS Code):** start `confbuddy` from `.vscode/mcp.json`, switch Copilot Chat to Agent mode, then ask:
   - "What's on after this session?"
   - "Check in Priya, Rahul and Ananya" (or use names shouted from the front row)
   - `/mcp.confbuddy.linkedin_post` with "Foundry"
2. **Demo 2 (your agent):**
   - "Who's speaking after lunch?"
   - "How many people checked in so far?" This is the same server with a different host, and the check-ins from Demo 1 are there.
3. **Demo 3 (v2.0):**
   - "Order lunch for today. Ask me for the numbers." The console shows a form; press Enter to accept 132 plates, then take a crowd vote on Veg/Jain/Mixed. 132 × ₹180 is over the ₹20,000 budget, so a **second** question asks for approval. Answer y and the order is ✅.
   - "Generate certificates for everyone." The agent runs it as an MCP Task: it shows the task id, polls, and reports ✅.
   - Optional: `demo.http` request 4 (HeaderMismatch) and request 5 (the raw `input_required` with an encrypted `requestState`).

Change `ExpectedAttendees` and `LunchBudgetRupees` in `EventStore.cs` to your real numbers.

## If VS Code doesn't show the MRTR form
That's expected if your VS Code build doesn't negotiate MCP 2026-07-28 yet. `server.IsMrtrSupported` is then `false`, so `order_lunch` returns guidance, and Copilot asks you in chat and calls the tool again with `plates` and `preference`. **Use it as a teaching moment about graceful degradation.** The console agent always uses native MRTR.
