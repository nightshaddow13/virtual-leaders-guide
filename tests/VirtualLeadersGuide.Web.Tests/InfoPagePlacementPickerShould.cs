using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.InfoPages;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Pure-logic coverage of <see cref="InfoPagePlacementPicker"/> (P5-24, #208).</remarks>
public class InfoPagePlacementPickerShould
{
    private static readonly Guid ThisPage = Guid.NewGuid();
    private static readonly Guid OtherPage = Guid.NewGuid();

    private readonly Guid _logistics = Guid.NewGuid();
    private readonly Guid _arrival = Guid.NewGuid();
    private readonly Guid _morning = Guid.NewGuid();
    private readonly Guid _about = Guid.NewGuid();

    /// <summary>"Logistics" holds another InfoPage, "Logistics › Arrival" holds this one, "Morning" shows Activities, "About" is empty.</summary>
    private InfoPagePlacementPicker Picker() => new(
        new PlacementTreeDto
        {
            Tabs =
            [
                new TabDto { Id = _logistics, Name = "Logistics", SortOrder = 0 },
                new TabDto { Id = _morning, Name = "Morning", SortOrder = 1 },
                new TabDto { Id = _about, Name = "About", SortOrder = 2 }
            ],
            SubTabs = [new SubTabDto { Id = _arrival, TabId = _logistics, Name = "Arrival", SortOrder = 0 }],
            Placements = [new PlacementDto { Id = Guid.NewGuid(), ActivityId = Guid.NewGuid(), TabId = _morning, SortOrder = 0 }],
            InfoPagePlacements =
            [
                new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = OtherPage, TabId = _logistics },
                new InfoPagePlacementDto { Id = Guid.NewGuid(), InfoPageId = ThisPage, TabId = _logistics, SubTabId = _arrival }
            ]
        },
        ThisPage,
        new Dictionary<Guid, string> { [OtherPage] = "Packing List" });

    [Fact]
    public void OfferEveryTab_WhenSomeHaveNoActivities_ForTabOptions()
    {
        Assert.Equal(["Logistics", "Morning", "About"], Picker().TabOptions().Select(o => o.Name));
    }

    [Fact]
    public void DescribeThePath_WhenThisInfoPageIsPlaced_ForCurrent()
    {
        Assert.Equal("Logistics › Arrival", Picker().Current!.Display);
    }

    [Theory]
    [InlineData("Morning", null, "shows Activities")]
    [InlineData("logistics", null, "shows Packing List")]
    [InlineData("Logistics", "Arrival", "")]
    [InlineData("About", null, "")]
    [InlineData("Brand New", null, "")]
    [InlineData("Logistics", "Brand New", "")]
    public void SayWhatFillsTheScreen_WhenAskedAboutAnExactPath_ForAnnotate(string tab, string? subTab, string expected)
    {
        Assert.Equal(expected, Picker().Annotate(tab, subTab));
    }

    [Theory]
    [InlineData(false, "has a Round Robin")]
    [InlineData(true, "")]
    public void SayARoundRobinOwnsTheExactScreen_ForAnnotate(bool askAboutTheSubTab, string expected)
    {
        Guid tab = Guid.NewGuid();
        Guid subTab = Guid.NewGuid();
        var picker = new InfoPagePlacementPicker(
            new PlacementTreeDto
            {
                Tabs = [new TabDto { Id = tab, Name = "Saturday", SortOrder = 0 }],
                SubTabs = [new SubTabDto { Id = subTab, TabId = tab, Name = "Notes", SortOrder = 0 }],
                RoundRobins =
                [
                    new RoundRobinDto
                    {
                        Id = Guid.NewGuid(), TabId = tab, StartsAt = DateTimeOffset.UnixEpoch,
                        SessionMinutes = 40, ChangeoverMinutes = 5, SessionCount = 4
                    }
                ]
            },
            ThisPage,
            new Dictionary<Guid, string>());

        Assert.Equal(expected, picker.Annotate("Saturday", askAboutTheSubTab ? "Notes" : null));
    }
}
