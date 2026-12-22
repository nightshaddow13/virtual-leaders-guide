using Bunit;
using VirtualLeadersGuide.Web.Components.Pages;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>bUnit coverage of <see cref="RoundRobinGrid"/> (VLG1-7-11, #155; wireframe 7d and 7f).</remarks>
public class RoundRobinGridShould : BunitContext
{
    private static readonly Guid Canoeing = Guid.NewGuid();
    private static readonly Guid Shooting = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);

    private static RoundRobinGridDto Grid(params GridRowDto[] rows) => new(
        [new GridSessionDto(1, Start, Start.AddMinutes(40)), new GridSessionDto(2, Start.AddMinutes(45), Start.AddMinutes(85))],
        [new GridStationDto(Canoeing, "Canoeing", 0), new GridStationDto(Shooting, "Shooting", 1)],
        rows);

    private IRenderedComponent<RoundRobinGrid> RenderGrid(RoundRobinGridDto grid, bool screenHasSections = true) =>
        Render<RoundRobinGrid>(parameters => parameters
            .Add(p => p.Grid, grid)
            .Add(p => p.Zone, TimeZoneInfo.Utc)
            .Add(p => p.ScreenLabel, "Day Activities")
            .Add(p => p.KindLabel, "Tab")
            .Add(p => p.ScreenHasSections, screenHasSections));

    [Fact]
    public void ShowTheSessionTimesInTheColumnHeaders()
    {
        IRenderedComponent<RoundRobinGrid> cut = RenderGrid(Grid());

        Assert.Equal(["GROUP", "SESSION 1 9:00–9:40", "SESSION 2 9:45–10:25"], cut.FindAll("[role=columnheader]").Select(h => System.Text.RegularExpressions.Regex.Replace(h.TextContent, @"\s+", " ").Trim()));
        Assert.NotNull(cut.Find("[role=table][aria-label='Rotation grid']"));
    }

    [Fact]
    public void ShowEachGroupWithItsStationAndFreeTimeCells()
    {
        IRenderedComponent<RoundRobinGrid> cut = RenderGrid(
            Grid(new GridRowDto(Guid.NewGuid(), "Den 1", [Canoeing, null]), new GridRowDto(Guid.NewGuid(), "Den 2", [null, Shooting])));

        Assert.Equal(["Den 1", "Den 2"], cut.FindAll("[role=rowheader]").Select(h => h.TextContent.Trim()));
        Assert.Equal(["Canoeing", "Free Time", "Free Time", "Shooting"], cut.FindAll("[role=cell]").Select(c => c.TextContent.Trim()));
        Assert.Equal(2, cut.FindAll(".rrg-station").Count);
        Assert.Equal(2, cut.FindAll(".rrg-free").Count);
    }

    [Fact]
    public void ColourAStationCellFromItsPaletteColour()
    {
        IRenderedComponent<RoundRobinGrid> cut = RenderGrid(Grid(new GridRowDto(Guid.NewGuid(), "Den 1", [Shooting, null])));

        Assert.Contains(StationPalette.ColorVar(1), cut.Find(".rrg-station").GetAttribute("style"), StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheLegendAndTheSummary()
    {
        IRenderedComponent<RoundRobinGrid> cut = RenderGrid(Grid(new GridRowDto(Guid.NewGuid(), "Den 1", [Canoeing, null])));

        Assert.Equal(["Canoeing", "Shooting", "Free Time"], cut.FindAll(".rrg-legend li").Select(li => li.TextContent.Trim()));
        Assert.Contains("2 Stations, 1 Group, 2 Sessions.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void KeepTheHeadersAndAskForGroups_WhenNoGroupTakesPart()
    {
        IRenderedComponent<RoundRobinGrid> cut = RenderGrid(Grid());

        Assert.Equal(3, cut.FindAll("[role=columnheader]").Count);
        Assert.Empty(cut.FindAll("[role=rowheader]"));
        Assert.Equal(["Add Groups above to see the rotation."], cut.FindAll(".rrg-note").Select(n => n.TextContent.Trim()));
    }

    [Fact]
    public void ExplainTheMissingSectionsAndShowEveryCellAsFreeTime_WhenThereAreNoStations()
    {
        RoundRobinGridDto grid = new(
            Grid().Sessions, [], [new GridRowDto(Guid.NewGuid(), "Den 1", [null, null])]);

        IRenderedComponent<RoundRobinGrid> cut = RenderGrid(grid, screenHasSections: false);

        Assert.Contains("Day Activities has no Sections yet", cut.Find(".rrg-note").TextContent, StringComparison.Ordinal);
        Assert.All(cut.FindAll("[role=cell]"), c => Assert.Equal("Free Time", c.TextContent.Trim()));
    }
}
