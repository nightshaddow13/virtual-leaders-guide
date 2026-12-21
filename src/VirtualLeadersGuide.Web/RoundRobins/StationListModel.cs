using VirtualLeadersGuide.Web.Activities;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One row of the Stations list - a Station beside the Section it names (wireframe 7d).</summary>
/// <param name="Station">The Station.</param>
/// <param name="Position">Its 1-based place in the list.</param>
/// <param name="SectionName">The Section's name.</param>
/// <param name="ActivityCount">How many distinct Activities sit under the Section, Sub Section Placements included.</param>
/// <param name="Color">Its stripe, from <see cref="StationPalette"/>.</param>
public sealed record StationRow(RoundRobinStationDto Station, int Position, string SectionName, int ActivityCount, string Color);

/// <summary>What the Stations panel shows for one Round Robin: its Stations, and the Sections that could still be added.</summary>
/// <remarks>
/// Pure, built from the Event's tree (<see cref="PlacementTreeDto"/>), so it needs no request of its own. A Section
/// is eligible when it is scoped to the Round Robin's exact screen - the bare Tab's own Sections, or the Sub Tab's
/// (ADR-0061, ADR-0046) - which mirrors the rule Api enforces on create.
/// </remarks>
public sealed class StationListModel
{
    /// <summary>Builds the model.</summary>
    /// <param name="tree">The Event's tree - its Sections and Placements.</param>
    /// <param name="roundRobin">The Round Robin whose Stations to list.</param>
    /// <param name="stations">The Round Robin's Stations as the panel holds them: the tree's, plus whatever it has added or removed since.</param>
    public StationListModel(PlacementTreeDto tree, RoundRobinDto roundRobin, IEnumerable<RoundRobinStationDto> stations)
    {
        List<SectionDto> eligible = [.. tree.Sections
            .Where(section => roundRobin.SubTabId is { } subTabId
                ? section.ParentSubTabId == subTabId
                : section.ParentTabId == roundRobin.TabId && section.ParentSubTabId is null)
            .OrderBy(section => section.SortOrder)
            .ThenBy(section => section.Name, StringComparer.OrdinalIgnoreCase)];
        Dictionary<Guid, SectionDto> sectionsById = eligible.ToDictionary(section => section.Id);

        IEnumerable<RoundRobinStationDto> ordered = stations
            .Where(station => station.RoundRobinId == roundRobin.Id && sectionsById.ContainsKey(station.SectionId))
            .OrderBy(station => station.SortOrder);

        Rows = [.. ordered.Select((station, index) => new StationRow(
            station,
            index + 1,
            sectionsById[station.SectionId].Name,
            ActivityCountOf(tree, station.SectionId),
            StationPalette.ColorVar(station.SortOrder)))];

        HashSet<Guid> taken = [.. Rows.Select(row => row.Station.SectionId)];
        Addable = [.. eligible.Where(section => !taken.Contains(section.Id))];
        EligibleCount = eligible.Count;
    }

    /// <summary>The Round Robin's Stations, in order.</summary>
    public IReadOnlyList<StationRow> Rows { get; }

    /// <summary>The eligible Sections that are not Stations yet, in the Sections' own order.</summary>
    public IReadOnlyList<SectionDto> Addable { get; }

    /// <summary>How many Sections the Round Robin's screen has.</summary>
    public int EligibleCount { get; }

    /// <summary>"N of M Sections" - how many of the screen's Sections are Stations.</summary>
    public string Summary => $"{Rows.Count} of {EligibleCount} Sections";

    /// <summary>The screen has no Sections at all, so there is nothing to choose from (wireframe 7f).</summary>
    public bool HasNoSections => EligibleCount == 0;

    /// <summary>Every Section on the screen is already a Station.</summary>
    public bool AllAdded => EligibleCount > 0 && Addable.Count == 0;

    /// <remarks>Distinct, so an Activity placed twice under one Section counts once; Sub Section Placements count, since a Group at the Station does any Activity in the Section.</remarks>
    private static int ActivityCountOf(PlacementTreeDto tree, Guid sectionId)
    {
        HashSet<Guid> subSectionIds = [.. tree.SubSections.Where(s => s.SectionId == sectionId).Select(s => s.Id)];
        return tree.Placements
            .Where(p => p.SectionId == sectionId || (p.SubSectionId is { } sub && subSectionIds.Contains(sub)))
            .Select(p => p.ActivityId)
            .Distinct()
            .Count();
    }
}
