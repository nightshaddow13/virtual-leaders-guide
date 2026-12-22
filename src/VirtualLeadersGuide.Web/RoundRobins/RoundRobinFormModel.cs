using VirtualLeadersGuide.Contracts;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One thing wrong with the timing dialog, keyed by the Api attribute it concerns.</summary>
/// <param name="Field">The attribute name (<c>startsAt</c>, <c>sessionCount</c>, ...), matching the tail of Api's error pointer.</param>
/// <param name="Message">What to tell the Director.</param>
public readonly record struct FormError(string Field, string Message);

/// <summary>One row of the dialog's Breaks list - a saved Break (read-only here) or one still to be added (P7-18, #247).</summary>
public sealed class BreakRow
{
    /// <summary>The saved Break's id, or <see langword="null"/> for a row not yet saved.</summary>
    public Guid? SavedId { get; set; }

    /// <summary>The Session this Break follows.</summary>
    public int AfterSession { get; set; }

    /// <summary>How long it lasts, in minutes.</summary>
    public int Minutes { get; set; } = RoundRobinLimits.DefaultBreakMinutes;

    /// <summary>What it is called; blank reads "Break".</summary>
    public string? Label { get; set; }

    /// <summary>Whether this row is already stored. Saved rows are read-only until P7-19 (#248).</summary>
    public bool IsSaved => SavedId is not null;

    /// <summary>The key a row's errors carry, e.g. <c>break0.minutes</c>.</summary>
    /// <param name="index">The row's position in <see cref="RoundRobinFormModel.Breaks"/>.</param>
    /// <param name="field">The attribute: <c>afterSession</c>, <c>minutes</c> or <c>label</c>.</param>
    /// <returns>The error field key.</returns>
    public static string ErrorKey(int index, string field) => $"break{index}.{field}";

    /// <summary>This row as the schedule arithmetic takes it.</summary>
    /// <returns>The gap it fills.</returns>
    public BreakGap ToGap() => new(AfterSession, Minutes, Label);
}

/// <summary>
/// The timing dialog's values (create and edit) and the checks Api repeats on the server (P7-6, #150; P7-7, #151): ranges, and that the whole
/// rotation fits inside whichever Event dates are set. Checking here too means a Director sees the problem as they
/// type; Api's 422 stays the authority.
/// </summary>
public sealed class RoundRobinFormModel
{
    /// <summary>The grid's heading; blank means "Rotation".</summary>
    public string? Name { get; set; }

    /// <summary>When Session 1 starts, as a wall-clock reading in the viewer's zone.</summary>
    public DateTime? StartsAtLocal { get; set; }

    /// <summary>How many Sessions.</summary>
    public int SessionCount { get; set; } = RoundRobinLimits.DefaultSessionCount;

    /// <summary>Each Session's length, in minutes.</summary>
    public int SessionMinutes { get; set; } = RoundRobinLimits.DefaultSessionMinutes;

    /// <summary>The gap between Sessions, in minutes.</summary>
    public int ChangeoverMinutes { get; set; } = RoundRobinLimits.DefaultChangeoverMinutes;

    /// <summary>The Breaks list: saved rows first, then the ones the Director has added in this dialog.</summary>
    public List<BreakRow> Breaks { get; } = [];

    /// <summary>Fills the form from a stored Round Robin, for the edit dialog.</summary>
    /// <param name="roundRobin">The Round Robin as stored.</param>
    /// <param name="zone">The viewer's timezone - the stored UTC start is shown as their wall clock.</param>
    /// <param name="breaks">The Round Robin's saved Breaks, shown as read-only rows.</param>
    /// <returns>A model holding the Round Robin's values.</returns>
    public static RoundRobinFormModel From(RoundRobinDto roundRobin, TimeZoneInfo zone, IEnumerable<RoundRobinBreakDto>? breaks = null)
    {
        var model = new RoundRobinFormModel
        {
            Name = roundRobin.Name,
            StartsAtLocal = SessionSchedule.ToWallClock(roundRobin.StartsAt, zone),
            SessionCount = roundRobin.SessionCount,
            SessionMinutes = roundRobin.SessionMinutes,
            ChangeoverMinutes = roundRobin.ChangeoverMinutes
        };
        foreach (RoundRobinBreakDto saved in (breaks ?? []).OrderBy(b => b.AfterSession))
        {
            model.Breaks.Add(new BreakRow { SavedId = saved.Id, AfterSession = saved.AfterSession, Minutes = saved.Minutes, Label = saved.Label });
        }

        return model;
    }

    /// <summary>The Breaks that still have a Session after them and so count toward the times - a saved one the lowered count leaves behind goes with the save.</summary>
    /// <returns>Each such row's gap, in row order.</returns>
    public IReadOnlyList<BreakGap> ActiveGaps() =>
        [.. Breaks.Where(IsActive).Select(row => row.ToGap())];

    private bool IsActive(BreakRow row) =>
        row.AfterSession >= 1 && row.AfterSession < SessionCount
        && row.Minutes is >= RoundRobinBreakLimits.MinMinutes and <= RoundRobinBreakLimits.MaxMinutes;

    /// <summary>The first gap with no Break, or <see langword="null"/> when every gap is taken (or there is only one Session).</summary>
    /// <returns>A Session number to put a new Break after.</returns>
    public int? FirstFreeGap()
    {
        for (int session = 1; session < SessionCount; session++)
        {
            if (Breaks.All(row => row.AfterSession != session))
            {
                return session;
            }
        }

        return null;
    }

    /// <summary>Whether "+ Add a break" has somewhere to put one.</summary>
    public bool CanAddBreak => FirstFreeGap() is not null;

    /// <summary>Adds an unsaved row at the first free gap, <see cref="RoundRobinLimits.DefaultBreakMinutes"/> long.</summary>
    /// <returns>The new row, or <see langword="null"/> when <see cref="CanAddBreak"/> is false.</returns>
    public BreakRow? AddBreak()
    {
        if (FirstFreeGap() is not { } gap)
        {
            return null;
        }

        var row = new BreakRow { AfterSession = gap, Minutes = RoundRobinLimits.DefaultBreakMinutes };
        Breaks.Add(row);
        return row;
    }

    /// <summary>The rows still to be sent to Api, in Session order.</summary>
    /// <returns>The unsaved rows that still have a Session after them.</returns>
    public IReadOnlyList<BreakRow> UnsavedBreaks() =>
        [.. Breaks.Where(row => !row.IsSaved && IsActive(row)).OrderBy(row => row.AfterSession)];

    /// <summary>Pins a typed Session count into the allowed range - typing 7 or more snaps to 6.</summary>
    /// <param name="value">What was typed.</param>
    /// <returns>The value, between <see cref="RoundRobinLimits.MinSessionCount"/> and <see cref="RoundRobinLimits.MaxSessionCount"/>.</returns>
    public static int ClampSessionCount(int value) =>
        Math.Clamp(value, RoundRobinLimits.MinSessionCount, RoundRobinLimits.MaxSessionCount);

    /// <summary>The Session times these values give, or none when no valid start is set.</summary>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The Sessions in order.</returns>
    public IReadOnlyList<SessionSlot> Slots(TimeZoneInfo zone) =>
        StartsAtLocal is { } start && IsTimingInRange()
            ? SessionSchedule.Slots(SessionSchedule.ToUtc(start, zone), SessionMinutes, ChangeoverMinutes, SessionCount, ActiveGaps())
            : [];

    /// <summary>The preview's lines - Sessions with their Breaks between - or none when no valid start is set.</summary>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>Sessions and Breaks in clock order.</returns>
    public IReadOnlyList<TimelineItem> Timeline(TimeZoneInfo zone) => SessionSchedule.Timeline(Slots(zone), ActiveGaps());

    /// <summary>When the last Session would end with no Breaks, for the preview's "was ..." note.</summary>
    /// <param name="zone">The viewer's timezone.</param>
    /// <returns>The end, or <see langword="null"/> when no valid start is set.</returns>
    public DateTimeOffset? EndWithoutBreaks(TimeZoneInfo zone) =>
        StartsAtLocal is { } start && IsTimingInRange()
            ? SessionSchedule.EndsAt(SessionSchedule.ToUtc(start, zone), SessionMinutes, ChangeoverMinutes, SessionCount)
            : null;

    /// <summary>Checks every value.</summary>
    /// <param name="eventStartsAt">The Event's start, or <see langword="null"/> if none - then there is no lower bound.</param>
    /// <param name="eventEndsAt">The Event's end, or <see langword="null"/> if none - then there is no upper bound.</param>
    /// <param name="zone">The viewer's timezone, for wording times the way the Director reads them.</param>
    /// <returns>Every problem found; empty when the values are good to send.</returns>
    public IReadOnlyList<FormError> Validate(DateTimeOffset? eventStartsAt, DateTimeOffset? eventEndsAt, TimeZoneInfo zone)
    {
        var errors = new List<FormError>();

        if (Name is { Length: > RoundRobinLimits.MaxNameLength })
        {
            errors.Add(new("name", $"Keep the name to {RoundRobinLimits.MaxNameLength} characters."));
        }

        AddRangeError(errors, "sessionCount", "Sessions", SessionCount, RoundRobinLimits.MinSessionCount, RoundRobinLimits.MaxSessionCount, "");
        AddRangeError(errors, "sessionMinutes", "Session length", SessionMinutes, RoundRobinLimits.MinSessionMinutes, RoundRobinLimits.MaxSessionMinutes, " minutes");
        AddRangeError(errors, "changeoverMinutes", "Changeover", ChangeoverMinutes, RoundRobinLimits.MinChangeoverMinutes, RoundRobinLimits.MaxChangeoverMinutes, " minutes");
        AddBreakErrors(errors);

        if (StartsAtLocal is not { } local)
        {
            errors.Add(new("startsAt", "Pick when the first session starts."));
        }
        else if (IsTimingInRange())
        {
            DateTimeOffset start = SessionSchedule.ToUtc(local, zone);
            DateTimeOffset end = SessionSchedule.EndsAt(start, SessionMinutes, ChangeoverMinutes, SessionCount, ActiveGaps());

            if (eventStartsAt is { } eventStart && start < eventStart)
            {
                errors.Add(new("startsAt",
                    $"The first session can't start before the Event does ({SessionSchedule.DateAndTime(eventStart, zone)})."));
            }
            else if (eventEndsAt is { } eventEnd && end > eventEnd)
            {
                string sessions = SessionCount == 1 ? "1 session" : $"{SessionCount} sessions";
                int breakCount = ActiveGaps().Count;
                if (breakCount > 0)
                {
                    sessions += breakCount == 1 ? " and 1 break" : $" and {breakCount} breaks";
                }

                errors.Add(new("startsAt",
                    $"{sessions} would end at {SessionSchedule.DateAndTime(end, zone)}, after the Event ends ({SessionSchedule.DateAndTime(eventEnd, zone)}). Start earlier or run fewer sessions."));
            }
        }

        return errors;
    }

    /// <remarks>
    /// Saved rows are never re-checked: Api already accepted them, and one the lowered count leaves behind is simply
    /// dropped by the save. An unsaved row is checked the way Api checks it - a Session after it, its length, its label,
    /// and that no other row already holds the gap.
    /// </remarks>
    private void AddBreakErrors(List<FormError> errors)
    {
        for (int index = 0; index < Breaks.Count; index++)
        {
            BreakRow row = Breaks[index];
            if (row.IsSaved)
            {
                continue;
            }

            if (row.AfterSession < 1 || row.AfterSession >= SessionCount)
            {
                errors.Add(new(BreakRow.ErrorKey(index, "afterSession"),
                    SessionCount <= 1
                        ? "One session has no gap for a break."
                        : $"Pick a session from 1 to {SessionCount - 1}; there is no break after the last one."));
            }
            else if (Breaks.Take(index).Any(other => other.AfterSession == row.AfterSession))
            {
                errors.Add(new(BreakRow.ErrorKey(index, "afterSession"),
                    $"There's already a break after Session {row.AfterSession}. Pick another session or lengthen that one."));
            }

            if (row.Minutes is < RoundRobinBreakLimits.MinMinutes or > RoundRobinBreakLimits.MaxMinutes)
            {
                errors.Add(new(BreakRow.ErrorKey(index, "minutes"),
                    $"A break lasts {RoundRobinBreakLimits.MinMinutes} to {RoundRobinBreakLimits.MaxMinutes} minutes."));
            }

            if (row.Label is { Length: > RoundRobinBreakLimits.MaxLabelLength })
            {
                errors.Add(new(BreakRow.ErrorKey(index, "label"),
                    $"Keep the label to {RoundRobinBreakLimits.MaxLabelLength} characters."));
            }
        }
    }

    private bool IsTimingInRange() =>
        SessionCount is >= RoundRobinLimits.MinSessionCount and <= RoundRobinLimits.MaxSessionCount
        && SessionMinutes is >= RoundRobinLimits.MinSessionMinutes and <= RoundRobinLimits.MaxSessionMinutes
        && ChangeoverMinutes is >= RoundRobinLimits.MinChangeoverMinutes and <= RoundRobinLimits.MaxChangeoverMinutes;

    private static void AddRangeError(
        List<FormError> errors, string field, string label, int value, int min, int max, string unit)
    {
        if (value < min || value > max)
        {
            errors.Add(new(field, $"{label} must be {min} to {max}{unit}."));
        }
    }
}
