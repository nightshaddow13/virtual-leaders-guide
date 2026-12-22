namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>A Round Robin's computed grid, as Api serves it from <c>/api/roundRobinGrids/{id}</c> (VLG1-7-11, #155; ADR-0085).</summary>
/// <param name="Sessions">The Sessions, in order.</param>
/// <param name="Stations">The participating Stations, in order.</param>
/// <param name="Rows">One row per participating Group, in order.</param>
public sealed record RoundRobinGridDto(
    IReadOnlyList<GridSessionDto> Sessions, IReadOnlyList<GridStationDto> Stations, IReadOnlyList<GridRowDto> Rows);

/// <summary>One Session's ordinal and UTC times.</summary>
/// <param name="Number">The ordinal, from 1.</param>
/// <param name="StartsAt">When it starts.</param>
/// <param name="EndsAt">When it ends.</param>
public sealed record GridSessionDto(int Number, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>A Station: the Section it names and the order value its colour is chosen from.</summary>
/// <param name="SectionId">The Section.</param>
/// <param name="Name">The Section's name.</param>
/// <param name="SortOrder">The Station's order value, which <see cref="StationPalette"/> colours by.</param>
public sealed record GridStationDto(Guid SectionId, string Name, int SortOrder);

/// <summary>One Group's row.</summary>
/// <param name="GroupId">The Group.</param>
/// <param name="Name">The Group's name.</param>
/// <param name="Cells">One per Session: the Station's Section id, or <see langword="null"/> for Free Time.</param>
public sealed record GridRowDto(Guid GroupId, string Name, IReadOnlyList<Guid?> Cells);
