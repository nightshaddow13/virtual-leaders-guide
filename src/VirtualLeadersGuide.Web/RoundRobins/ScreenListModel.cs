using VirtualLeadersGuide.Web.Activities;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Whether a <see cref="ScreenRow"/> is a Tab or a Sub Tab.</summary>
public enum ScreenKind
{
    /// <summary>A bare Tab's own screen.</summary>
    Tab,

    /// <summary>A Sub Tab's screen.</summary>
    SubTab
}

/// <summary>What a screen shows (wireframe 7b's Holds column).</summary>
public enum ScreenHolds
{
    /// <summary>Activities placed directly on it, organized by Section.</summary>
    Activities,

    /// <summary>Exactly one InfoPage (ADR-0047).</summary>
    InfoPage,

    /// <summary>No Activity - only kept alive by its Round Robin (ADR-0083).</summary>
    RoundRobinOnly,

    /// <summary>A Tab with Sub Tabs and nothing placed directly on it: its Sub Tabs are the screens.</summary>
    SubTabsOnly
}

/// <summary>One line of the Screens page: a Tab or Sub Tab, what it holds, and whether it can start or open a Round Robin.</summary>
/// <param name="Kind">Tab or Sub Tab.</param>
/// <param name="Name">The Tab's or Sub Tab's name.</param>
/// <param name="TabName">The Tab's name - the same as <paramref name="Name"/> for a Tab row.</param>
/// <param name="TabId">The Tab's id (the parent Tab for a Sub Tab row).</param>
/// <param name="SubTabId">The Sub Tab's id, or <see langword="null"/> for a Tab row.</param>
/// <param name="Holds">What the screen shows.</param>
/// <param name="SectionCount">Distinct Sections under the screen's Activities.</param>
/// <param name="ActivityCount">Distinct Activities placed directly on the screen.</param>
/// <param name="RoundRobin">The screen's Round Robin, if it has one.</param>
public sealed record ScreenRow(
    ScreenKind Kind, string Name, string TabName, Guid TabId, Guid? SubTabId, ScreenHolds Holds,
    int SectionCount, int ActivityCount, RoundRobinDto? RoundRobin)
{
    /// <summary>Whether "+ Round Robin" is offered: the screen has its own Activities and no Round Robin yet.</summary>
    public bool CanCreate => RoundRobin is null && Holds == ScreenHolds.Activities;

    /// <summary>Whether "Open Round Robin" is offered.</summary>
    public bool CanOpen => RoundRobin is not null;

    /// <summary>The Holds column's text.</summary>
    public string HoldsText => Holds switch
    {
        ScreenHolds.InfoPage => "Holds an InfoPage",
        ScreenHolds.SubTabsOnly => "Has Sub Tabs, so its Sub Tabs are the screens",
        ScreenHolds.RoundRobinOnly => "No Activities yet",
        _ => SectionCount > 0 ? $"{Count(SectionCount, "Section")} · {Count(ActivityCount, "Activity", "Activities")}" : Count(ActivityCount, "Activity", "Activities")
    };

    /// <summary>The explanation under a kept-alive screen, or <see langword="null"/>.</summary>
    public string? Note => Holds == ScreenHolds.RoundRobinOnly
        ? "Kept alive by its Round Robin — place Activities here to give it Stations"
        : null;

    private static string Count(int count, string singular, string? plural = null) =>
        $"{count} {(count == 1 ? singular : plural ?? singular + "s")}";
}

/// <summary>Builds the Screens page's rows from an Event's tree (P7-6, #150, wireframe 7b).</summary>
public static class ScreenListModel
{
    /// <summary>One row per Tab and Sub Tab, each Tab followed by its Sub Tabs, in display order (SortOrder, then name).</summary>
    /// <param name="tree">The Event's persisted Tiers, Placements and Round Robins.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<ScreenRow> Build(PlacementTreeDto tree)
    {
        var rows = new List<ScreenRow>();

        foreach (TabDto tab in tree.Tabs.OrderBy(t => t.SortOrder).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
        {
            List<SubTabDto> subTabs =
                [.. tree.SubTabs.Where(s => s.TabId == tab.Id).OrderBy(s => s.SortOrder).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)];

            rows.Add(RowFor(tree, ScreenKind.Tab, tab.Name, tab, null));
            rows.AddRange(subTabs.Select(subTab => RowFor(tree, ScreenKind.SubTab, subTab.Name, tab, subTab)));
        }

        return rows;
    }

    private static ScreenRow RowFor(
        PlacementTreeDto tree, ScreenKind kind, string name, TabDto tab, SubTabDto? subTab)
    {
        Guid? subTabId = subTab?.Id;
        List<PlacementDto> placements = [.. tree.Placements.Where(p => p.TabId == tab.Id && p.SubTabId == subTabId)];
        RoundRobinDto? roundRobin = tree.RoundRobins.FirstOrDefault(r => r.TabId == tab.Id && r.SubTabId == subTabId);

        ScreenHolds holds =
            tree.InfoPagePlacements.Any(p => p.TabId == tab.Id && p.SubTabId == subTabId) ? ScreenHolds.InfoPage
            : placements.Count > 0 ? ScreenHolds.Activities
            : roundRobin is not null ? ScreenHolds.RoundRobinOnly
            : ScreenHolds.SubTabsOnly;

        int sectionCount = placements.Select(p => p.SectionId).OfType<Guid>().Distinct().Count();
        int activityCount = placements.Select(p => p.ActivityId).Distinct().Count();

        return new ScreenRow(kind, name, tab.Name, tab.Id, subTabId, holds, sectionCount, activityCount, roundRobin);
    }
}
