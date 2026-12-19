using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Radzen;
using VirtualLeadersGuide.Contracts;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Components.Shared;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.Groups;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>
/// An Event's Groups screen (wireframe 7a). Adds a Group (P7-2, #146) and lists the Event's Groups in the order
/// they were added (P7-3, #147), and renames one in place (P7-4, #148). Deleting one is P7-5 (#149).
/// </summary>
/// <remarks>
/// Each row is a <see cref="GroupRow"/>, which makes the rename call itself. This page decides which row is open, so
/// that opening one closes the last, and reacts to how a rename ended.
/// </remarks>
public partial class GroupList
{
    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private ApiEventClient EventClient { get; set; } = default!;

    [Inject]
    private ApiGroupClient GroupClient { get; set; } = default!;

    [Inject]
    private NotificationService NotificationService { get; set; } = default!;

    /// <summary>The Event from the route.</summary>
    [Parameter]
    public Guid EventId { get; set; }

    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationStateTask { get; set; }

    private enum PageState { Loading, Denied, Unavailable, Ready }

    private PageState state = PageState.Loading;
    private string? eventName;
    private bool isAdmin;
    private GroupFormModel model = new();
    private EditContext editContext = default!;
    private ImmediateInputText? nameInput;
    private string? addErrorMessage;
    private bool isSaving;
    private bool focusNameAfterRender;
    private List<GroupDto> groups = [];
    private Guid? editingId;

    private const string GenericAddError = "Something went wrong adding this Group. Try again.";
    private const string SharedByCaption = "SHARED BY EVERY ROUND ROBIN ON THIS EVENT";

    /// <summary>The caption under the title: how many Groups there are, then who shares them. The count is left out at none, where the empty state already says so.</summary>
    private string CaptionText => groups.Count switch
    {
        0 => SharedByCaption,
        1 => $"1 GROUP · {SharedByCaption}",
        _ => $"{groups.Count} GROUPS · {SharedByCaption}"
    };

    /// <remarks>
    /// Gates on <see cref="ApiEventClient.GetEventAsync"/>: the route carries only an <see cref="EventId"/>, so that is the
    /// access check. Api narrows a Groups collection read to the caller's assigned Events, so an unassigned caller gets an
    /// empty list there rather than a 403, and it is the Event read that denies them. A Forbidden from the Groups read is
    /// still Denied, and a failure there is Unavailable, rather than showing the add form beside a list in an unknown state.
    /// </remarks>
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

        EventReadOutcome eventOutcome;
        EventDto? eventDto;
        try
        {
            (eventOutcome, eventDto) = await EventClient.GetEventAsync(EventId, CancellationToken.None);
        }
        catch (EventDataUnavailableException)
        {
            state = PageState.Unavailable;
            return;
        }

        if (eventOutcome != EventReadOutcome.Success || eventDto is null)
        {
            state = PageState.Denied;
            return;
        }

        GroupReadOutcome groupsOutcome;
        IReadOnlyList<GroupDto> loadedGroups;
        try
        {
            (groupsOutcome, loadedGroups) = await GroupClient.ListAsync(EventId, CancellationToken.None);
        }
        catch (GroupDataUnavailableException)
        {
            state = PageState.Unavailable;
            return;
        }

        if (groupsOutcome != GroupReadOutcome.Success)
        {
            state = PageState.Denied;
            return;
        }

        eventName = eventDto.Name;
        groups = [.. loadedGroups];
        ResetForm();
        state = PageState.Ready;
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusNameAfterRender && nameInput?.Element is { } element)
        {
            focusNameAfterRender = false;
            await element.FocusAsync();
        }
    }

    /// <remarks>A new <see cref="EditContext"/> rather than clearing the model in place, so the emptied field doesn't come back flagged "Enter a name.".</remarks>
    private void ResetForm()
    {
        model = new GroupFormModel();
        editContext = new EditContext(model);
    }

    private void OnNameChanged(string? value)
    {
        model.Name = value;
        addErrorMessage = null;
        editContext.NotifyFieldChanged(FieldIdentifier.Create(() => model.Name));
    }

    /// <remarks>
    /// The field stays editable while the request is in flight, so <see cref="isSaving"/> also guards against Enter submitting twice.
    /// On success the created Group is appended rather than the list refetched: Api puts a new Group last, so the
    /// result is the list a refetch would return.
    /// </remarks>
    private async Task AddAsync()
    {
        if (isSaving)
        {
            return;
        }

        isSaving = true;
        addErrorMessage = null;
        string name = model.Name!.Trim();

        try
        {
            (GroupWriteOutcome outcome, GroupDto? created, IReadOnlyList<string> pointers) = await GroupClient.CreateAsync(EventId, name, CancellationToken.None);
            switch (outcome)
            {
                case GroupWriteOutcome.Success:
                    groups.Add(created!);
                    NotificationService.Notify(NotificationSeverity.Success, "Group added");
                    ResetForm();
                    focusNameAfterRender = true;
                    break;
                case GroupWriteOutcome.Forbidden:
                    state = PageState.Denied;
                    break;
                case GroupWriteOutcome.Conflict:
                    addErrorMessage = $"“{name}” is already a Group on this Event. Names are unique per Event, ignoring case.";
                    focusNameAfterRender = true;
                    break;
                case GroupWriteOutcome.Invalid:
                    addErrorMessage = InvalidMessage(pointers);
                    break;
                default:
                    addErrorMessage = GenericAddError;
                    break;
            }
        }
        catch (GroupDataUnavailableException)
        {
            addErrorMessage = GenericAddError;
        }
        finally
        {
            isSaving = false;
        }
    }

    /// <remarks>Setting the one id is what closes any other row's editor, along with whatever was typed in it.</remarks>
    private void StartEditing(Guid id) => editingId = id;

    /// <remarks>
    /// Clears the open row only if it is still <paramref name="id"/>: a save that finishes after the user has moved
    /// on to another row must not close that row's editor.
    /// </remarks>
    private void EndEditing(Guid id)
    {
        if (editingId == id)
        {
            editingId = null;
        }
    }

    /// <remarks>Swaps the row in place rather than refetching: a rename leaves a Group's position alone.</remarks>
    private void HandleRenamed(GroupDto renamed)
    {
        int index = groups.FindIndex(group => group.Id == renamed.Id);
        if (index >= 0)
        {
            groups[index] = renamed;
        }

        NotificationService.Notify(NotificationSeverity.Success, "Group renamed");
    }

    /// <remarks>The Group was deleted since the page loaded, so the list drops it rather than keep a row that can't be renamed.</remarks>
    private void HandleGone(Guid id)
    {
        groups.RemoveAll(group => group.Id == id);
        EndEditing(id);
        NotificationService.Notify(NotificationSeverity.Warning, "That Group no longer exists.");
    }

    private void HandleDenied() => state = PageState.Denied;

    /// <remarks>
    /// Normal use rarely reaches either specific message: the Event comes from an already-verified route and
    /// the form caps the Name before Api sees it. They cover an Event deleted mid-session and a form/Api limit
    /// that has drifted apart. Anything else, including an unreadable body, gets the generic message.
    /// </remarks>
    private static string InvalidMessage(IReadOnlyList<string> pointers)
    {
        if (pointers.Contains("/data/attributes/eventId"))
        {
            return "This Event no longer exists. Try again from the dashboard.";
        }

        if (pointers.Contains("/data/attributes/name"))
        {
            return $"That name can't be used. Group names are at most {GroupLimits.NameMaxLength} characters.";
        }

        return GenericAddError;
    }
}
