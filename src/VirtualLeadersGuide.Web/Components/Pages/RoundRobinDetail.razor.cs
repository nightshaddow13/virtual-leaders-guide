using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.RoundRobins;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <remarks>
/// The minimal Round Robin page (P7-6, #150): wireframe 7d's header - the heading, the timing line - and the
/// computed Session times, which is all a Round Robin has until Stations, Groups and the grid arrive (P7-7,
/// P7-9..P7-11). "Open Round Robin" on <see cref="ScreenList"/> and a successful create both land here. The owning
/// screen's names come from the Event's tree, which also proves the Round Robin belongs to this Event: a
/// Round Robin whose Tab isn't in it is treated as not found.
/// </remarks>
public partial class RoundRobinDetail
{
    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private ApiEventClient EventClient { get; set; } = default!;

    [Inject]
    private ApiRoundRobinClient RoundRobinClient { get; set; } = default!;

    [Inject]
    private ApiPlacementClient PlacementClient { get; set; } = default!;

    [Inject]
    private BrowserTimeZoneAccessor TimeZoneAccessor { get; set; } = default!;

    [Parameter]
    public Guid EventId { get; set; }

    [Parameter]
    public Guid RoundRobinId { get; set; }

    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationStateTask { get; set; }

    private enum PageState { Loading, Denied, NotFound, Unavailable, Ready }

    private PageState state = PageState.Loading;
    private string? eventName;
    private bool isAdmin;
    private RoundRobinDto? roundRobin;
    private string screenName = "";
    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    protected override async Task OnParametersSetAsync()
    {
        if (AuthenticationStateTask is null)
        {
            return;
        }

        AuthenticationState authState = await AuthenticationStateTask;
        if (!authState.User.IsStaff())
        {
            NavigationManager.NavigateTo("Account/NoAccess");
            return;
        }

        isAdmin = new EventAccessView(authState.User).IsAdmin;

        try
        {
            (EventReadOutcome eventOutcome, EventDto? eventDto) = await EventClient.GetEventAsync(EventId, CancellationToken.None);
            if (eventOutcome != EventReadOutcome.Success || eventDto is null)
            {
                state = PageState.Denied;
                return;
            }

            eventName = eventDto.Name;

            (RoundRobinReadOutcome outcome, RoundRobinDto? dto) = await RoundRobinClient.GetAsync(RoundRobinId, CancellationToken.None);
            if (outcome == RoundRobinReadOutcome.Forbidden)
            {
                state = PageState.Denied;
                return;
            }

            PlacementTreeDto tree = outcome == RoundRobinReadOutcome.Success
                ? await PlacementClient.GetTreeForEventAsync(EventId, CancellationToken.None)
                : PlacementTreeDto.Empty;
            TabDto? tab = dto is null ? null : tree.Tabs.FirstOrDefault(t => t.Id == dto.TabId);
            if (dto is null || tab is null)
            {
                state = PageState.NotFound;
                return;
            }

            roundRobin = dto;
            SubTabDto? subTab = dto.SubTabId is { } subTabId ? tree.SubTabs.FirstOrDefault(s => s.Id == subTabId) : null;
            screenName = subTab is null ? tab.Name : $"{tab.Name} › {subTab.Name}";
            state = PageState.Ready;
        }
        catch (Exception ex) when (ex is EventDataUnavailableException or RoundRobinDataUnavailableException or ActivityDataUnavailableException)
        {
            state = PageState.Unavailable;
        }
    }

    /// <remarks>Interop is only legal once the circuit has connected, so the viewer's zone is read on first render and the page re-rendered (matches <c>EventEditor</c>).</remarks>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        zone = await TimeZoneAccessor.GetTimeZoneAsync();
        StateHasChanged();
    }

    private void NavigateToScreens() => NavigationManager.NavigateTo($"dashboard/events/{EventId}/screens");

    private void NavigateToDashboard() => NavigationManager.NavigateTo("dashboard", forceLoad: true);
}
