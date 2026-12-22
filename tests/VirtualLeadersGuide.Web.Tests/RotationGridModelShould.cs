using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Coverage for <see cref="RotationGridModel"/> (VLG1-7-11, #155): headers in UTC, cells, legend, summary and notes.</remarks>
public class RotationGridModelShould
{
    private static readonly Guid Canoeing = Guid.NewGuid();
    private static readonly Guid Shooting = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 6, 13, 9, 0, 0, TimeSpan.Zero);

    private static RoundRobinGridDto Grid(GridRowDto[] rows, GridStationDto[]? stations = null, int sessions = 2) => new(
        [.. Enumerable.Range(0, sessions).Select(i => new GridSessionDto(i + 1, Start.AddMinutes(i * 45), Start.AddMinutes(i * 45 + 40)))],
        stations ?? [new GridStationDto(Canoeing, "Canoeing", 0), new GridStationDto(Shooting, "Shooting", 1)],
        rows);

    private static RotationGridModel Model(RoundRobinGridDto grid, bool screenHasSections = true) =>
        new(grid, TimeZoneInfo.Utc, "Day Activities", "Tab", screenHasSections);

    [Fact]
    public void HeadEachSessionWithItsClockRange()
    {
        RotationGridModel model = Model(Grid([]));

        Assert.Equal(["SESSION 1", "SESSION 2"], model.Columns.Select(c => c.Heading));
        Assert.Equal(["9:00–9:40", "9:45–10:25"], model.Columns.Select(c => c.Times));
    }

    [Fact]
    public void ColourAStationCellByItsOrderValueAndLeaveFreeTimeUncoloured()
    {
        RotationGridModel model = Model(Grid([new GridRowDto(Guid.NewGuid(), "Den 1", [Shooting, null])]));

        GridCell station = model.Rows[0].Cells[0];
        GridCell free = model.Rows[0].Cells[1];
        Assert.Equal((GridCellKind.Station, "Shooting", StationPalette.ColorVar(1)), (station.Kind, station.Label, station.Color));
        Assert.Equal(StationPalette.Tint(1), station.Tint);
        Assert.Equal((GridCellKind.FreeTime, "Free Time", (string?)null), (free.Kind, free.Label, free.Color));
    }

    [Fact]
    public void ReadAFreeTimeCell_WhenItsStationIsNoLongerOneOfTheStations()
    {
        RotationGridModel model = Model(Grid([new GridRowDto(Guid.NewGuid(), "Den 1", [Guid.NewGuid(), Canoeing])]));

        Assert.Equal([GridCellKind.FreeTime, GridCellKind.Station], model.Rows[0].Cells.Select(c => c.Kind));
    }

    [Fact]
    public void ListTheStationsThenFreeTimeInTheLegend_WhenAnyCellIsFreeTime()
    {
        RotationGridModel model = Model(Grid([new GridRowDto(Guid.NewGuid(), "Den 1", [Canoeing, null])]));

        Assert.Equal(["Canoeing", "Shooting", "Free Time"], model.Legend.Select(e => e.Label));
        Assert.Null(model.Legend[^1].Color);
    }

    [Fact]
    public void LeaveFreeTimeOutOfTheLegend_WhenNoCellIsFreeTime()
    {
        RotationGridModel model = Model(Grid([new GridRowDto(Guid.NewGuid(), "Den 1", [Canoeing, Shooting])]));

        Assert.Equal(["Canoeing", "Shooting"], model.Legend.Select(e => e.Label));
    }

    [Theory]
    [InlineData(2, 3, 4, "2 Stations, 3 Groups, 4 Sessions.")]
    [InlineData(1, 1, 1, "1 Station, 1 Group, 1 Session.")]
    [InlineData(0, 0, 1, "0 Stations, 0 Groups, 1 Session.")]
    public void CountWithTheRightPlurals_ForSummary(int stations, int groups, int sessions, string expected)
    {
        RoundRobinGridDto grid = Grid(
            [.. Enumerable.Range(0, groups).Select(i => new GridRowDto(Guid.NewGuid(), $"Den {i}", []))],
            [.. Enumerable.Range(0, stations).Select(i => new GridStationDto(Guid.NewGuid(), $"S{i}", i))],
            sessions);

        Assert.Equal(expected, Model(grid).Summary);
    }

    [Fact]
    public void ExplainThereAreNoSections_WhenTheScreenHasNone()
    {
        RotationGridModel model = Model(Grid([new GridRowDto(Guid.NewGuid(), "Den 1", [null, null])], stations: []), screenHasSections: false);

        Assert.Equal(
            ["Day Activities has no Sections yet, so there's nothing to rotate through. Place an Activity under this Tab and its Section can be added as a Station."],
            model.Notes);
    }

    [Fact]
    public void SayNoStationsAreChosen_WhenTheScreenHasSectionsButNoneIsAStation()
    {
        RotationGridModel model = Model(Grid([new GridRowDto(Guid.NewGuid(), "Den 1", [null, null])], stations: []));

        Assert.StartsWith("No Stations chosen yet.", Assert.Single(model.Notes));
    }

    [Fact]
    public void AskForGroups_WhenNoneTakesPart()
    {
        RotationGridModel model = Model(Grid([]));

        Assert.Equal(["Add Groups above to see the rotation."], model.Notes);
    }

    [Fact]
    public void HaveNoNotes_WhenThereAreStationsAndGroups() =>
        Assert.Empty(Model(Grid([new GridRowDto(Guid.NewGuid(), "Den 1", [Canoeing, Shooting])])).Notes);
}
