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
/// the "Edit name &amp; timing" button - (P7-9, #153) the Stations panel, (P7-10, #154) the Groups panel and (P7-11, #155) the
/// computed rotation grid, which carries the Session times and is read again after every change that could alter it. "Open Round Robin" on <see cref="ScreenList"/> and a successful create both land here. Event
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
    private ApiRoundRobinBreakClient BreakClient { get; set; } = default!;

    [Inject]
    private ApiPlacementClient PlacementClient { get; set; } = default!;

    [Inject]
    private ApiGroupClient GroupClient { get; set; } = default!;

    [Inject]
    private ApiRoundRobinGridClient GridClient { get; set; } = default!;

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

    /// <summary>Set by the create dialog when the Round Robin was made but some of its Breaks weren't saved (P7-18, #247).</summary>
    [Parameter]
    [SupplyParameterFromQuery(Name = "breaksNotSaved")]
    public int? BreaksNotSaved { get; set; }

    private enum PageState { Loading, Denied, NotFound, Unavailable, Ready }

    private PageState state = PageState.Loading;
    private RoundRobinDto? roundRobin;
    private RoundRobinGridDto? grid;
    private IReadOnlyList<RoundRobinBreakDto> breaks = [];
    private bool noticeDismissed;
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
            Task<bool> groupsLoad = TryLoadGroupsAsync();
            Task<(RoundRobinReadOutcome Outcome, RoundRobinGridDto? Grid)> gridLoad = GridClient.GetAsync(RoundRobinId, CancellationToken.None);
            await Task.WhenAll(treeLoad, groupsLoad, gridLoad);

            if (!groupsLoad.Result)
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

            if (!KeepGrid(gridLoad.Result.Outcome, gridLoad.Result.Grid))
            {
                return;
            }

            breaks = await BreakClient.ListAsync(dto.Id, CancellationToken.None);
            roundRobin = dto;
            tree = loaded;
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
    /// heading, tab title and Session times all follow. The Breaks are read again, since saving may have added some
    /// and lowering the Session count deletes the ones left without a Session after them. Any other close is a Cancel.
    /// </remarks>
    private async Task EditTimingAsync(EventDto eventDto)
    {
        dynamic? result = await DialogService.OpenAsync<RoundRobinTimingDialog>(
            "Edit name & timing",
            new Dictionary<string, object?>
            {
                [nameof(RoundRobinTimingDialog.Existing)] = roundRobin,
                [nameof(RoundRobinTimingDialog.ExistingBreaks)] = breaks,
                [nameof(RoundRobinTimingDialog.EventStartsAt)] = eventDto.StartsAt,
                [nameof(RoundRobinTimingDialog.EventEndsAt)] = eventDto.EndsAt
            },
            new DialogOptions { Width = "520px", CloseDialogOnOverlayClick = false });

        if (result is RoundRobinDto saved)
        {
            roundRobin = saved;
            try
            {
                breaks = await BreakClient.ListAsync(saved.Id, CancellationToken.None);
            }
            catch (RoundRobinDataUnavailableException)
            {
                state = PageState.Unavailable;
            }

            await RefreshGridAsync();
        }
    }

    /// <remarks>The loaded Breaks as the gaps <see cref="SessionSchedule"/> reads, so the caption and the Session list move with them.</remarks>
    private IReadOnlyList<BreakGap> Gaps => [.. breaks.Select(b => b.ToGap())];

    /// <remarks>
    /// The Stations panel's <c>OnStale</c>: a write found the page's tree out of date (a Section reaped, a Station added
    /// from another tab), so load it again. The panel resets its own list when the new tree arrives.
    /// </remarks>
    private async Task ReloadTreeAsync()
    {
        try
        {
            tree = await PlacementClient.GetTreeForEventAsync(EventId, CancellationToken.None);
            await RefreshGridAsync();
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
            if (!await TryLoadGroupsAsync())
            {
                state = PageState.Denied;
                return;
            }

            await RefreshGridAsync();
        }
        catch (Exception ex) when (ex is RoundRobinDataUnavailableException or GroupDataUnavailableException)
        {
            state = PageState.Unavailable;
        }
    }

    /// <summary>Reads the Event's Groups and this Round Robin's participation together and keeps both.</summary>
    /// <returns><see langword="false"/> when either read was forbidden, in which case nothing is kept.</returns>
    private async Task<bool> TryLoadGroupsAsync()
    {
        Task<(GroupReadOutcome Outcome, IReadOnlyList<GroupDto> Groups)> groupsLoad =
            GroupClient.ListAsync(EventId, CancellationToken.None);
        Task<(RoundRobinReadOutcome Outcome, IReadOnlyList<RoundRobinGroupDto> Groups)> participationLoad =
            RoundRobinGroupClient.ListAsync(RoundRobinId, CancellationToken.None);
        await Task.WhenAll(groupsLoad, participationLoad);

        if (groupsLoad.Result.Outcome == GroupReadOutcome.Forbidden || participationLoad.Result.Outcome == RoundRobinReadOutcome.Forbidden)
        {
            return false;
        }

        groups = groupsLoad.Result.Groups;
        participatingGroups = participationLoad.Result.Groups;
        return true;
    }

    /// <summary>
    /// Reads the grid again after anything that could change it: a Station or Group added or removed, a timing save, or a
    /// reload after a stale write. The grid is computed on every read (ADR-0086), so there is nothing to patch locally.
    /// </summary>
    private async Task RefreshGridAsync()
    {
        try
        {
            (RoundRobinReadOutcome outcome, RoundRobinGridDto? fresh) = await GridClient.GetAsync(RoundRobinId, CancellationToken.None);
            KeepGrid(outcome, fresh);
        }
        catch (RoundRobinDataUnavailableException)
        {
            state = PageState.Unavailable;
        }
    }

    /// <summary>Keeps a grid that was read, or moves the page to the state its failure names.</summary>
    /// <returns><see langword="true"/> when the grid was kept.</returns>
    private bool KeepGrid(RoundRobinReadOutcome outcome, RoundRobinGridDto? read)
    {
        switch (outcome)
        {
            case RoundRobinReadOutcome.Forbidden:
                state = PageState.Denied;
                return false;
            case RoundRobinReadOutcome.NotFound:
                state = PageState.NotFound;
                return false;
            default:
                grid = read;
                return true;
        }
    }

    private void ShowDenied() => state = PageState.Denied;

    private void NavigateToScreens() => NavigationManager.NavigateTo($"dashboard/events/{EventId}/screens");
}
