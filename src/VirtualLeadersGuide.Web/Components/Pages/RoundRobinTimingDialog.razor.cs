using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Radzen;
using VirtualLeadersGuide.Web.RoundRobins;
using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>
/// The Round Robin timing dialog (wireframe 7c): "New Round Robin" from the Screens page's "+ Round Robin" (P7-6,
/// #150) and "Edit name &amp; timing" from the Round Robin page's header (P7-7, #151).
/// </summary>
/// <remarks>
/// Create mode (no <see cref="Existing"/>) closes with a <see cref="RoundRobinCreated"/>; edit mode closes with the
/// saved <see cref="RoundRobinDto"/>. Both close with <see langword="null"/> on Cancel - except an edit that saved the
/// timing and then had a Break refused, which closes with the saved Round Robin so the page reloads - so the caller
/// can tell a save from a dismissal. Breaks (P7-18, #247) are separate rows in Api, so they are sent one at a time
/// after the Round Robin itself: the timing is already saved by the time a Break can be refused, and the dialog says so. The preview is recomputed from
/// <see cref="RoundRobinFormModel"/> on every render - nothing about it is stored (ADR-0062). Checks run here as
/// well as in Api so a Director sees a problem as they type; Api's 422 is still the authority, and its pointers
/// are mapped back onto the same fields.
/// </remarks>
public partial class RoundRobinTimingDialog
{
    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Inject]
    private ApiRoundRobinClient RoundRobinClient { get; set; } = default!;

    [Inject]
    private ApiRoundRobinBreakClient BreakClient { get; set; } = default!;

    [Inject]
    private BrowserTimeZoneAccessor TimeZoneAccessor { get; set; } = default!;

    /// <summary>The screen the Round Robin will belong to - required to create, ignored when <see cref="Existing"/> is set.</summary>
    [Parameter]
    public ScreenRow? Screen { get; set; }

    /// <summary>The Round Robin being edited as stored, or <see langword="null"/> to create a new one.</summary>
    [Parameter]
    public RoundRobinDto? Existing { get; set; }

    /// <summary>The Round Robin's saved Breaks, shown as read-only rows. Editing and removing them is P7-19 (#248).</summary>
    [Parameter]
    public IReadOnlyList<RoundRobinBreakDto> ExistingBreaks { get; set; } = [];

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
    private RoundRobinDto? savedWhileOpen;
    private EditContext editContext = default!;

    /// <remarks>
    /// The dialog is only ever opened from a click, so the circuit is connected and the browser's timezone is
    /// available here - unlike a page's own first render (see <c>EventEditor</c>). The <see cref="EditContext"/> is made
    /// before that first <c>await</c>, since the form renders as soon as this yields; the values are filled in after.
    /// </remarks>
    protected override async Task OnInitializedAsync()
    {
        if (Existing is null && Screen is null)
        {
            throw new InvalidOperationException("RoundRobinTimingDialog needs a Screen to create on or an Existing Round Robin to edit.");
        }

        editContext = new EditContext(model);
        editContext.OnFieldChanged += (_, _) => ClearErrors();
        zone = await TimeZoneAccessor.GetTimeZoneAsync();
        if (Existing is null)
        {
            model.StartsAtLocal = RoundRobinDefaults.FirstSessionStart(EventStartsAt, EventEndsAt, zone);
            return;
        }

        RoundRobinFormModel stored = RoundRobinFormModel.From(Existing, zone, ExistingBreaks);
        model.Name = stored.Name;
        model.StartsAtLocal = stored.StartsAtLocal;
        model.SessionCount = stored.SessionCount;
        model.SessionMinutes = stored.SessionMinutes;
        model.ChangeoverMinutes = stored.ChangeoverMinutes;
        model.Breaks.AddRange(stored.Breaks);
    }

    private bool IsEdit => Existing is not null;

    /// <remarks>Worked out from the <em>saved</em> timing, so it holds still while the Director edits the numbers.</remarks>
    private string? ReductionWarning => Existing is null
        ? null
        : SessionSchedule.ReductionWarning(Existing, model.SessionCount, zone, model.Breaks.Where(row => row.IsSaved).Select(row => row.ToGap()));

    private IReadOnlyList<SessionSlot> Slots => model.Slots(zone);

    private IReadOnlyList<TimelineItem> Timeline => model.Timeline(zone);

    /// <remarks>The gaps a Break can follow. A saved row the lowered count has left behind keeps its own, so its select still reads true.</remarks>
    private IEnumerable<int> AfterOptions(BreakRow row) =>
        Enumerable.Range(1, Math.Max(model.SessionCount - 1, 0)).Union(row.IsSaved ? [row.AfterSession] : []);

    private void AddBreak()
    {
        model.AddBreak();
        ClearErrors();
    }

    private void RemoveBreak(BreakRow row)
    {
        model.Breaks.Remove(row);
        ClearErrors();
    }

    /// <remarks>Closes with the saved Round Robin when this dialog already saved the timing, so the page behind it reloads.</remarks>
    private void Cancel() => DialogService.Close(savedWhileOpen);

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

    /// <remarks>Create closes with the new id, edit with the stored Round Robin; every refusal keeps the dialog open with its message.</remarks>
    private async Task SaveAsync()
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
            DateTimeOffset startsAt = SessionSchedule.ToUtc(model.StartsAtLocal!.Value, zone);
            (RoundRobinWriteOutcome outcome, RoundRobinDto? saved, IReadOnlyList<FormError> apiErrors) = Existing is { } existing
                ? await RoundRobinClient.UpdateAsync(
                    existing.Id, model.Name, startsAt, model.SessionMinutes, model.ChangeoverMinutes, model.SessionCount,
                    CancellationToken.None)
                : await RoundRobinClient.CreateAsync(
                    Screen!.TabId, Screen.SubTabId, model.Name, startsAt,
                    model.SessionMinutes, model.ChangeoverMinutes, model.SessionCount, CancellationToken.None);

            switch (outcome)
            {
                case RoundRobinWriteOutcome.Success:
                    await SaveBreaksAndCloseAsync(saved!);
                    return;
                case RoundRobinWriteOutcome.Invalid:
                    errors = apiErrors;
                    alertMessage = errors.Count == 0 ? "Some of those values were refused. Check them and try again." : null;
                    break;
                case RoundRobinWriteOutcome.Forbidden:
                    alertMessage = IsEdit
                        ? "You don't have permission to change this Round Robin."
                        : "You don't have permission to add a Round Robin to this Event.";
                    break;
                case RoundRobinWriteOutcome.SlotHasInfoPage:
                    alertMessage = "This screen holds an InfoPage, so it can't have a Round Robin.";
                    break;
                case RoundRobinWriteOutcome.AlreadyExists:
                    alertMessage = "This screen already has a Round Robin. Cancel to see the updated list.";
                    break;
                case RoundRobinWriteOutcome.NotFound:
                    alertMessage = "This Round Robin was deleted. Cancel to go back.";
                    break;
            }
        }
        catch (RoundRobinDataUnavailableException)
        {
            alertMessage = IsEdit
                ? "Something went wrong saving the Round Robin. Try again."
                : "Something went wrong creating the Round Robin. Try again.";
        }
        finally
        {
            isBusy = false;
        }
    }

    /// <remarks>
    /// A saved Break the lowered count left without a Session after it was deleted by Api with the save, so its row goes
    /// too. The Breaks are sent in Session order; one that fails stays in the list with its message and doesn't stop the
    /// rest, so the Director sees every problem at once. In create mode the Round Robin exists whatever happens, so the
    /// dialog closes with a count of the Breaks that didn't make it, and the page says so.
    /// </remarks>
    private async Task SaveBreaksAndCloseAsync(RoundRobinDto saved)
    {
        savedWhileOpen = saved;
        model.Breaks.RemoveAll(row => row.IsSaved && row.AfterSession >= saved.SessionCount);

        BreakSendResult sent = await SendBreaksAsync(saved);

        int notSaved = model.Breaks.Count(row => !row.IsSaved && row.AfterSession < saved.SessionCount);
        if (notSaved == 0 && sent.Failures.Count == 0 && !sent.Forbidden && !sent.Unavailable)
        {
            DialogService.Close(IsEdit ? saved : new RoundRobinCreated(saved.Id, 0));
            return;
        }

        if (!IsEdit)
        {
            DialogService.Close(new RoundRobinCreated(saved.Id, notSaved));
            return;
        }

        Existing = saved;
        errors = sent.Failures;
        alertMessage = sent.Forbidden
            ? "The timing was saved, but you don't have permission to add breaks to this Round Robin."
            : sent.Unavailable
                ? "The timing was saved, but something went wrong saving a break. Try again."
                : "The timing was saved, but a break was refused. Fix it below and save again, or cancel to keep what is saved.";
    }

    /// <summary>What sending the unsaved Breaks left behind.</summary>
    /// <param name="Failures">The per-field messages for Breaks Api refused, keyed to their rows.</param>
    /// <param name="Forbidden">Whether Api refused the caller on any Break.</param>
    /// <param name="Unavailable">Whether Api couldn't be reached for any Break.</param>
    private readonly record struct BreakSendResult(List<FormError> Failures, bool Forbidden, bool Unavailable);

    /// <remarks>Sends each unsaved Break in Session order, marking the ones that saved and collecting what the rest were refused for.</remarks>
    private async Task<BreakSendResult> SendBreaksAsync(RoundRobinDto saved)
    {
        var failures = new List<FormError>();
        bool forbidden = false;
        bool unavailable = false;
        foreach (BreakRow row in model.UnsavedBreaks())
        {
            int index = model.Breaks.IndexOf(row);
            try
            {
                (RoundRobinBreakWriteOutcome outcome, RoundRobinBreakDto? added, IReadOnlyList<FormError> breakErrors) =
                    await BreakClient.AddAsync(saved.Id, row.AfterSession, row.Minutes, row.Label, CancellationToken.None);

                switch (outcome)
                {
                    case RoundRobinBreakWriteOutcome.Success:
                        row.SavedId = added!.Id;
                        break;
                    case RoundRobinBreakWriteOutcome.Invalid:
                        failures.AddRange(breakErrors.Count == 0
                            ? [new FormError(BreakRow.ErrorKey(index, "minutes"), "This break was refused. Check it and try again.")]
                            : breakErrors.Select(error => new FormError(BreakRow.ErrorKey(index, error.Field), error.Message)));
                        break;
                    case RoundRobinBreakWriteOutcome.AlreadyExists:
                        failures.Add(new FormError(
                            BreakRow.ErrorKey(index, "afterSession"),
                            $"There's already a break after Session {row.AfterSession}. Pick another session or lengthen that one."));
                        break;
                    case RoundRobinBreakWriteOutcome.Forbidden:
                        forbidden = true;
                        break;
                }
            }
            catch (RoundRobinDataUnavailableException)
            {
                unavailable = true;
            }
        }

        return new BreakSendResult(failures, forbidden, unavailable);
    }
}
