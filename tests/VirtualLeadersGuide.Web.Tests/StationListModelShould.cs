using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Coverage for <see cref="StationListModel"/> (P7-9, #153): which Sections a screen offers, and what each Station row says.</remarks>
public class StationListModelShould
{
    private static readonly Guid TabId = Guid.NewGuid();
    private static readonly Guid SubTabId = Guid.NewGuid();

    private static RoundRobinDto RoundRobinOn(Guid? subTabId) => new()
    {
        Id = Guid.NewGuid(), TabId = TabId, SubTabId = subTabId,
        StartsAt = new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero), SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
    };

    private static SectionDto OnTab(string name, int sortOrder = 0) =>
        new() { Id = Guid.NewGuid(), ParentTabId = TabId, Name = name, SortOrder = sortOrder };

    private static SectionDto OnSubTab(string name, int sortOrder = 0) =>
        new() { Id = Guid.NewGuid(), ParentSubTabId = SubTabId, Name = name, SortOrder = sortOrder };

    private static RoundRobinStationDto Station(RoundRobinDto roundRobin, SectionDto section, int sortOrder) =>
        new() { Id = Guid.NewGuid(), RoundRobinId = roundRobin.Id, SectionId = section.Id, SortOrder = sortOrder };

    private static PlacementDto Placement(Guid activityId, Guid? sectionId, Guid? subSectionId = null) =>
        new() { Id = Guid.NewGuid(), ActivityId = activityId, TabId = TabId, SectionId = sectionId, SubSectionId = subSectionId, SortOrder = 0 };

    [Fact]
    public void OfferOnlyTheBareTabsOwnSections_WhenTheRoundRobinIsOnTheBareTab()
    {
        SectionDto own = OnTab("Canoeing");
        var tree = new PlacementTreeDto { Sections = [own, OnSubTab("Archery"), new SectionDto { Id = Guid.NewGuid(), ParentTabId = Guid.NewGuid(), Name = "Elsewhere", SortOrder = 0 }] };

        var model = new StationListModel(tree, RoundRobinOn(null), []);

        Assert.Equal([own.Id], model.Addable.Select(s => s.Id));
        Assert.Equal(1, model.EligibleCount);
    }

    [Fact]
    public void OfferOnlyTheSubTabsOwnSections_WhenTheRoundRobinIsOnASubTab()
    {
        SectionDto own = OnSubTab("Archery");
        var tree = new PlacementTreeDto { Sections = [OnTab("Canoeing"), own] };

        var model = new StationListModel(tree, RoundRobinOn(SubTabId), []);

        Assert.Equal([own.Id], model.Addable.Select(s => s.Id));
    }

    [Fact]
    public void ListStationsInSortOrderWithPositionsAndColours()
    {
        RoundRobinDto roundRobin = RoundRobinOn(null);
        SectionDto first = OnTab("Canoeing"), second = OnTab("Field Games");
        var tree = new PlacementTreeDto { Sections = [first, second] };

        var model = new StationListModel(tree, roundRobin, [Station(roundRobin, second, 1), Station(roundRobin, first, 4)]);

        Assert.Equal(["Field Games", "Canoeing"], model.Rows.Select(r => r.SectionName));
        Assert.Equal([1, 2], model.Rows.Select(r => r.Position));
        Assert.Equal([StationPalette.ColorVar(1), StationPalette.ColorVar(4)], model.Rows.Select(r => r.Color));
    }

    [Fact]
    public void CountEachActivityOnce_AndCountSubSectionPlacements()
    {
        RoundRobinDto roundRobin = RoundRobinOn(null);
        SectionDto section = OnTab("Canoeing");
        var subSection = new SubSectionDto { Id = Guid.NewGuid(), SectionId = section.Id, Name = "Advanced", SortOrder = 0 };
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var tree = new PlacementTreeDto
        {
            Sections = [section],
            SubSections = [subSection],
            Placements = [Placement(a, section.Id), Placement(a, section.Id), Placement(b, section.Id), Placement(c, null, subSection.Id), Placement(Guid.NewGuid(), null)]
        };

        var model = new StationListModel(tree, roundRobin, [Station(roundRobin, section, 0)]);

        Assert.Equal(3, model.Rows.Single().ActivityCount);
    }

    [Fact]
    public void LeaveStationsOutOfAddable_AndSummariseHowManyAreIn()
    {
        RoundRobinDto roundRobin = RoundRobinOn(null);
        SectionDto a = OnTab("A", 0), b = OnTab("B", 1), c = OnTab("C", 2);
        var tree = new PlacementTreeDto { Sections = [c, a, b] };

        var model = new StationListModel(tree, roundRobin, [Station(roundRobin, b, 0)]);

        Assert.Equal(["A", "C"], model.Addable.Select(s => s.Name));
        Assert.Equal("1 of 3 Sections", model.Summary);
        Assert.False(model.AllAdded);
        Assert.False(model.HasNoSections);
    }

    [Fact]
    public void ReportAllAdded_WhenEveryEligibleSectionIsAStation()
    {
        RoundRobinDto roundRobin = RoundRobinOn(null);
        SectionDto only = OnTab("Canoeing");
        var tree = new PlacementTreeDto { Sections = [only] };

        var model = new StationListModel(tree, roundRobin, [Station(roundRobin, only, 0)]);

        Assert.True(model.AllAdded);
        Assert.Empty(model.Addable);
        Assert.Equal("1 of 1 Sections", model.Summary);
    }

    [Fact]
    public void ReportNoSections_WhenTheScreenHasNone()
    {
        var model = new StationListModel(new PlacementTreeDto { Sections = [OnSubTab("Archery")] }, RoundRobinOn(null), []);

        Assert.True(model.HasNoSections);
        Assert.False(model.AllAdded);
        Assert.Equal("0 of 0 Sections", model.Summary);
    }

    [Fact]
    public void IgnoreAnotherRoundRobinsStationsAndOneWhoseSectionIsGone()
    {
        RoundRobinDto roundRobin = RoundRobinOn(null);
        RoundRobinDto other = RoundRobinOn(SubTabId);
        SectionDto section = OnTab("Canoeing");
        SectionDto gone = OnTab("Reaped");
        var tree = new PlacementTreeDto { Sections = [section] };

        var model = new StationListModel(tree, roundRobin, [Station(other, section, 0), Station(roundRobin, gone, 1)]);

        Assert.Empty(model.Rows);
        Assert.Equal([section.Id], model.Addable.Select(s => s.Id));
    }
}
