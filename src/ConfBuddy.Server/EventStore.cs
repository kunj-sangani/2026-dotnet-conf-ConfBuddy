using System.Collections.Concurrent;

namespace ConfBuddy.Server;

public sealed record Session(TimeOnly Start, TimeOnly End, string Title, string Speaker);

public sealed record LunchOrder(int Plates, string Preference, int TotalRupees, DateTimeOffset PlacedAt);

/// <summary>
/// In-memory event data. In real life this is a database, Meetup API, a SharePoint list…
/// Swap it out — the MCP tools don't care.
/// </summary>
public sealed class EventStore
{
    // DEMO NUMBERS — change these to your real RSVP count and catering budget before the talk.
    public const int ExpectedAttendees = 120;
    public const int LunchBudgetRupees = 20_000;

    public static readonly IReadOnlyDictionary<string, int> PricePerPlate = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Veg"] = 180,
        ["Jain"] = 180,
        ["Non-veg"] = 250,
        ["Mixed"] = 220,
    };

    public static readonly TimeZoneInfo Ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

    public string EventName => ".NET Conf 2026 Pune";
    public DateOnly Date => new(2026, 11, 28);
    public string Venue => "AIT Global India Pvt. Ltd., 11th Floor, Nyati Enthral, Kharadi, Pune";

    public IReadOnlyList<Session> Agenda { get; } =
    [
        new(new(10, 00), new(10, 30), "Registration, Welcome, and Introduction", "Nanddeep Nachan & Siddharth Vaghasia"),
        new(new(10, 30), new(11, 30), "Building AI Agents with MCP C# SDK v2.0", "Kunj Sangani"),
        new(new(11, 30), new(12, 30), "AI Agents in Production: Architecture Patterns for Applications That Actually Ship", "Sidhant Pande"),
        new(new(12, 30), new(13, 30), "Lunch", "The caterer (hopefully)"),
        new(new(13, 30), new(14, 30), "Accelerated Development using Microsoft Foundry", "Siddharth Madhok"),
        new(new(14, 30), new(15, 30), "Creating a custom Microsoft Fabric Data Factory MCP server in Microsoft Agent Framework", "Sachin Nandanwar"),
        new(new(15, 30), new(16, 00), "Closing Notes", "Smita Nachan & Kunj Sangani"),
    ];

    private readonly ConcurrentDictionary<string, DateTimeOffset> _checkedIn = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LunchOrder> _lunchOrders = [];
    private readonly Lock _lock = new();

    public TimeOnly NowInPune() => TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Ist).DateTime);

    public bool CheckIn(string name) => _checkedIn.TryAdd(name.Trim(), DateTimeOffset.UtcNow);

    public IReadOnlyCollection<string> CheckedIn => _checkedIn.Keys.Order().ToList();

    /// <summary>Smart default for lunch: whichever is bigger (RSVPs or check-ins) + 10% buffer.</summary>
    public int SuggestedPlates() => (int)Math.Ceiling(Math.Max(ExpectedAttendees, _checkedIn.Count) * 1.1);

    public static int Cost(int plates, string preference) =>
        plates * (PricePerPlate.TryGetValue(preference, out var p) ? p : PricePerPlate["Mixed"]);

    public LunchOrder PlaceLunchOrder(int plates, string preference)
    {
        var order = new LunchOrder(plates, preference, Cost(plates, preference), DateTimeOffset.UtcNow);
        lock (_lock) { _lunchOrders.Add(order); }
        return order;
    }
}
