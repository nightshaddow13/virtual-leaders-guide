using System.Globalization;
using VirtualLeadersGuide.Contracts;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One computed Session: its ordinal and clock times (ADR-0062 - never stored).</summary>
/// <param name="Number">The Session's ordinal, from 1.</param>
/// <param name="Start">When it starts.</param>
/// <param name="End">When it ends.</param>
public readonly record struct SessionSlot(int Number, DateTimeOffset Start, DateTimeOffset End);

/// <summary>A Break's place in a Round Robin's timing: the Session it follows, how long it lasts and its label (ADR-0085).</summary>
/// <param name="AfterSession">The Session it follows.</param>
/// <param name="Minutes">How long it lasts - the whole gap, in place of the changeover.</param>
/// <param name="Label">What it is called, or <see langword="null"/> to read "Break".</param>
public readonly record struct BreakGap(int AfterSession, int Minutes, string? Label)
{
    /// <summary>The name to show: <see cref="Label"/>, or "Break" when blank.</summary>
    public string Title => string.IsNullOrWhiteSpace(Label) ? RoundRobinBreakLimits.DefaultLabel : Label.Trim();
}

/// <summary>One line of the preview: a Session or a Break, with the clock span it covers.</summary>
/// <param name="Label">A Session's number, or a Break's title.</param>
/// <param name="IsBreak">Whether this is a Break.</param>
/// <param name="Span">When it runs. <see cref="SessionSlot.Number"/> is the Session's, and 0 for a Break.</param>
public readonly record struct TimelineItem(string Label, bool IsBreak, SessionSlot Span);

/// <summary>
/// Works out a Round Robin's Session times from its timing numbers and Breaks, and words them the way wireframe 7c
/// does. Pure, and mirrors the arithmetic of Api's <c>RoundRobinSchedule</c> (ADR-0085); every rendering takes the
/// viewer's own timezone (ADR-0043).
/// </summary>
public static class SessionSchedule
{
    private const string TimeFormat = "h:mm tt";

    /// <summary>Every Session's start and end.</summary>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions that no Break replaces.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <param name="breaks">The Breaks, each replacing the changeover after its Session (ADR-0085). One at or past the last Session is ignored.</param>
    /// <returns>The Sessions in order; empty for a non-positive count.</returns>
    public static IReadOnlyList<SessionSlot> Slots(
        DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes, int sessionCount,
        IEnumerable<BreakGap>? breaks = null)
    {
        Dictionary<int, int> gaps = GapsAfter(breaks);
        var slots = new List<SessionSlot>();
        DateTimeOffset start = startsAt;
        for (int number = 1; number <= sessionCount; number++)
        {
            DateTimeOffset end = start.AddMinutes(sessionMinutes);
            slots.Add(new SessionSlot(number, start, end));
            start = end.AddMinutes(gaps.GetValueOrDefault(number, changeoverMinutes));
        }

        return slots;
    }

    /// <summary>When the last Session ends - the instant that has to fit inside the Event.</summary>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions that no Break replaces.</param>
    /// <param name="sessionCount">How many Sessions, at least 1.</param>
    /// <param name="breaks">The Breaks, each replacing the changeover after its Session (ADR-0085).</param>
    /// <returns>The end of the last Session.</returns>
    public static DateTimeOffset EndsAt(
        DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes, int sessionCount,
        IEnumerable<BreakGap>? breaks = null)
    {
        IReadOnlyList<SessionSlot> slots = Slots(startsAt, sessionMinutes, changeoverMinutes, sessionCount, breaks);
        return slots.Count == 0 ? startsAt : slots[^1].End;
    }

    /// <summary>The preview's lines: each Session, with each Break that follows one between them.</summary>
    /// <param name="slots">The Sessions, as <see cref="Slots"/> worked them out with the same <paramref name="breaks"/>.</param>
    /// <param name="breaks">The Breaks. One at or past the last Session is left out.</param>
    /// <returns>Sessions and Breaks in clock order.</returns>
    public static IReadOnlyList<TimelineItem> Timeline(IReadOnlyList<SessionSlot> slots, IEnumerable<BreakGap>? breaks)
    {
        Dictionary<int, BreakGap> after = (breaks ?? []).GroupBy(b => b.AfterSession).ToDictionary(g => g.Key, g => g.First());
        var items = new List<TimelineItem>();
        foreach (SessionSlot slot in slots)
        {
            items.Add(new TimelineItem(slot.Number.ToString(CultureInfo.InvariantCulture), false, slot));
            if (slot.Number < slots.Count && after.TryGetValue(slot.Number, out BreakGap gap))
            {
                items.Add(new TimelineItem(gap.Title, true, new SessionSlot(0, slot.End, slot.End.AddMinutes(gap.Minutes))));
            }
        }

        return items;
    }

    /// <summary>One Session's (or Break's) clock range, e.g. <c>9:00–9:40</c>.</summary>
    /// <param name="slot">The Session, or a Break's span.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The range, with no AM/PM - the wireframe's compact form.</returns>
    public static string Range(SessionSlot slot, TimeZoneInfo zone) =>
        $"{Clock(slot.Start, zone, withMeridiem: false)}–{Clock(slot.End, zone, withMeridiem: false)}";

    /// <summary>The preview's summary line, e.g. <c>Runs 9:00 – 11:55 AM.</c> or <c>Runs 9:00 AM – 12:20 PM (was 11:55 AM without the break).</c></summary>
    /// <param name="slots">The Sessions.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <param name="endWithoutBreaks">When the last Session would end with no Breaks, to say how much they add; <see langword="null"/> for no comparison.</param>
    /// <param name="breakCount">How many Breaks there are, for the wording.</param>
    /// <returns>The line; empty when there are no Sessions.</returns>
    public static string RunsLine(
        IReadOnlyList<SessionSlot> slots, TimeZoneInfo zone, DateTimeOffset? endWithoutBreaks = null, int breakCount = 0)
    {
        if (slots.Count == 0)
        {
            return "";
        }

        string line = $"Runs {Span(slots[0].Start, slots[^1].End, zone)}";
        if (breakCount > 0 && endWithoutBreaks is { } without && without != slots[^1].End)
        {
            line += $" (was {Clock(without, zone, withMeridiem: true)} without the {(breakCount == 1 ? "break" : "breaks")})";
        }

        return line + ".";
    }

    /// <summary>
    /// The Round Robin page's caption, e.g. <c>4 SESSIONS · 40 MIN + 5 MIN CHANGEOVER · 9:00 AM – 12:20 PM · SNACK BREAK 10:25–10:55</c>.
    /// </summary>
    /// <param name="roundRobin">The Round Robin.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <param name="breaks">The Round Robin's Breaks, each named after the span.</param>
    /// <returns>The caption, upper-cased like the wireframe's.</returns>
    public static string TimingLine(RoundRobinDto roundRobin, TimeZoneInfo zone, IEnumerable<BreakGap>? breaks = null)
    {
        BreakGap[] gaps = [.. breaks ?? []];
        IReadOnlyList<SessionSlot> slots = Slots(
            roundRobin.StartsAt, roundRobin.SessionMinutes, roundRobin.ChangeoverMinutes, roundRobin.SessionCount, gaps);
        string sessions = roundRobin.SessionCount == 1 ? "1 SESSION" : $"{roundRobin.SessionCount} SESSIONS";
        string span = slots.Count == 0 ? "" : Span(slots[0].Start, slots[^1].End, zone).ToUpperInvariant();
        string breakNames = string.Concat(Timeline(slots, gaps)
            .Where(item => item.IsBreak)
            .Select(item => $" · {item.Label.ToUpperInvariant()} {Range(item.Span, zone)}"));
        return $"{sessions} · {roundRobin.SessionMinutes} MIN + {roundRobin.ChangeoverMinutes} MIN CHANGEOVER · {span}{breakNames}";
    }

    /// <summary>
    /// What the edit dialog warns when the Session count is lowered, e.g.
    /// <c>Going from 4 sessions to 3 removes Session 4 (11:15) from the rotation.</c>
    /// </summary>
    /// <param name="saved">The Round Robin as stored - the removed Sessions' times come from its timing, not the edited one.</param>
    /// <param name="newCount">The Session count now in the form.</param>
    /// <param name="zone">The viewer's timezone.</param>
    /// <param name="savedBreaks">The Round Robin's saved Breaks. One left without a Session after it goes too, and the warning says so.</param>
    /// <returns>The warning, or <see langword="null"/> when the count isn't lower than the stored one.</returns>
    public static string? ReductionWarning(
        RoundRobinDto saved, int newCount, TimeZoneInfo zone, IEnumerable<BreakGap>? savedBreaks = null)
    {
        int kept = Math.Max(newCount, 0);
        if (kept >= saved.SessionCount)
        {
            return null;
        }

        BreakGap[] gaps = [.. savedBreaks ?? []];
        IReadOnlyList<SessionSlot> slots = Slots(saved.StartsAt, saved.SessionMinutes, saved.ChangeoverMinutes, saved.SessionCount, gaps);
        string firstRemovedStart = Clock(slots[kept].Start, zone, withMeridiem: false);
        string removed = saved.SessionCount - kept == 1
            ? $"Session {kept + 1} ({firstRemovedStart})"
            : $"Sessions {kept + 1}–{saved.SessionCount} (from {firstRemovedStart})";

        string target = kept == 1 ? "1 session" : kept.ToString(CultureInfo.InvariantCulture);
        string warning = $"Going from {Sessions(saved.SessionCount)} to {target} removes {removed} from the rotation.";

        BreakGap[] going = [.. gaps
            .Where(b => b.AfterSession >= kept && b.AfterSession < saved.SessionCount)
            .OrderBy(b => b.AfterSession)];
        if (going.Length == 0)
        {
            return warning;
        }

        string names = string.Join(" and ", going.Select(b => $"the {b.Title.ToLowerInvariant()} after Session {b.AfterSession}"));
        return $"{warning} {char.ToUpperInvariant(names[0])}{names[1..]} {(going.Length == 1 ? "goes with it" : "go with them")}.";
    }

    private static Dictionary<int, int> GapsAfter(IEnumerable<BreakGap>? breaks) =>
        (breaks ?? []).GroupBy(b => b.AfterSession).ToDictionary(g => g.Key, g => g.First().Minutes);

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
