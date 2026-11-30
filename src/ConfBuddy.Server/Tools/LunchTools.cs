using System.ComponentModel;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ConfBuddy.Server.Tools;

/// <summary>
/// DEMO 3 — Multi Round-Trip Requests (MRTR), new in MCP C# SDK v2.0.
///
/// The server is STATELESS: no session, no handler waiting in memory.
/// When the tool needs a human decision it throws InputRequiredException.
/// The client asks the human, then re-sends the SAME tools/call with the answers
/// (InputResponses) plus the opaque RequestState we gave it.
///
///   Round 1: "How many plates? Veg/Jain/Non-veg/Mixed?"   (form elicitation)
///   Round 2: "That's over budget — approve anyway?"       (only if needed)
/// </summary>
[McpServerToolType]
public static class LunchTools
{
    private sealed record LunchState(int Step, int Plates, string Preference);

    [McpServerTool(Name = "order_lunch"),
     Description("Orders lunch for today's attendees from the caterer. Will confirm plate count, food preference and budget with the organizer.")]
    public static string OrderLunch(
        McpServer server,
        RequestContext<CallToolRequestParams> context,
        EventStore store,
        IDataProtectionProvider dataProtection,
        [Description("Number of plates, only if the organizer already stated it")] int? plates = null,
        [Description("Veg, Jain, Non-veg or Mixed — only if the organizer already stated it")] string? preference = null)
    {
        // requestState round-trips through the client, so treat it as untrusted: sign + encrypt it.
        var protector = dataProtection.CreateProtector("ConfBuddy.LunchState");
        var p = context.Params!;

        // ── Round 2 or 3: the client came back with answers ──────────────────────────────
        if (p.RequestState is { } token && p.InputResponses is { } answers)
        {
            var state = JsonSerializer.Deserialize<LunchState>(protector.Unprotect(token))!;

            if (state.Step == 1 && answers.TryGetValue("details", out var detailsResponse))
            {
                var details = detailsResponse.Deserialize(InputResponse.ElicitResultJsonTypeInfo);
                if (details?.IsAccepted is not true)
                    return "Lunch order cancelled by the organizer. (Brave choice.)";

                var chosenPlates = ReadInt(details.Content, "plates") ?? state.Plates;
                var chosenPreference = ReadString(details.Content, "preference") ?? state.Preference;
                return PlaceOrAskForBudget(server, store, protector, chosenPlates, chosenPreference);
            }

            if (state.Step == 2 && answers.TryGetValue("budget", out var budgetResponse))
            {
                var budget = budgetResponse.Deserialize(InputResponse.ElicitResultJsonTypeInfo);
                var approved = budget?.IsAccepted is true && ReadBool(budget.Content, "approve") is true;
                return approved
                    ? Place(store, state.Plates, state.Preference, overBudget: true)
                    : $"Order not placed. Try fewer plates — the budget is ₹{EventStore.LunchBudgetRupees:N0}.";
            }
        }

        // ── Everything already provided (works for ANY client, even old ones) ─────────────
        if (plates is > 0 && preference is not null)
            return PlaceOrAskForBudget(server, store, protector, plates.Value, preference);

        // ── Client can't do MRTR: degrade gracefully, let the model ask the human ────────
        if (!server.IsMrtrSupported)
            return "I need two things from the organizer before ordering: number of plates and preference " +
                   $"(Veg/Jain/Non-veg/Mixed). Suggested: {store.SuggestedPlates()} plates. " +
                   "Ask them, then call order_lunch again with `plates` and `preference`.";

        // ── Round 1: propose smart defaults and ask the human to confirm ─────────────────
        var suggested = plates ?? store.SuggestedPlates();
        var initialPreference = preference ?? "Veg";

        throw new InputRequiredException(
            inputRequests: new Dictionary<string, InputRequest>
            {
                ["details"] = InputRequest.ForElicitation(new ElicitRequestParams
                {
                    Message = $"🍛 Ordering lunch for {EventStore.ExpectedAttendees} RSVPs " +
                              $"({store.CheckedIn.Count} checked in). Confirm the order:",
                    RequestedSchema = new()
                    {
                        Properties =
                        {
                            ["plates"] = new ElicitRequestParams.NumberSchema
                            {
                                Title = "Plates",
                                Description = "RSVPs or check-ins, whichever is higher, + 10% buffer",
                                Minimum = 1,
                                Default = suggested,
                            },
                            ["preference"] = new ElicitRequestParams.UntitledSingleSelectEnumSchema
                            {
                                Title = "Preference",
                                Enum = ["Veg", "Jain", "Non-veg", "Mixed"],
                                Default = initialPreference,
                            },
                        },
                    },
                }),
            },
            requestState: protector.Protect(JsonSerializer.Serialize(new LunchState(1, suggested, initialPreference))));
    }

    private static string PlaceOrAskForBudget(McpServer server, EventStore store, IDataProtector protector, int plates, string preference)
    {
        var cost = EventStore.Cost(plates, preference);
        if (cost <= EventStore.LunchBudgetRupees || !server.IsMrtrSupported)
            return Place(store, plates, preference, overBudget: cost > EventStore.LunchBudgetRupees);

        // ── Round 2: a SECOND question in the same logical tool call ─────────────────────
        throw new InputRequiredException(
            inputRequests: new Dictionary<string, InputRequest>
            {
                ["budget"] = InputRequest.ForElicitation(new ElicitRequestParams
                {
                    Message = $"💸 {plates} × {preference} = ₹{cost:N0}, which is over the ₹{EventStore.LunchBudgetRupees:N0} budget. Approve anyway?",
                    RequestedSchema = new()
                    {
                        Properties =
                        {
                            ["approve"] = new ElicitRequestParams.BooleanSchema
                            {
                                Title = "Approve over-budget order",
                                Default = false,
                            },
                        },
                    },
                }),
            },
            requestState: protector.Protect(JsonSerializer.Serialize(new LunchState(2, plates, preference))));
    }

    private static string Place(EventStore store, int plates, string preference, bool overBudget)
    {
        var order = store.PlaceLunchOrder(plates, preference);
        return $"✅ Lunch ordered: {order.Plates} × {order.Preference} = ₹{order.TotalRupees:N0}" +
               (overBudget ? " (over budget — approved by organizer)." : ".") +
               " Arriving by 12:30.";
    }

    private static int? ReadInt(IDictionary<string, JsonElement>? content, string key) =>
        content?.TryGetValue(key, out var v) is true
            ? v.ValueKind switch
            {
                JsonValueKind.Number => (int)Math.Round(v.GetDouble()),
                JsonValueKind.String when int.TryParse(v.GetString(), out var i) => i,
                _ => null,
            }
            : null;

    private static string? ReadString(IDictionary<string, JsonElement>? content, string key) =>
        content?.TryGetValue(key, out var v) is true && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool? ReadBool(IDictionary<string, JsonElement>? content, string key) =>
        content?.TryGetValue(key, out var v) is true
            ? v.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => bool.TryParse(v.GetString(), out var b) && b,
                _ => null,
            }
            : null;
}
