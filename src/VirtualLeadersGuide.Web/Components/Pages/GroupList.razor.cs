using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Radzen;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Components.Shared;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.Groups;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>An Event's Groups screen (wireframe 7a). Adds a Group (P7-2, #146); listing them is P7-3 (#147).</summary>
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

    /// <remarks>Gates on <see cref="ApiEventClient.GetEventAsync"/>: the route carries only an <see cref="EventId"/>, so that is the entire access check.</remarks>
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

        eventName = eventDto.Name;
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

    /// <remarks>The field stays editable while the request is in flight, so <see cref="isSaving"/> also guards against Enter submitting twice.</remarks>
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
            (GroupWriteOutcome outcome, _) = await GroupClient.CreateAsync(EventId, name, CancellationToken.None);
            switch (outcome)
            {
                case GroupWriteOutcome.Success:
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
                default:
                    addErrorMessage = "Something went wrong adding this Group. Try again.";
                    break;
            }
        }
        catch (GroupDataUnavailableException)
        {
            addErrorMessage = "Something went wrong adding this Group. Try again.";
        }
        finally
        {
            isSaving = false;
        }
    }
}
