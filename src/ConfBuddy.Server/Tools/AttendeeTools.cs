using System.ComponentModel;
using ModelContextProtocol.Server;

namespace ConfBuddy.Server.Tools;

[McpServerToolType]
public static class AttendeeTools
{
    [McpServerTool(Name = "check_in", Idempotent = true), Description("Checks an attendee in at the venue.")]
    public static string CheckIn(EventStore store, [Description("Attendee's name")] string name)
    {
        var isNew = store.CheckIn(name);
        return isNew
            ? $"Welcome {name}! {store.CheckedIn.Count} people checked in so far."
            : $"{name} was already checked in. {store.CheckedIn.Count} people checked in so far.";
    }

    [McpServerTool(Name = "attendance", ReadOnly = true), Description("How many people have checked in, versus RSVPs.")]
    public static string Attendance(EventStore store) =>
        $"{store.CheckedIn.Count} checked in, {EventStore.ExpectedAttendees} RSVPs. " +
        (store.CheckedIn.Count > 0 ? $"Latest: {string.Join(", ", store.CheckedIn.TakeLast(5))}" : "");
}
