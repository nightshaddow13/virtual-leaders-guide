using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Radzen;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <remarks>
/// Wireframe 7b (P7-6, #150): a read-only list of every Tab and Sub Tab with one action per row. Tabs and Sub Tabs
/// aren't authored on their own (ADR-0072), so this is where a Round Robin is started - "+ Round Robin" opens
/// <see cref="CreateRoundRobinDialog"/>, "Open Round Robin" goes to <see cref="RoundRobinDetail"/>. Gated the same
/// way as <see cref="ActivityList"/>: <see cref="ApiEventClient.GetEventAsync"/> is the real access check, since
/// the tree reads silently narrow an unassigned Director's view to nothing.
/// </remarks>
public partial class ScreenList
{
    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private ApiEventClient EventClient { get; set; } = default!;

    [Inject]
    private ApiPlacementClient PlacementClient { get; set; } = default!;

    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Parameter]
    public Guid EventId { get; set; }

    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationStateTask { get; set; }

    private enum PageState { Loading, Denied, Unavailable, Ready }

    private PageState state = PageState.Loading;
    private string? eventName;
    private bool isAdmin;
    private DateTimeOffset? eventStartsAt;
    private DateTimeOffset? eventEndsAt;
    private IReadOnlyList<ScreenRow> rows = [];
    private string? loadErrorMessage;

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

        EventReadOutcome outcome;
        EventDto? dto;
        try
        {
            (outcome, dto) = await EventClient.GetEventAsync(EventId, CancellationToken.None);
        }
        catch (EventDataUnavailableException)
        {
            state = PageState.Unavailable;
            return;
        }

        if (outcome != EventReadOutcome.Success || dto is null)
        {
            state = PageState.Denied;
            return;
        }

        eventName = dto.Name;
        eventStartsAt = dto.StartsAt;
        eventEndsAt = dto.EndsAt;
        state = PageState.Ready;
        await LoadRowsAsync();
    }

    /// <remarks>Caught here because an uncaught exception out of a lifecycle or Radzen callback crashes the whole circuit (ADR-0036).</remarks>
    private async Task LoadRowsAsync()
    {
        loadErrorMessage = null;
        try
        {
            rows = ScreenListModel.Build(await PlacementClient.GetTreeForEventAsync(EventId, CancellationToken.None));
        }
        catch (ActivityDataUnavailableException)
        {
            rows = [];
            loadErrorMessage = "Something went wrong loading screens. Try refreshing the page.";
        }
        catch (RoundRobinDataUnavailableException)
        {
            rows = [];
            loadErrorMessage = "Something went wrong loading screens. Try refreshing the page.";
        }
    }

    /// <remarks>
    /// The list is reloaded however the dialog closes: a Cancel after "already exists" should show the Round
    /// Robin someone else just made. A created one goes straight to its page.
    /// </remarks>
    private async Task CreateAsync(ScreenRow row)
    {
        string title = row.Kind == ScreenKind.SubTab
            ? $"New Round Robin on {row.TabName} › {row.Name}"
            : $"New Round Robin on {row.Name}";

        dynamic? result = await DialogService.OpenAsync<CreateRoundRobinDialog>(
            title,
            new Dictionary<string, object?>
            {
                [nameof(CreateRoundRobinDialog.Screen)] = row,
                [nameof(CreateRoundRobinDialog.EventStartsAt)] = eventStartsAt,
                [nameof(CreateRoundRobinDialog.EventEndsAt)] = eventEndsAt
            },
            new DialogOptions { Width = "520px", CloseDialogOnOverlayClick = false });

        if (result is Guid roundRobinId)
        {
            NavigationManager.NavigateTo($"dashboard/events/{EventId}/round-robins/{roundRobinId}");
            return;
        }

        await LoadRowsAsync();
    }

    private void Open(ScreenRow row) =>
        NavigationManager.NavigateTo($"dashboard/events/{EventId}/round-robins/{row.RoundRobin!.Id}");

    private void NavigateToDashboard() => NavigationManager.NavigateTo("dashboard", forceLoad: true);
}
