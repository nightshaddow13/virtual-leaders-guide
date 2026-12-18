using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Radzen;
using VirtualLeadersGuide.Web.RoundRobins;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>
/// The "New Round Robin" dialog (wireframe 7c, P7-6 #150), opened from the Screens page's "+ Round Robin".
/// </summary>
/// <remarks>
/// Closes with the new Round Robin's id (<see cref="Guid"/>) on success and <see langword="null"/> on Cancel, so
/// the caller can tell a created Round Robin from a dismissal. The preview is recomputed from
/// <see cref="RoundRobinFormModel"/> on every render - nothing about it is stored (ADR-0062). Checks run here as
/// well as in Api so a Director sees a problem as they type; Api's 422 is still the authority, and its pointers
/// are mapped back onto the same fields.
/// </remarks>
public partial class CreateRoundRobinDialog
{
    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Inject]
    private ApiRoundRobinClient RoundRobinClient { get; set; } = default!;

    [Inject]
    private BrowserTimeZoneAccessor TimeZoneAccessor { get; set; } = default!;

    /// <summary>The screen the Round Robin will belong to.</summary>
    [Parameter, EditorRequired]
    public ScreenRow Screen { get; set; } = default!;

    /// <summary>The Event's start, or <see langword="null"/> - the first session may not begin before it.</summary>
    [Parameter]
    public DateTimeOffset? EventStartsAt { get; set; }

    /// <summary>The Event's end, or <see langword="null"/> - the last session may not end after it.</summary>
    [Parameter]
    public DateTimeOffset? EventEndsAt { get; set; }

    private readonly RoundRobinFormModel model = new();
    private IReadOnlyList<FormError> errors = [];
    private TimeZoneInfo zone = TimeZoneInfo.Utc;
    private string? alertMessage;
    private bool isBusy;
    private int countInputKey;
    private EditContext editContext = default!;

    /// <remarks>
    /// The dialog is only ever opened from a click, so the circuit is connected and the browser's timezone is
    /// available here - unlike a page's own first render (see <c>EventEditor</c>).
    /// </remarks>
    protected override async Task OnInitializedAsync()
    {
        editContext = new EditContext(model);
        editContext.OnFieldChanged += (_, _) => ClearErrors();
        zone = await TimeZoneAccessor.GetTimeZoneAsync();
        model.StartsAtLocal = RoundRobinDefaults.FirstSessionStart(EventStartsAt, EventEndsAt, zone);
    }

    private IReadOnlyList<SessionSlot> Slots => model.Slots(zone);

    private RenderFragment FieldError(string field) => builder =>
    {
        foreach (FormError error in errors.Where(e => e.Field == field))
        {
            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "class", "rz-messages-error");
            builder.AddAttribute(2, "role", "alert");
            builder.AddContent(3, error.Message);
            builder.CloseElement();
        }
    };

    /// <remarks>A shown problem describes the values as they were at the last submit, so any edit clears it rather than leaving it stale; Create checks again.</remarks>
    private void ClearErrors()
    {
        errors = [];
        alertMessage = null;
    }

    private void SetSessionCount(int value)
    {
        model.SessionCount = RoundRobinFormModel.ClampSessionCount(value);
        ClearErrors();
    }

    /// <remarks>
    /// Typing 7 or more snaps back to 6 (wireframe 7c); text that isn't a number leaves the count alone. When the
    /// count is already at the cap, the model value doesn't change, so Blazor wouldn't patch the DOM and the typed
    /// "7" would stay in the box. Bumping <see cref="countInputKey"/> recreates the input, which forces the box to
    /// show the model's value again.
    /// </remarks>
    private void OnSessionCountChanged(ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), out int typed))
        {
            SetSessionCount(typed);
        }

        countInputKey++;
    }

    private async Task CreateAsync()
    {
        alertMessage = null;
        errors = model.Validate(EventStartsAt, EventEndsAt, zone);
        if (errors.Count > 0)
        {
            return;
        }

        isBusy = true;
        try
        {
            (RoundRobinWriteOutcome outcome, RoundRobinDto? created, IReadOnlyList<string> pointers) =
                await RoundRobinClient.CreateAsync(
                    Screen.TabId, Screen.SubTabId, model.Name, SessionSchedule.ToUtc(model.StartsAtLocal!.Value, zone),
                    model.SessionMinutes, model.ChangeoverMinutes, model.SessionCount, CancellationToken.None);

            switch (outcome)
            {
                case RoundRobinWriteOutcome.Success:
                    DialogService.Close(created!.Id);
                    return;
                case RoundRobinWriteOutcome.Invalid:
                    errors = [.. pointers.Select(pointer => new FormError(pointer[(pointer.LastIndexOf('/') + 1)..], "Check this value and try again."))];
                    alertMessage = errors.Count == 0 ? "Some of those values were refused. Check them and try again." : null;
                    break;
                case RoundRobinWriteOutcome.Forbidden:
                    alertMessage = "You don't have permission to add a Round Robin to this Event.";
                    break;
                case RoundRobinWriteOutcome.SlotHasInfoPage:
                    alertMessage = "This screen holds an InfoPage, so it can't have a Round Robin.";
                    break;
                case RoundRobinWriteOutcome.AlreadyExists:
                    alertMessage = "This screen already has a Round Robin. Cancel to see the updated list.";
                    break;
            }
        }
        catch (RoundRobinDataUnavailableException)
        {
            alertMessage = "Something went wrong creating the Round Robin. Try again.";
        }
        finally
        {
            isBusy = false;
        }
    }
}
