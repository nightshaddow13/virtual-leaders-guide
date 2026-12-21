namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One Section taking part in a Round Robin as a Station, as the dashboard reads it (P7-9, #153).</summary>
public sealed class RoundRobinStationDto
{
    /// <summary>The Station row's id - what a removal targets.</summary>
    public required Guid Id { get; init; }

    /// <summary>The Round Robin it takes part in.</summary>
    public required Guid RoundRobinId { get; init; }

    /// <summary>The Section that is the Station.</summary>
    public required Guid SectionId { get; init; }

    /// <summary>
    /// Its position among the Round Robin's Stations. Assigned as one more than the highest and never renumbered, so
    /// it is stable for as long as the Station exists - which is why <see cref="StationPalette"/> colours by it.
    /// </summary>
    public required int SortOrder { get; init; }
}
