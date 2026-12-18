using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Events;

namespace VirtualLeadersGuide.Web.Components.Shared;

/// <summary>
/// Gates an Event-scoped dashboard page: staff only, and only an Event the viewer may read. Renders its content
/// once both hold, and the shared "no access" or "something went wrong" panel otherwise.
/// </summary>
/// <remarks>
/// <see cref="ApiEventClient.GetEventAsync"/> is the real access check, not the page's own reads: those narrow an
/// unassigned Director's view to nothing instead of refusing it (ADR-0069). A viewer with no staff role is sent to
/// <c>Account/NoAccess</c>. Used by the Screens and Round Robin pages (P7-6, #150); the older Event pages carry
/// their own copy of this gate, which can move onto it separately.
/// </remarks>
public partial class EventPageGate
{
    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private ApiEventClient EventClient { get; set; } = default!;

    /// <summary>The Event the page is about.</summary>
    [Parameter, EditorRequired]
    public Guid EventId { get; set; }

    /// <summary>The page's content, rendered only once the viewer is cleared; its context is the Event and the viewer's role.</summary>
    [Parameter, EditorRequired]
    public RenderFragment<EventPageContext> ChildContent { get; set; } = default!;

    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationStateTask { get; set; }

    private enum GateState { Loading, Denied, Unavailable, Ready }

    private GateState state = GateState.Loading;
    private EventPageContext? context;

    /// <inheritdoc/>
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

        try
        {
            (EventReadOutcome outcome, EventDto? dto) = await EventClient.GetEventAsync(EventId, CancellationToken.None);
            if (outcome != EventReadOutcome.Success || dto is null)
            {
                state = GateState.Denied;
                return;
            }

            context = new EventPageContext(dto, new EventAccessView(authState.User).IsAdmin);
            state = GateState.Ready;
        }
        catch (EventDataUnavailableException)
        {
            state = GateState.Unavailable;
        }
    }

    private void NavigateToDashboard() => NavigationManager.NavigateTo("dashboard", forceLoad: true);
}
