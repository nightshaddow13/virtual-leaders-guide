namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One thing wrong with the timing dialog, keyed by the Api attribute it concerns.</summary>
/// <param name="Field">The attribute name (<c>startsAt</c>, <c>sessionCount</c>, ...), matching the tail of Api's error pointer.</param>
/// <param name="Message">What to tell the Director.</param>
public readonly record struct FormError(string Field, string Message);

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

    /// <summary>Fills the form from a stored Round Robin, for the edit dialog.</summary>
    /// <param name="roundRobin">The Round Robin as stored.</param>
    /// <param name="zone">The viewer's timezone - the stored UTC start is shown as their wall clock.</param>
    /// <returns>A model holding the Round Robin's values.</returns>
    public static RoundRobinFormModel From(RoundRobinDto roundRobin, TimeZoneInfo zone) => new()
    {
        Name = roundRobin.Name,
        StartsAtLocal = SessionSchedule.ToWallClock(roundRobin.StartsAt, zone),
        SessionCount = roundRobin.SessionCount,
        SessionMinutes = roundRobin.SessionMinutes,
        ChangeoverMinutes = roundRobin.ChangeoverMinutes
    };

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
            ? SessionSchedule.Slots(SessionSchedule.ToUtc(start, zone), SessionMinutes, ChangeoverMinutes, SessionCount)
            : [];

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

        if (StartsAtLocal is not { } local)
        {
            errors.Add(new("startsAt", "Pick when the first session starts."));
        }
        else if (IsTimingInRange())
        {
            DateTimeOffset start = SessionSchedule.ToUtc(local, zone);
            DateTimeOffset end = SessionSchedule.EndsAt(start, SessionMinutes, ChangeoverMinutes, SessionCount);

            if (eventStartsAt is { } eventStart && start < eventStart)
            {
                errors.Add(new("startsAt",
                    $"The first session can't start before the Event does ({SessionSchedule.DateAndTime(eventStart, zone)})."));
            }
            else if (eventEndsAt is { } eventEnd && end > eventEnd)
            {
                string sessions = SessionCount == 1 ? "1 session" : $"{SessionCount} sessions";
                errors.Add(new("startsAt",
                    $"{sessions} would end at {SessionSchedule.DateAndTime(end, zone)}, after the Event ends ({SessionSchedule.DateAndTime(eventEnd, zone)}). Start earlier or run fewer sessions."));
            }
        }

        return errors;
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
