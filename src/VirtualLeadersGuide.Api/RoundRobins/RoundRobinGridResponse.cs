namespace VirtualLeadersGuide.Api.RoundRobins;

/// <summary>A Round Robin's computed grid, resolved for display (ADR-0085).</summary>
/// <param name="Sessions">The Sessions, in order.</param>
/// <param name="Stations">The participating Stations, in order.</param>
/// <param name="Rows">One row per participating Group, in order.</param>
public sealed record RoundRobinGridResponse(
    IReadOnlyList<GridSession> Sessions, IReadOnlyList<GridStation> Stations, IReadOnlyList<GridRow> Rows);

/// <summary>One Session's ordinal and UTC times.</summary>
/// <param name="Number">The ordinal, from 1.</param>
/// <param name="StartsAt">When it starts.</param>
/// <param name="EndsAt">When it ends.</param>
public sealed record GridSession(int Number, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>A Station: the Section it names and the order value its colour is chosen from.</summary>
/// <param name="SectionId">The Section.</param>
/// <param name="Name">The Section's name.</param>
/// <param name="SortOrder">The Station's order value, stable while it exists.</param>
public sealed record GridStation(Guid SectionId, string Name, int SortOrder);

/// <summary>One Group's row.</summary>
/// <param name="GroupId">The Group.</param>
/// <param name="Name">The Group's name.</param>
/// <param name="Cells">One per Session: the Station's Section id, or <see langword="null"/> for Free Time.</param>
public sealed record GridRow(Guid GroupId, string Name, IReadOnlyList<Guid?> Cells);
