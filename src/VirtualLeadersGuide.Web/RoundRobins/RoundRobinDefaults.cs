namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Works out what the create dialog starts with (P7-6, #150).</summary>
public static class RoundRobinDefaults
{
    private static readonly TimeSpan NineAm = TimeSpan.FromHours(9);

    /// <summary>
    /// When Session 1 starts by default: 9:00 AM on day 2 of an Event spanning three or more calendar days,
    /// otherwise 9:00 AM on day 1 - never earlier than the Event's own start.
    /// </summary>
    /// <param name="eventStartsAt">The Event's start, or <see langword="null"/> if it has none.</param>
    /// <param name="eventEndsAt">The Event's end, or <see langword="null"/> if it has none.</param>
    /// <param name="zone">The viewer's timezone - days are calendar dates in it, so a Fri-Sun camporee is three.</param>
    /// <returns>A wall-clock reading in <paramref name="zone"/>, or <see langword="null"/> when the Event has no start to anchor to.</returns>
    public static DateTime? FirstSessionStart(DateTimeOffset? eventStartsAt, DateTimeOffset? eventEndsAt, TimeZoneInfo zone)
    {
        if (eventStartsAt is not { } startsAt)
        {
            return null;
        }

        DateTime start = SessionSchedule.ToWallClock(startsAt, zone);
        int days = eventEndsAt is { } endsAt
            ? (SessionSchedule.ToWallClock(endsAt, zone).Date - start.Date).Days + 1
            : 1;

        DateTime nineAm = start.Date.AddDays(days >= 3 ? 1 : 0) + NineAm;
        return nineAm < start ? start : nineAm;
    }
}
