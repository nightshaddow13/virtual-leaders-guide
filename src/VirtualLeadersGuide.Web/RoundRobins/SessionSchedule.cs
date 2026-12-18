using System.Globalization;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One computed Session: its ordinal and clock times (ADR-0062 - never stored).</summary>
/// <param name="Number">The Session's ordinal, from 1.</param>
/// <param name="Start">When it starts.</param>
/// <param name="End">When it ends.</param>
public readonly record struct SessionSlot(int Number, DateTimeOffset Start, DateTimeOffset End);

/// <summary>
/// Works out a Round Robin's Session times from its four timing numbers, and words them the way wireframe 7c does.
/// Pure, and mirrors the arithmetic of Api's <c>RoundRobin.EndsAt</c>; every rendering takes the viewer's own
/// timezone (ADR-0043).
/// </summary>
public static class SessionSchedule
{
    private const string TimeFormat = "h:mm tt";

    /// <summary>Every Session's start and end.</summary>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <returns>The Sessions in order; empty for a non-positive count.</returns>
    public static IReadOnlyList<SessionSlot> Slots(
        DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes, int sessionCount) =>
        [.. Enumerable.Range(0, Math.Max(sessionCount, 0)).Select(index =>
        {
            DateTimeOffset start = startsAt.AddMinutes(index * (sessionMinutes + changeoverMinutes));
            return new SessionSlot(index + 1, start, start.AddMinutes(sessionMinutes));
        })];

    /// <summary>When the last Session ends - the instant that has to fit inside the Event.</summary>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions.</param>
    /// <param name="sessionCount">How many Sessions, at least 1.</param>
    /// <returns>The end of the last Session.</returns>
    public static DateTimeOffset EndsAt(DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes, int sessionCount) =>
        startsAt.AddMinutes((sessionCount - 1) * (sessionMinutes + changeoverMinutes) + sessionMinutes);

    /// <summary>One Session's clock range, e.g. <c>9:00–9:40</c>.</summary>
    /// <param name="slot">The Session.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The range, with no AM/PM - the wireframe's compact form.</returns>
    public static string Range(SessionSlot slot, TimeZoneInfo zone) =>
        $"{Clock(slot.Start, zone, withMeridiem: false)}–{Clock(slot.End, zone, withMeridiem: false)}";

    /// <summary>The preview's summary line, e.g. <c>Runs 9:00 – 11:55 AM.</c> or <c>Runs 9:00 AM – 12:20 PM.</c></summary>
    /// <param name="slots">The Sessions.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The line; empty when there are no Sessions.</returns>
    public static string RunsLine(IReadOnlyList<SessionSlot> slots, TimeZoneInfo zone) =>
        slots.Count == 0 ? "" : $"Runs {Span(slots[0].Start, slots[^1].End, zone)}.";

    /// <summary>The Round Robin page's caption, e.g. <c>4 SESSIONS · 40 MIN + 5 MIN CHANGEOVER · 9:00 – 11:55 AM</c>.</summary>
    /// <param name="roundRobin">The Round Robin.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The caption, upper-cased like the wireframe's.</returns>
    public static string TimingLine(RoundRobinDto roundRobin, TimeZoneInfo zone)
    {
        IReadOnlyList<SessionSlot> slots = Slots(
            roundRobin.StartsAt, roundRobin.SessionMinutes, roundRobin.ChangeoverMinutes, roundRobin.SessionCount);
        string sessions = roundRobin.SessionCount == 1 ? "1 SESSION" : $"{roundRobin.SessionCount} SESSIONS";
        string span = slots.Count == 0 ? "" : Span(slots[0].Start, slots[^1].End, zone).ToUpperInvariant();
        return $"{sessions} · {roundRobin.SessionMinutes} MIN + {roundRobin.ChangeoverMinutes} MIN CHANGEOVER · {span}";
    }

    /// <summary>
    /// What the edit dialog warns when the Session count is lowered, e.g.
    /// <c>Going from 4 sessions to 3 removes Session 4 (11:15) from the rotation.</c>
    /// </summary>
    /// <param name="saved">The Round Robin as stored - the removed Sessions' times come from its timing, not the edited one.</param>
    /// <param name="newCount">The Session count now in the form.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The warning, or <see langword="null"/> when the count isn't lower than the stored one.</returns>
    public static string? ReductionWarning(RoundRobinDto saved, int newCount, TimeZoneInfo zone)
    {
        int kept = Math.Max(newCount, 0);
        if (kept >= saved.SessionCount)
        {
            return null;
        }

        IReadOnlyList<SessionSlot> slots = Slots(saved.StartsAt, saved.SessionMinutes, saved.ChangeoverMinutes, saved.SessionCount);
        string firstRemovedStart = Clock(slots[kept].Start, zone, withMeridiem: false);
        string removed = saved.SessionCount - kept == 1
            ? $"Session {kept + 1} ({firstRemovedStart})"
            : $"Sessions {kept + 1}–{saved.SessionCount} (from {firstRemovedStart})";

        string target = kept == 1 ? "1 session" : kept.ToString(CultureInfo.InvariantCulture);
        return $"Going from {Sessions(saved.SessionCount)} to {target} removes {removed} from the rotation.";
    }

    private static string Sessions(int count) => count == 1 ? "1 session" : $"{count} sessions";

    /// <summary>A whole instant as the viewer reads it, e.g. <c>Jun 14, 2:00 PM</c>.</summary>
    /// <param name="instant">The instant.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The date and time.</returns>
    public static string DateAndTime(DateTimeOffset instant, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(instant, zone).ToString("MMM d, " + TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>The wall-clock reading <paramref name="instant"/> has in <paramref name="zone"/> - what a <c>datetime-local</c> input holds.</summary>
    /// <param name="instant">The instant.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>A <see cref="DateTimeKind.Unspecified"/> clock reading.</returns>
    public static DateTime ToWallClock(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(instant, zone).DateTime, DateTimeKind.Unspecified);

    /// <summary>The instant a wall-clock reading in <paramref name="zone"/> names - the inverse of <see cref="ToWallClock"/>.</summary>
    /// <param name="wallClock">What a <c>datetime-local</c> input hands back: a clock reading with no zone of its own.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The UTC instant.</returns>
    public static DateTimeOffset ToUtc(DateTime wallClock, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified)).ToUniversalTime();
    }

    private static string Span(DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone)
    {
        DateTimeOffset localStart = TimeZoneInfo.ConvertTime(start, zone);
        DateTimeOffset localEnd = TimeZoneInfo.ConvertTime(end, zone);
        bool sameMeridiem = (localStart.Hour < 12) == (localEnd.Hour < 12);
        return $"{Clock(start, zone, withMeridiem: !sameMeridiem)} – {Clock(end, zone, withMeridiem: true)}";
    }

    private static string Clock(DateTimeOffset instant, TimeZoneInfo zone, bool withMeridiem) =>
        TimeZoneInfo.ConvertTime(instant, zone).ToString(withMeridiem ? TimeFormat : "h:mm", CultureInfo.InvariantCulture);
}
