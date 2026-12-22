using Microsoft.AspNetCore.Components;
using Radzen;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.RoundRobins;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <remarks>
/// The Round Robin page (P7-6, #150): wireframe 7d's header - the heading, the timing line, and (P7-7, #151)
/// the "Edit name &amp; timing" button - the computed Session times, and (P7-9, #153) the Stations panel. Groups and
/// the grid arrive with P7-10 and P7-11. "Open Round Robin" on <see cref="ScreenList"/> and a successful create both land here. Event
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
    private IReadOnlyList<RoundRobinBreakDto> breaks = [];
    private bool noticeDismissed;
    private PlacementTreeDto tree = PlacementTreeDto.Empty;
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

            PlacementTreeDto loaded = outcome == RoundRobinReadOutcome.Success
                ? await PlacementClient.GetTreeForEventAsync(EventId, CancellationToken.None)
                : PlacementTreeDto.Empty;
            TabDto? tab = dto is null ? null : loaded.Tabs.FirstOrDefault(t => t.Id == dto.TabId);
            if (dto is null || tab is null)
            {
                state = PageState.NotFound;
                return;
            }

            breaks = await BreakClient.ListAsync(dto.Id, CancellationToken.None);
            roundRobin = dto;
            tree = loaded;
            SubTabDto? subTab = dto.SubTabId is { } subTabId ? loaded.SubTabs.FirstOrDefault(s => s.Id == subTabId) : null;
            screenName = subTab is null ? tab.Name : $"{tab.Name} › {subTab.Name}";
            state = PageState.Ready;
        }
        catch (Exception ex) when (ex is RoundRobinDataUnavailableException or ActivityDataUnavailableException)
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
        }
        catch (ActivityDataUnavailableException)
        {
            state = PageState.Unavailable;
        }
    }

    private void ShowDenied() => state = PageState.Denied;

    private void NavigateToScreens() => NavigationManager.NavigateTo($"dashboard/events/{EventId}/screens");
}
