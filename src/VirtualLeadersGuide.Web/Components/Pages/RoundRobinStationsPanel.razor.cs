using Microsoft.AspNetCore.Components;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>
/// The Stations panel of the Round Robin page (wireframe 7d; P7-9, #153): which of the screen's Sections take part
/// in the rotation, added and removed as the Director clicks, with no Save button.
/// </summary>
/// <remarks>
/// A write that succeeds changes the panel's own list in place, with no reload. One the server refuses because the
/// world moved on (the Section was reaped, the Station was added from another tab) raises <see cref="OnStale"/> so
/// the page reloads the tree, and says so inline. A 403 raises <see cref="OnDenied"/>. Removing never asks first: it
/// deletes no Section or Activity, and adding the Section back is one click.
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

    /// <summary>Raised when the caller turns out not to be allowed to write to this Event's Round Robins.</summary>
    [Parameter]
    public EventCallback OnDenied { get; set; }

    private PlacementTreeDto? loadedTree;
    private List<RoundRobinStationDto> stations = [];
    private StationListModel list = default!;
    private Guid? selectedSectionId;
    private bool busy;
    private string? message;

    private string KindLabel => RoundRobin.SubTabId is null ? "Tab" : "Sub Tab";

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(loadedTree, Tree))
        {
            loadedTree = Tree;
            stations = [.. Tree.RoundRobinStations.Where(station => station.RoundRobinId == RoundRobin.Id)];
            selectedSectionId = null;
        }

        Rebuild();
    }

    private void Rebuild() => list = new StationListModel(Tree, RoundRobin, stations);

    private async Task AddAsync()
    {
        if (selectedSectionId is not { } sectionId)
        {
            return;
        }

        await WriteAsync(async () =>
        {
            (RoundRobinStationWriteOutcome outcome, RoundRobinStationDto? station) =
                await StationClient.AddAsync(RoundRobin.Id, sectionId, CancellationToken.None);
            if (outcome == RoundRobinStationWriteOutcome.Success)
            {
                stations.Add(station!);
                selectedSectionId = null;
            }

            return outcome;
        },
        invalidMessage: "That Section can no longer be added. The list has been refreshed.",
        duplicateMessage: "That Section is already a Station. The list has been refreshed.");
    }

    private async Task RemoveAsync(RoundRobinStationDto station) =>
        await WriteAsync(async () =>
        {
            RoundRobinStationWriteOutcome outcome = await StationClient.RemoveAsync(station.Id, CancellationToken.None);
            if (outcome == RoundRobinStationWriteOutcome.Success)
            {
                stations.RemoveAll(s => s.Id == station.Id);
            }

            return outcome;
        });

    /// <remarks>
    /// Shared by Add and Remove: disables the controls while the write is in flight, then maps its outcome to the
    /// panel's reaction. The two messages are for the outcomes only Add can get, so Remove names neither.
    /// </remarks>
    private async Task WriteAsync(
        Func<Task<RoundRobinStationWriteOutcome>> write, string? invalidMessage = null, string? duplicateMessage = null)
    {
        busy = true;
        message = null;
        try
        {
            RoundRobinStationWriteOutcome outcome = await write();
            switch (outcome)
            {
                case RoundRobinStationWriteOutcome.Forbidden:
                    await OnDenied.InvokeAsync();
                    return;
                case RoundRobinStationWriteOutcome.Invalid:
                    message = invalidMessage;
                    await OnStale.InvokeAsync();
                    return;
                case RoundRobinStationWriteOutcome.AlreadyStation:
                    message = duplicateMessage;
                    await OnStale.InvokeAsync();
                    return;
            }
        }
        catch (RoundRobinDataUnavailableException)
        {
            message = "Something went wrong saving that. Try again.";
        }
        finally
        {
            busy = false;
            Rebuild();
        }
    }
}
