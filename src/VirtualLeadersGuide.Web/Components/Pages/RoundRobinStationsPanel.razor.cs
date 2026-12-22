using Microsoft.AspNetCore.Components;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>
/// The Stations panel of the Round Robin page (wireframe 7d; P7-9, #153): which of the screen's Sections take part
/// in the rotation, added and removed as the Director clicks, with no Save button.
/// </summary>
/// <remarks>
/// Holds the Stations and the writes to them; <see cref="ParticipationPanel"/> draws the list and runs how a write plays
/// out, which Stations and Groups share. A write that succeeds changes this panel's own list in place, with no reload.
/// </remarks>
public partial class RoundRobinStationsPanel
{
    [Inject]
    private ApiRoundRobinStationClient StationClient { get; set; } = default!;

    /// <summary>The Event's tree - its Sections and Placements, and its Stations as last loaded.</summary>
    [Parameter, EditorRequired]
    public PlacementTreeDto Tree { get; set; } = default!;

    /// <summary>The Round Robin whose Stations this is.</summary>
    [Parameter, EditorRequired]
    public RoundRobinDto RoundRobin { get; set; } = default!;

    /// <summary>The screen's name, for the empty-screen message.</summary>
    [Parameter, EditorRequired]
    public string ScreenLabel { get; set; } = "";

    /// <summary>Raised when a write found the page's data out of date, so the page should reload its tree.</summary>
    [Parameter]
    public EventCallback OnStale { get; set; }

    /// <summary>Raised after a Station or Group was added or removed, so the page can redraw the rotation grid.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Raised when the caller turns out not to be allowed to write to this Event's Round Robins.</summary>
    [Parameter]
    public EventCallback OnDenied { get; set; }

    private PlacementTreeDto? loadedTree;
    private List<RoundRobinStationDto> stations = [];
    private StationListModel list = default!;
    private IReadOnlyList<ParticipationRow> rows = [];
    private IReadOnlyList<ParticipationOption> addable = [];

    private string KindLabel => RoundRobin.SubTabId is null ? "Tab" : "Sub Tab";

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(loadedTree, Tree))
        {
            loadedTree = Tree;
            stations = [.. Tree.RoundRobinStations.Where(station => station.RoundRobinId == RoundRobin.Id)];
        }

        Rebuild();
    }

    private void Rebuild()
    {
        list = new StationListModel(Tree, RoundRobin, stations);
        rows = [.. list.Rows.Select(row => new ParticipationRow(
            row.Station.Id, row.Position, row.SectionName, row.Color,
            row.ActivityCount == 1 ? "1 Activity" : $"{row.ActivityCount} Activities"))];
        addable = [.. list.Addable.Select(section => new ParticipationOption(section.Id, section.Name))];
    }

    /// <remarks>Only for a write that succeeded: redraws the list, then lets the page redraw the grid. <see cref="OnParametersSet"/> rebuilds without it.</remarks>
    private async Task ChangedAsync()
    {
        Rebuild();
        await OnChanged.InvokeAsync();
    }

    private async Task<ParticipationWriteOutcome> AddAsync(Guid sectionId)
    {
        (ParticipationWriteOutcome outcome, RoundRobinStationDto? station) =
            await StationClient.AddAsync(RoundRobin.Id, sectionId, CancellationToken.None);
        if (outcome == ParticipationWriteOutcome.Success)
        {
            stations.Add(station!);
        }

        return outcome;
    }

    private async Task<ParticipationWriteOutcome> RemoveAsync(Guid stationId)
    {
        ParticipationWriteOutcome outcome = await StationClient.RemoveAsync(stationId, CancellationToken.None);
        if (outcome == ParticipationWriteOutcome.Success)
        {
            stations.RemoveAll(s => s.Id == stationId);
        }

        return outcome;
    }
}
