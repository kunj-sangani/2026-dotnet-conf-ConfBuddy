using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ConfBuddy.Server.Tools;

/// <summary>
/// DEMO 4 — Tasks extension (ModelContextProtocol.Extensions.Tasks, SEP-2663).
///
/// Nothing task-specific in this method! Because Program.cs calls .WithTasks(store),
/// when a client opts in (CallToolAsTaskAsync / CallToolWithPollingAsync) the SDK runs
/// this in the background and the client polls tasks/get. Clients that don't opt in
/// just get a normal (slow) synchronous call.
/// </summary>
[McpServerToolType]
public static class CertificateTools
{
    [McpServerTool(Name = "generate_certificates"),
     Description("Generates participation certificates for every attendee (RSVPs + walk-ins). Takes a while.")]
    public static async Task<string> GenerateCertificates(
        EventStore store,
        IProgress<ProgressNotificationValue> progress,
        CancellationToken cancellationToken,
        [Description("Optional short line printed on each certificate")] string? tagline = null)
    {
        var names = store.CheckedIn
            .Concat(Enumerable.Range(1, EventStore.ExpectedAttendees).Select(i => $"Attendee {i:000}"))
            .Take(Math.Max(EventStore.ExpectedAttendees, store.CheckedIn.Count))
            .ToList();

        for (var i = 0; i < names.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(60, cancellationToken);          // pretend we're rendering a PDF
            if (i % 10 == 0)
                progress.Report(new() { Progress = i, Total = names.Count, Message = $"Rendering {names[i]}" });
        }

        var sample = store.CheckedIn.FirstOrDefault() ?? "Attendee 001";
        return $"""
            🎓 Generated {names.Count} certificates.
            Sample: "This certifies that {sample} survived {store.EventName} — and the lunch queue."
            {(tagline is null ? "" : $"Tagline: {tagline}")}
            """;
    }
}
