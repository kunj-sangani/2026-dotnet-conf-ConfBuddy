using System.ComponentModel;
using System.Text;
using ModelContextProtocol.Server;

namespace ConfBuddy.Server.Tools;

[McpServerToolType]
public static class AgendaTools
{
    // DEMO 1 — the "hello world" of MCP: a C# method + two attributes = a tool any AI app can call.
    [McpServerTool(Name = "get_agenda", ReadOnly = true), Description("Gets today's full agenda for .NET Conf 2026 Pune.")]
    public static string GetAgenda(EventStore store)
    {
        var sb = new StringBuilder($"{store.EventName} — {store.Date:dddd, d MMMM yyyy}\n");
        foreach (var s in store.Agenda)
            sb.AppendLine($"{s.Start:HH\\:mm}–{s.End:HH\\:mm}  {s.Title}  ({s.Speaker})");
        return sb.ToString();
    }

    [McpServerTool(Name = "whats_next", ReadOnly = true),
     Description("Tells you which session is running now and what comes next (Pune time).")]
    public static string WhatsNext(
        EventStore store,
        [Description("Optional time in HH:mm (24h, IST). Defaults to the current time in Pune.")] string? at = null)
    {
        var now = at is not null && TimeOnly.TryParse(at, out var t) ? t : store.NowInPune();
        var current = store.Agenda.FirstOrDefault(s => now >= s.Start && now < s.End);
        var next = store.Agenda.FirstOrDefault(s => s.Start > now);

        return (current, next) switch
        {
            (null, null) => $"It's {now:HH\\:mm}. The event is over — see you at the next meetup!",
            (null, _) => $"It's {now:HH\\:mm}. Up next at {next!.Start:HH\\:mm}: {next.Title} by {next.Speaker}.",
            (_, null) => $"Now: {current.Title} ({current.Speaker}). That's the last session of the day.",
            _ => $"Now: {current.Title} ({current.Speaker}). Next at {next.Start:HH\\:mm}: {next.Title} by {next.Speaker}.",
        };
    }

    // v2.0 FEATURE — [McpHeader]: the client mirrors this argument into an HTTP header
    //   Mcp-Param-City: pune
    // so a gateway / load balancer can route by city WITHOUT parsing the JSON-RPC body.
    [McpServerTool(Name = "get_event_info", ReadOnly = true),
     Description("Gets venue and logistics for the .NET Conf 2026 community event in a given city.")]
    public static string GetEventInfo(
        EventStore store,
        [McpHeader("City"), Description("City name in lowercase, e.g. 'pune'")] string city)
    {
        if (!city.Equals("pune", StringComparison.OrdinalIgnoreCase))
            return $"This ConfBuddy instance only serves Pune. A gateway would route '{city}' to that city's server using the Mcp-Param-City header.";

        return $"{store.EventName}\nVenue: {store.Venue}\nTime: 10:00–16:00 IST\nWi-Fi: ask the organizers 😉";
    }
}
