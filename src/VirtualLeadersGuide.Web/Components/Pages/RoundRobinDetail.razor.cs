using Microsoft.AspNetCore.Components;
using Radzen;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.Groups;
using VirtualLeadersGuide.Web.RoundRobins;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <remarks>
/// The Round Robin page (P7-6, #150): wireframe 7d's header - the heading, the timing line, and (P7-7, #151)
/// the "Edit name &amp; timing" button - the computed Session times, (P7-9, #153) the Stations panel and (P7-10, #154) the
/// Groups panel. The grid arrives with P7-11. "Open Round Robin" on <see cref="ScreenList"/> and a successful create both land here. Event
/// access is <see cref="EventPageGate"/>'s job. The owning screen's names come from the Event's tree, which also
/// proves the Round Robin belongs to this Event: a Round Robin whose Tab isn't in it is treated as not found.
/// </remarks>
public partial class RoundRobinDetail
{
    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private ApiRoundRobinClient RoundRobinClient { get; set; } = default!;

    [Inject]
    private ApiPlacementClient PlacementClient { get; set; } = default!;

    [Inject]
    private ApiGroupClient GroupClient { get; set; } = default!;

    [Inject]
    private ApiRoundRobinGroupClient RoundRobinGroupClient { get; set; } = default!;

    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Inject]
    private BrowserTimeZoneAccessor TimeZoneAccessor { get; set; } = default!;

    [Parameter]
    public Guid EventId { get; set; }

    [Parameter]
    public Guid RoundRobinId { get; set; }

    private enum PageState { Loading, Denied, NotFound, Unavailable, Ready }

    private PageState state = PageState.Loading;
    private RoundRobinDto? roundRobin;
    private PlacementTreeDto tree = PlacementTreeDto.Empty;
    private IReadOnlyList<GroupDto> groups = [];
    private IReadOnlyList<RoundRobinGroupDto> participatingGroups = [];
    private string screenName = "";
    private TimeZoneInfo zone = BrowserTimeZoneAccessor.AssumedTimeZone;

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        try
        {
            (RoundRobinReadOutcome outcome, RoundRobinDto? dto) = await RoundRobinClient.GetAsync(RoundRobinId, CancellationToken.None);
            if (outcome == RoundRobinReadOutcome.Forbidden)
            {
                state = PageState.Denied;
                return;
            }

            if (outcome != RoundRobinReadOutcome.Success)
            {
                state = PageState.NotFound;
                return;
            }

            Task<PlacementTreeDto> treeLoad = PlacementClient.GetTreeForEventAsync(EventId, CancellationToken.None);
            Task<(GroupReadOutcome Outcome, IReadOnlyList<GroupDto> Groups)> groupsLoad =
                GroupClient.ListAsync(EventId, CancellationToken.None);
            Task<(RoundRobinReadOutcome Outcome, IReadOnlyList<RoundRobinGroupDto> Groups)> participationLoad =
                RoundRobinGroupClient.ListAsync(RoundRobinId, CancellationToken.None);
            await Task.WhenAll(treeLoad, groupsLoad, participationLoad);

            if (groupsLoad.Result.Outcome == GroupReadOutcome.Forbidden || participationLoad.Result.Outcome == RoundRobinReadOutcome.Forbidden)
            {
                state = PageState.Denied;
                return;
            }

            PlacementTreeDto loaded = treeLoad.Result;
            TabDto? tab = dto is null ? null : loaded.Tabs.FirstOrDefault(t => t.Id == dto.TabId);
            if (dto is null || tab is null)
            {
                state = PageState.NotFound;
                return;
            }

            roundRobin = dto;
            tree = loaded;
            groups = groupsLoad.Result.Groups;
            participatingGroups = participationLoad.Result.Groups;
            SubTabDto? subTab = dto.SubTabId is { } subTabId ? loaded.SubTabs.FirstOrDefault(s => s.Id == subTabId) : null;
            screenName = subTab is null ? tab.Name : $"{tab.Name} › {subTab.Name}";
            state = PageState.Ready;
        }
        catch (Exception ex) when (ex is RoundRobinDataUnavailableException or ActivityDataUnavailableException or GroupDataUnavailableException)
        {
            state = PageState.Unavailable;
        }
    }

    /// <remarks>
    /// Interop is only legal once the circuit has connected, so the viewer's real zone is read on first render and
    /// the page re-rendered. Until then the times show in <see cref="BrowserTimeZoneAccessor.AssumedTimeZone"/>,
    /// which is usually right and means the swap is usually invisible.
    /// </remarks>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        zone = await TimeZoneAccessor.GetTimeZoneAsync();
        StateHasChanged();
    }

    /// <remarks>
    /// The dialog closes with the saved <see cref="RoundRobinDto"/>, which replaces the one on screen so the
    /// heading, tab title and Session times all follow with no second read. Any other close is a Cancel.
    /// </remarks>
    private async Task EditTimingAsync(EventDto eventDto)
    {
        dynamic? result = await DialogService.OpenAsync<RoundRobinTimingDialog>(
            "Edit name & timing",
            new Dictionary<string, object?>
            {
                [nameof(RoundRobinTimingDialog.Existing)] = roundRobin,
                [nameof(RoundRobinTimingDialog.EventStartsAt)] = eventDto.StartsAt,
                [nameof(RoundRobinTimingDialog.EventEndsAt)] = eventDto.EndsAt
            },
            new DialogOptions { Width = "520px", CloseDialogOnOverlayClick = false });

        if (result is RoundRobinDto saved)
        {
            roundRobin = saved;
        }
    }

    /// <remarks>
    /// The Stations panel's <c>OnStale</c>: a write found the page's tree out of date (a Section reaped, a Station added
    /// from another tab), so load it again. The panel resets its own list when the new tree arrives.
    /// </remarks>
    private async Task ReloadTreeAsync()
    {
        try
        {
            tree = await PlacementClient.GetTreeForEventAsync(EventId, CancellationToken.None);
        }
        catch (ActivityDataUnavailableException)
        {
            state = PageState.Unavailable;
        }
    }

    /// <remarks>
    /// The Groups panel's <c>OnStale</c>: a write found the Event's Groups or this Round Robin's participation out of date
    /// (a Group was deleted, one was added from another tab), so read both again. The panel resets its own list when the
    /// new participation arrives.
    /// </remarks>
    private async Task ReloadGroupsAsync()
    {
        try
        {
            Task<(GroupReadOutcome Outcome, IReadOnlyList<GroupDto> Groups)> groupsLoad =
                GroupClient.ListAsync(EventId, CancellationToken.None);
            Task<(RoundRobinReadOutcome Outcome, IReadOnlyList<RoundRobinGroupDto> Groups)> participationLoad =
                RoundRobinGroupClient.ListAsync(RoundRobinId, CancellationToken.None);
            await Task.WhenAll(groupsLoad, participationLoad);

            if (groupsLoad.Result.Outcome == GroupReadOutcome.Forbidden || participationLoad.Result.Outcome == RoundRobinReadOutcome.Forbidden)
            {
                state = PageState.Denied;
                return;
            }

            groups = groupsLoad.Result.Groups;
            participatingGroups = participationLoad.Result.Groups;
        }
        catch (Exception ex) when (ex is RoundRobinDataUnavailableException or GroupDataUnavailableException)
        {
            state = PageState.Unavailable;
        }
    }

    private void ShowDenied() => state = PageState.Denied;

    private void NavigateToScreens() => NavigationManager.NavigateTo($"dashboard/events/{EventId}/screens");
}
