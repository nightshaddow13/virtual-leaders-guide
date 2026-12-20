using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using VirtualLeadersGuide.Contracts;
using VirtualLeadersGuide.Web.Groups;

namespace VirtualLeadersGuide.Web.Components.Shared;

/// <summary>
/// One row of an Event's Groups: the name and a Rename link, which turns the row into an inline editor (P7-4, #148;
/// wireframe 7a).
/// </summary>
/// <remarks>
/// Makes the rename call itself and handles what comes back, so the page only has to track which row is open and
/// react to the outcomes it raises. Which row is open is the page's to decide (<see cref="IsEditing"/>), so that opening
/// one closes the last.
/// </remarks>
public partial class GroupRow : IAsyncDisposable
{
    private const string GenericError = "Something went wrong renaming this Group. Try again.";

    [Inject]
    private ApiGroupClient GroupClient { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    /// <summary>The Group this row shows.</summary>
    [Parameter, EditorRequired]
    public GroupDto Group { get; set; } = default!;

    /// <summary>Whether this row is showing its editor rather than its name.</summary>
    [Parameter]
    public bool IsEditing { get; set; }

    /// <summary>Raised when Rename is clicked.</summary>
    [Parameter]
    public EventCallback OnEditRequested { get; set; }

    /// <summary>Raised when this row's editor has finished, by a save, a cancel, or an unchanged name.</summary>
    [Parameter]
    public EventCallback OnEditEnded { get; set; }

    /// <summary>Raised with the Group as renamed, once Api has accepted the new name.</summary>
    [Parameter]
    public EventCallback<GroupDto> OnRenamed { get; set; }

    /// <summary>Raised when Api says the Group no longer exists.</summary>
    [Parameter]
    public EventCallback OnGone { get; set; }

    /// <summary>Raised when Api refuses the caller access to the Group.</summary>
    [Parameter]
    public EventCallback OnDenied { get; set; }

    private GroupFormModel model = new();
    private EditContext editContext = new(new GroupFormModel());
    private ImmediateInputText? nameInput;
    private ElementReference renameButton;
    private IJSObjectReference? module;
    private string? errorMessage;
    private bool isSaving;
    private bool wasEditing;
    private bool selectInputAfterRender;
    private bool focusInputAfterRender;
    private bool focusButtonAfterRender;

    private string InputId => $"rename-{Group.Id}";

    private string FormCssClass => errorMessage is null ? "grp-rename" : "grp-rename grp-rename-has-error";

    /// <remarks>
    /// Resets the editor each time it opens, so reopening a row never shows an earlier attempt. Closing a row because
    /// another one opened leaves focus alone: only a row that ended its own edit takes it back.
    /// </remarks>
    protected override void OnParametersSet()
    {
        if (IsEditing && !wasEditing)
        {
            model = new GroupFormModel { Name = Group.Name };
            editContext = new EditContext(model);
            errorMessage = null;
            selectInputAfterRender = true;
        }

        wasEditing = IsEditing;
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (selectInputAfterRender && nameInput?.Element is { } input)
            {
                selectInputAfterRender = false;
                module ??= await JSRuntime.InvokeAsync<IJSObjectReference>("import", "./Components/Shared/GroupRow.razor.js");
                await module.InvokeVoidAsync("focusAndSelect", input);
            }
            else if (focusInputAfterRender && nameInput?.Element is { } typedInput)
            {
                focusInputAfterRender = false;
                await typedInput.FocusAsync();
            }
            else if (focusButtonAfterRender && !IsEditing)
            {
                focusButtonAfterRender = false;
                await renameButton.FocusAsync();
            }
        }
        catch (JSDisconnectedException)
        {
        }
    }

    private void OnNameChanged(string? value)
    {
        model.Name = value;
        errorMessage = null;
        editContext.NotifyFieldChanged(FieldIdentifier.Create(() => model.Name));
    }

    private async Task OnKeyDown(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            await CancelAsync();
        }
    }

    /// <remarks>
    /// Does nothing while a save is in flight, as the Save button doesn't: closing the editor then would drop a
    /// failure's message, or let the rename land after the person pressed Cancel.
    /// </remarks>
    private async Task CancelAsync()
    {
        if (isSaving)
        {
            return;
        }

        focusButtonAfterRender = true;
        await OnEditEnded.InvokeAsync();
    }

    /// <remarks>
    /// The field stays editable while the request is in flight, so <see cref="isSaving"/> also guards against Enter
    /// submitting twice. A name equal to the current one ends the edit without a request; one that differs only in
    /// case is sent, since changing the case is a rename.
    /// </remarks>
    private async Task SaveAsync()
    {
        if (isSaving)
        {
            return;
        }

        string name = model.Name!.Trim();
        if (name == Group.Name)
        {
            await CancelAsync();
            return;
        }

        isSaving = true;
        errorMessage = null;

        try
        {
            (GroupWriteOutcome outcome, IReadOnlyList<string> pointers) =
                await GroupClient.RenameAsync(Group.Id, name, CancellationToken.None);

            switch (outcome)
            {
                case GroupWriteOutcome.Success:
                    focusButtonAfterRender = IsEditing;
                    await OnRenamed.InvokeAsync(new GroupDto
                    {
                        Id = Group.Id,
                        EventId = Group.EventId,
                        Name = name,
                        SortOrder = Group.SortOrder
                    });
                    await OnEditEnded.InvokeAsync();
                    break;
                case GroupWriteOutcome.Conflict:
                    ShowError($"“{name}” is already a Group on this Event. Names are unique per Event, ignoring case.");
                    break;
                case GroupWriteOutcome.Invalid:
                    ShowError(InvalidMessage(pointers));
                    break;
                case GroupWriteOutcome.NotFound:
                    await OnGone.InvokeAsync();
                    break;
                case GroupWriteOutcome.Forbidden:
                    await OnDenied.InvokeAsync();
                    break;
                default:
                    ShowError(GenericError);
                    break;
            }
        }
        catch (GroupDataUnavailableException)
        {
            ShowError(GenericError);
        }
        finally
        {
            isSaving = false;
        }
    }

    /// <remarks>
    /// Puts the cursor back in the field, so the person who pressed Save lands on what needs fixing rather than on
    /// the button. Skipped once the row has closed (cancelled, or another row opened): there is no field to focus.
    /// </remarks>
    private void ShowError(string message)
    {
        errorMessage = message;
        focusInputAfterRender = IsEditing;
    }

    /// <remarks>
    /// Normal use rarely reaches the specific message: the form caps the name before Api sees it. It covers a form
    /// and Api limit that have drifted apart. Anything else, including an unreadable body, gets the generic message.
    /// </remarks>
    private static string InvalidMessage(IReadOnlyList<string> pointers) =>
        pointers.Contains("/data/attributes/name")
            ? $"That name can't be used. Group names are at most {GroupLimits.NameMaxLength} characters."
            : GenericError;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (module is null)
        {
            return;
        }

        try
        {
            await module.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
        }
    }
}
