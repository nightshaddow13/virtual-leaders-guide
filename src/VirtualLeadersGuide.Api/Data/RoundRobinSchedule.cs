namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// Works out when a Round Robin's last Session ends, counting its Breaks (ADR-0062, ADR-0085). Pure; mirrors Web's
/// <c>SessionSchedule</c>, which can't share it across the project boundary - change one, change the other.
/// </summary>
public static class RoundRobinSchedule
{
    /// <summary>When the last Session ends - the instant that must fit inside the Event.</summary>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap after a Session that no Break follows.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <param name="breaks">The Breaks. One at or past the last Session is ignored, so a count about to be lowered can be checked first.</param>
    /// <returns>The end of the last Session.</returns>
    public static DateTimeOffset EndsAt(
        DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes, int sessionCount, IEnumerable<RoundRobinBreak> breaks)
    {
        Dictionary<int, int> minutesAfter = breaks
            .Where(b => b.AfterSession >= 1 && b.AfterSession < sessionCount)
            .ToDictionary(b => b.AfterSession, b => b.Minutes);

        int total = sessionCount * sessionMinutes;
        for (int session = 1; session < sessionCount; session++)
        {
            total += minutesAfter.GetValueOrDefault(session, changeoverMinutes);
        }

        return startsAt.AddMinutes(total);
    }
}
