using System.ComponentModel;
using ModelContextProtocol.Server;

namespace ConfBuddy.Server;

// Prompts are reusable, server-authored instructions. VS Code shows them as /mcp.confbuddy.* slash commands.
[McpServerPromptType]
public static class Prompts
{
    [McpServerPrompt(Name = "linkedin_post"), Description("Drafts a LinkedIn post about a session at today's event.")]
    public static string LinkedInPost([Description("Speaker name or session topic")] string session) =>
        $"""
        Use the get_agenda tool to find the session matching "{session}" at .NET Conf 2026 Pune.
        Write a short, upbeat LinkedIn post (max 80 words) about it, crediting the speaker.
        End with #dotnetconf #dotnet #Pune. No more than two emojis.
        """;
}
