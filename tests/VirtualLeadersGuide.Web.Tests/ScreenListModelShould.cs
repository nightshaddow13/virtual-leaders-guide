using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.InfoPages;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Pure-logic coverage of <see cref="ScreenListModel"/> (P7-6, #150) against wireframe 7b's rows.</remarks>
public class ScreenListModelShould
{
    private readonly Guid _dayActivities = Guid.NewGuid();
    private readonly Guid _rotation = Guid.NewGuid();
    private readonly Guid _openProgram = Guid.NewGuid();
    private readonly Guid _evening = Guid.NewGuid();
    private readonly Guid _saturday = Guid.NewGuid();
    private readonly Guid _arrival = Guid.NewGuid();
    private readonly Guid _canoeing = Guid.NewGuid();
    private readonly Guid _games = Guid.NewGuid();

    private static RoundRobinDto RoundRobinOn(Guid tab, Guid? subTab = null) => new()
    {
        Id = Guid.NewGuid(), TabId = tab, SubTabId = subTab, StartsAt = DateTimeOffset.UnixEpoch,
        SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
    };

    private static PlacementDto Place(Guid tab, Guid? subTab = null, Guid? section = null, Guid? activity = null) => new()
    {
        Id = Guid.NewGuid(), ActivityId = activity ?? Guid.NewGuid(), TabId = tab, SubTabId = subTab, SectionId = section, SortOrder = 0
    };

    /// <summary>Wireframe 7b: "Day Activities" has Sub Tabs "Round Robin" (3 Sections) and "Open Program"; "Evening" has Activities; "Saturday Rotation" is kept alive by its Round Robin; "Arrival" holds an InfoPage.</summary>
    private PlacementTreeDto Tree(RoundRobinDto? onRotation = null, RoundRobinDto? onSaturday = null) => new()
    {
        Tabs =
        [
            new TabDto { Id = _saturday, Name = "Saturday Rotation", SortOrder = 2 },
            new TabDto { Id = _dayActivities, Name = "Day Activities", SortOrder = 0 },
            new TabDto { Id = _evening, Name = "Evening Activities", SortOrder = 1 },
            new TabDto { Id = _arrival, Name = "Arrival & Check-in", SortOrder = 3 }
        ],
        SubTabs =
        [
            new SubTabDto { Id = _openProgram, TabId = _dayActivities, Name = "Open Program", SortOrder = 1 },
            new SubTabDto { Id = _rotation, TabId = _dayActivities, Name = "Round Robin", SortOrder = 0 }
        ],
        Sections =
        [
            new SectionDto { Id = _canoeing, ParentSubTabId = _rotation, Name = "Canoeing", SortOrder = 0 },
            new SectionDto { Id = _games, ParentSubTabId = _rotation, Name = "Field Games", SortOrder = 1 }
        ],
        Placements =
        [
            Place(_dayActivities, _rotation, _canoeing), Place(_dayActivities, _rotation, _canoeing), Place(_dayActivities, _rotation, _games),
            Place(_dayActivities, _openProgram),
            Place(_evening)
        ],
        InfoPagePlacements = [new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = Guid.NewGuid(), TabId = _arrival }],
        RoundRobins = [.. new[] { onRotation, onSaturday }.OfType<RoundRobinDto>()]
    };

    [Fact]
    public void ListEachTabFollowedByItsSubTabs_InDisplayOrder_ForBuild()
    {
        IReadOnlyList<ScreenRow> rows = ScreenListModel.Build(Tree());

        Assert.Equal(
            ["Day Activities", "Round Robin", "Open Program", "Evening Activities", "Saturday Rotation", "Arrival & Check-in"],
            rows.Select(r => r.Name));
        Assert.Equal(
            [ScreenKind.Tab, ScreenKind.SubTab, ScreenKind.SubTab, ScreenKind.Tab, ScreenKind.Tab, ScreenKind.Tab],
            rows.Select(r => r.Kind));
    }

    [Fact]
    public void CountDistinctSectionsAndActivitiesOnTheExactScreen_ForBuild()
    {
        ScreenRow row = ScreenListModel.Build(Tree()).Single(r => r.Name == "Round Robin");

        Assert.Equal(ScreenHolds.Activities, row.Holds);
        Assert.Equal((2, 3), (row.SectionCount, row.ActivityCount));
        Assert.Equal("2 Sections · 3 Activities", row.HoldsText);
    }

    [Fact]
    public void LeaveOutTheSectionCount_WhenNoSectionIsUsed_ForHoldsText() =>
        Assert.Equal("1 Activity", ScreenListModel.Build(Tree()).Single(r => r.Name == "Evening Activities").HoldsText);

    [Fact]
    public void OfferToCreate_WhenTheScreenHasActivitiesAndNoRoundRobin_ForBuild()
    {
        ScreenRow row = ScreenListModel.Build(Tree()).Single(r => r.Name == "Open Program");

        Assert.True(row.CanCreate);
        Assert.False(row.CanOpen);
    }

    [Fact]
    public void OfferToOpen_WhenTheScreenHasARoundRobin_ForBuild()
    {
        RoundRobinDto roundRobin = RoundRobinOn(_dayActivities, _rotation);

        ScreenRow row = ScreenListModel.Build(Tree(onRotation: roundRobin)).Single(r => r.Name == "Round Robin");

        Assert.True(row.CanOpen);
        Assert.False(row.CanCreate);
        Assert.Same(roundRobin, row.RoundRobin);
        Assert.Equal(ScreenHolds.Activities, row.Holds);
    }

    [Fact]
    public void ShowAKeptAliveScreenAsHavingNoActivities_WhenOnlyARoundRobinHoldsIt_ForBuild()
    {
        ScreenRow row = ScreenListModel.Build(Tree(onSaturday: RoundRobinOn(_saturday))).Single(r => r.Name == "Saturday Rotation");

        Assert.Equal(ScreenHolds.RoundRobinOnly, row.Holds);
        Assert.Equal("No Activities yet", row.HoldsText);
        Assert.Contains("Kept alive by its Round Robin", row.Note, StringComparison.Ordinal);
        Assert.True(row.CanOpen);
    }

    [Fact]
    public void OfferNothing_ForAnInfoPageScreen()
    {
        ScreenRow row = ScreenListModel.Build(Tree()).Single(r => r.Name == "Arrival & Check-in");

        Assert.Equal(ScreenHolds.InfoPage, row.Holds);
        Assert.Equal("Holds an InfoPage", row.HoldsText);
        Assert.False(row.CanCreate);
        Assert.False(row.CanOpen);
    }

    [Fact]
    public void OfferNothing_ForATabWhoseSubTabsAreTheScreens_ForBuild()
    {
        ScreenRow row = ScreenListModel.Build(Tree()).Single(r => r.Name == "Day Activities");

        Assert.Equal(ScreenHolds.SubTabsOnly, row.Holds);
        Assert.Equal("Has Sub Tabs, so its Sub Tabs are the screens", row.HoldsText);
        Assert.False(row.CanCreate);
        Assert.False(row.CanOpen);
    }

    [Fact]
    public void OfferToCreateOnABareTab_WhenItHasItsOwnActivitiesAlongsideSubTabs_ForBuild()
    {
        PlacementTreeDto tree = new()
        {
            Tabs = [new TabDto { Id = _dayActivities, Name = "Logistics", SortOrder = 0 }],
            SubTabs = [new SubTabDto { Id = _rotation, TabId = _dayActivities, Name = "Arrival", SortOrder = 0 }],
            Placements = [Place(_dayActivities), Place(_dayActivities, _rotation)]
        };

        IReadOnlyList<ScreenRow> rows = ScreenListModel.Build(tree);

        Assert.True(rows.Single(r => r.Kind == ScreenKind.Tab).CanCreate);
        Assert.Equal(1, rows.Single(r => r.Kind == ScreenKind.Tab).ActivityCount);
        Assert.True(rows.Single(r => r.Kind == ScreenKind.SubTab).CanCreate);
    }

    [Fact]
    public void ReturnNothing_WhenTheEventHasNoTabs_ForBuild() =>
        Assert.Empty(ScreenListModel.Build(PlacementTreeDto.Empty));
}
