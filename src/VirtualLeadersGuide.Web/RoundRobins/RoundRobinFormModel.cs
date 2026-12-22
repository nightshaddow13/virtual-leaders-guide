using VirtualLeadersGuide.Contracts;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One thing wrong with the timing dialog, keyed by the Api attribute it concerns.</summary>
/// <param name="Field">The attribute name (<c>startsAt</c>, <c>sessionCount</c>, ...), matching the tail of Api's error pointer.</param>
/// <param name="Message">What to tell the Director.</param>
public readonly record struct FormError(string Field, string Message);

/// <summary>
/// One row of the dialog's Breaks list - a saved Break, which the Director can change or remove, or one still to be
/// added (P7-18, #247; VLG-1-7-19, #248). A saved row remembers what is stored, so the dialog can tell what changed.
/// </summary>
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

    /// <summary>The Session the stored Break follows. Meaningful only when <see cref="IsSaved"/>.</summary>
    public int SavedAfterSession { get; private set; }

    /// <summary>The stored length, in minutes. Meaningful only when <see cref="IsSaved"/>.</summary>
    public int SavedMinutes { get; private set; }

    /// <summary>The stored label, or <see langword="null"/>. Meaningful only when <see cref="IsSaved"/>.</summary>
    public string? SavedLabel { get; private set; }

    /// <summary>Whether this row is already stored.</summary>
    public bool IsSaved => SavedId is not null;

    /// <summary>Whether this saved row's Session, length or label differs from what is stored. The label is compared trimmed, a blank one as none.</summary>
    public bool IsChanged =>
        IsSaved
        && (AfterSession != SavedAfterSession || Minutes != SavedMinutes || NormalizeLabel(Label) != NormalizeLabel(SavedLabel));

    /// <summary>Whether this saved row moves to a different gap, freeing the one it stands on.</summary>
    public bool Moves => IsSaved && AfterSession != SavedAfterSession;

    /// <summary>Remembers the row's current values as the stored ones, after a write has landed.</summary>
    /// <param name="id">The stored Break's id.</param>
    public void MarkSaved(Guid id)
    {
        SavedId = id;
        SavedAfterSession = AfterSession;
        SavedMinutes = Minutes;
        SavedLabel = Label;
    }

    /// <summary>This row as it is stored.</summary>
    /// <returns>The gap it fills in the saved timing.</returns>
    public BreakGap ToSavedGap() => new(SavedAfterSession, SavedMinutes, SavedLabel);

    private static string? NormalizeLabel(string? label) => string.IsNullOrWhiteSpace(label) ? null : label.Trim();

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

    /// <summary>Saved Breaks the Director has removed in this dialog, still stored until the save deletes them.</summary>
    public List<BreakRow> RemovedBreaks { get; } = [];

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
            var row = new BreakRow { AfterSession = saved.AfterSession, Minutes = saved.Minutes, Label = saved.Label };
            row.MarkSaved(saved.Id);
            model.Breaks.Add(row);
        }

        return model;
    }

    /// <summary>The Breaks that still have a Session after them and so count toward the times - a saved one the lowered count leaves behind goes with the save.</summary>
    /// <returns>Each such row's gap, in row order.</returns>
    public IReadOnlyList<BreakGap> ActiveGaps() =>
        [.. Breaks.Where(IsActive).Select(row => row.ToGap())];

    /// <summary>Every Break as it is stored now: the saved rows as they were loaded, plus the ones removed in this dialog.</summary>
    /// <returns>The stored gaps, for the warning that is worked out from the saved timing.</returns>
    public IReadOnlyList<BreakGap> StoredGaps() =>
        [.. Breaks.Concat(RemovedBreaks).Where(row => row.IsSaved).Select(row => row.ToSavedGap())];

    /// <summary>Whether Api deletes this saved row with the save: its stored Session is no longer before the last one.</summary>
    /// <param name="row">A row of <see cref="Breaks"/>.</param>
    /// <returns><see langword="true"/> when the lowered count leaves the stored Break without a Session after it.</returns>
    public bool GoesWithRemovedSession(BreakRow row) => row.IsSaved && row.SavedAfterSession >= SessionCount;

    private bool IsActive(BreakRow row) =>
        !GoesWithRemovedSession(row)
        && row.AfterSession >= 1 && row.AfterSession < SessionCount
        && row.Minutes is >= RoundRobinBreakLimits.MinMinutes and <= RoundRobinBreakLimits.MaxMinutes;

    /// <summary>Drops a row from the list. A saved one is remembered, to be deleted when the dialog saves.</summary>
    /// <param name="row">The row to remove.</param>
    public void RemoveBreak(BreakRow row)
    {
        if (Breaks.Remove(row) && row.IsSaved)
        {
            RemovedBreaks.Add(row);
        }
    }

    /// <summary>The saved rows whose Session, length or label the Director changed, and that still have a Session after them.</summary>
    /// <returns>The rows to PATCH, in row order.</returns>
    public IReadOnlyList<BreakRow> ChangedBreaks() =>
        [.. Breaks.Where(row => row.IsChanged && IsActive(row))];

    /// <summary>
    /// Splits <see cref="ChangedBreaks"/> into the ones to send before the Round Robin's own timing and the ones to send
    /// after it (ADR-0085's amendment). Api checks every write for fit against what is stored at that moment, so a
    /// change that doesn't lengthen the day and lands on a Session that already exists goes first - letting a longer
    /// timing fit - and the rest go after. Within each list, a row that moves onto a gap another changed row is leaving
    /// comes after that row.
    /// </summary>
    /// <param name="storedSessionCount">How many Sessions the Round Robin has as stored, before this save.</param>
    /// <returns>The rows to send before the timing, and the rows to send after it.</returns>
    public (IReadOnlyList<BreakRow> BeforeTiming, IReadOnlyList<BreakRow> AfterTiming) OrderedChanges(int storedSessionCount)
    {
        IReadOnlyList<BreakRow> changed = ChangedBreaks();
        HashSet<BreakRow> before = [.. changed.Where(row => row.Minutes <= row.SavedMinutes && row.AfterSession < storedSessionCount)];

        bool demoted;
        do
        {
            demoted = false;
            foreach (BreakRow row in before.ToList())
            {
                if (Leaving(changed, row).Any(leaving => !before.Contains(leaving)))
                {
                    before.Remove(row);
                    demoted = true;
                }
            }
        }
        while (demoted);

        return (Sequence(changed.Where(before.Contains).ToList()), Sequence(changed.Where(row => !before.Contains(row)).ToList()));
    }

    /// <summary>The changed rows currently standing on the gap <paramref name="row"/> is moving onto - they have to move out first.</summary>
    private static IEnumerable<BreakRow> Leaving(IReadOnlyList<BreakRow> changed, BreakRow row) =>
        changed.Where(other => other != row && other.Moves && other.SavedAfterSession == row.AfterSession);

    /// <summary>Puts the rows in send order: a row waits for the ones it depends on, otherwise the biggest shortening goes first.</summary>
    private static List<BreakRow> Sequence(List<BreakRow> rows)
    {
        var remaining = rows.OrderBy(row => row.Minutes - row.SavedMinutes).ThenBy(row => row.AfterSession).ToList();
        var ordered = new List<BreakRow>();
        while (remaining.Count > 0)
        {
            BreakRow next = remaining.FirstOrDefault(row => !Leaving(remaining, row).Any()) ?? remaining[0];
            remaining.Remove(next);
            ordered.Add(next);
        }

        return ordered;
    }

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
    /// A saved row the lowered count leaves behind is skipped: the save drops it. Every other row, saved or not, is
    /// checked the way Api checks it - a Session after it, its length, its label, and that no other row already holds
    /// the gap. Two saved rows swapping gaps are refused too: Api would collide on the first write
    /// (<see cref="SwapsWithAnotherRow"/>).
    /// </remarks>
    private void AddBreakErrors(List<FormError> errors)
    {
        for (int index = 0; index < Breaks.Count; index++)
        {
            BreakRow row = Breaks[index];
            if (GoesWithRemovedSession(row))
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
            else if (Breaks.Take(index).Any(other => !GoesWithRemovedSession(other) && other.AfterSession == row.AfterSession))
            {
                errors.Add(new(BreakRow.ErrorKey(index, "afterSession"),
                    $"There's already a break after Session {row.AfterSession}. Pick another session or lengthen that one."));
            }
            else if (SwapsWithAnotherRow(index))
            {
                errors.Add(new(BreakRow.ErrorKey(index, "afterSession"),
                    "Two breaks can't swap places in one save. Remove one and add it again."));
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

    /// <summary>
    /// Whether the saved row at <paramref name="index"/> closes a cycle of moves among saved rows - each moving onto the
    /// gap the next one leaves - and no earlier row in the cycle does. The error lands on the cycle's last row, so a swap
    /// is reported once.
    /// </summary>
    private bool SwapsWithAnotherRow(int index)
    {
        BreakRow start = Breaks[index];
        if (!start.Moves)
        {
            return false;
        }

        BreakRow current = start;
        for (int step = 0; step < Breaks.Count; step++)
        {
            BreakRow? next = Breaks.FirstOrDefault(other => other != current && other.Moves && other.SavedAfterSession == current.AfterSession);
            if (next is null)
            {
                return false;
            }

            if (next == start)
            {
                return Breaks.IndexOf(start) == CycleLastIndex(start);
            }

            current = next;
        }

        return false;
    }

    /// <summary>The highest row index among the rows of the cycle that <paramref name="start"/> is on.</summary>
    private int CycleLastIndex(BreakRow start)
    {
        int last = Breaks.IndexOf(start);
        BreakRow current = start;
        do
        {
            current = Breaks.First(other => other != current && other.Moves && other.SavedAfterSession == current.AfterSession);
            last = Math.Max(last, Breaks.IndexOf(current));
        }
        while (current != start);

        return last;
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
