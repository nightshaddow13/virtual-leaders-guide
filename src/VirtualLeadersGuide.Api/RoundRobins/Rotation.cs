using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.RoundRobins;

/// <summary>
/// Works out a Round Robin's rotation: which Station each Group visits in each Session (ADR-0086). Pure, so it is
/// tested without a database.
/// </summary>
public static class Rotation
{
    /// <summary>
    /// Computes the grid by #144's algorithm: <c>M = max(|S|, |G|)</c>, Stations padded to <c>M</c> with Free Time, and
    /// <c>Stop(group i, session t) = padded[(i + t) mod M]</c>. Indices are distinct across Groups within a Session, so no
    /// two Groups ever share a Station in one Session.
    /// </summary>
    /// <param name="stationSectionIds">The Stations' Sections, in order.</param>
    /// <param name="groupCount">How many Groups take part.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <returns>
    /// One row per Group, each with one cell per Session: the Station's Section, or <see langword="null"/> for Free Time.
    /// Empty when there are no Groups.
    /// </returns>
    public static IReadOnlyList<IReadOnlyList<Guid?>> Compute(
        IReadOnlyList<Guid> stationSectionIds, int groupCount, int sessionCount)
    {
        int cycle = Math.Max(stationSectionIds.Count, groupCount);
        Guid?[] padded = [.. stationSectionIds.Select(id => (Guid?)id), .. new Guid?[cycle - stationSectionIds.Count]];

        return [.. Enumerable.Range(0, Math.Max(groupCount, 0)).Select(group =>
            (IReadOnlyList<Guid?>)[.. Enumerable.Range(0, Math.Max(sessionCount, 0)).Select(session => padded[(group + session) % cycle])])];
    }

    /// <summary>One Session's start and end, from the Round Robin's four timing numbers (ADR-0062).</summary>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <param name="breaks">The Breaks (ADR-0085): each replaces the changeover after its Session. One at or past the last Session is ignored.</param>
    /// <returns>The Sessions in order, numbered from 1.</returns>
    public static IReadOnlyList<GridSession> Sessions(
        DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes, int sessionCount,
        IEnumerable<RoundRobinBreak>? breaks = null)
    {
        Dictionary<int, int> minutesAfter = (breaks ?? []).ToDictionary(b => b.AfterSession, b => b.Minutes);
        var sessions = new List<GridSession>();
        DateTimeOffset start = startsAt;
        for (int number = 1; number <= sessionCount; number++)
        {
            DateTimeOffset end = start.AddMinutes(sessionMinutes);
            sessions.Add(new GridSession(number, start, end));
            start = end.AddMinutes(minutesAfter.GetValueOrDefault(number, changeoverMinutes));
        }

        return sessions;
    }
}
