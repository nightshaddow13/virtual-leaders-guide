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
/// can tell a save from a dismissal. Breaks (P7-18, #247; VLG-1-7-19, #248) are separate rows in Api, so they are sent
/// one at a time around the Round Robin itself, in an order that never lets a valid edit be refused for fit
/// (ADR-0085's amendment): removals, then changes that don't lengthen the day, then the timing, then the remaining
/// changes, then additions. Anything already written stays written if a later step is refused, and the dialog says so.
/// The preview is recomputed from <see cref="RoundRobinFormModel"/> on every render - nothing about it is stored
/// (ADR-0062). Checks run here as well as in Api so a Director sees a problem as they type; Api's 422 is still the
/// authority, and its pointers are mapped back onto the same fields.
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

    /// <summary>The Round Robin's saved Breaks, shown as rows the Director can change or remove (VLG-1-7-19, #248).</summary>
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
        : SessionSchedule.ReductionWarning(Existing, model.SessionCount, zone, model.StoredGaps());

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

    /// <remarks>A saved row is only dropped from the list here; the save deletes it, and Cancel keeps it.</remarks>
    private void RemoveBreak(BreakRow row)
    {
        model.RemoveBreak(row);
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
        var sent = new BreakSendResult();
        try
        {
            IReadOnlyList<BreakRow> afterTiming = [];
            if (Existing is { } stored)
            {
                (IReadOnlyList<BreakRow> beforeTiming, afterTiming) = model.OrderedChanges(stored.SessionCount);
                await RemoveBreaksAsync(sent);
                await ChangeBreaksAsync(beforeTiming, sent);
            }

            DateTimeOffset startsAt = SessionSchedule.ToUtc(model.StartsAtLocal!.Value, zone);
            (RoundRobinWriteOutcome outcome, RoundRobinDto? saved, IReadOnlyList<FormError> apiErrors) = Existing is { } existing
                ? await RoundRobinClient.UpdateAsync(
                    existing.Id, model.Name, startsAt, model.SessionMinutes, model.ChangeoverMinutes, model.SessionCount,
                    CancellationToken.None)
                : await RoundRobinClient.CreateAsync(
                    Screen!.TabId, Screen.SubTabId, model.Name, startsAt,
                    model.SessionMinutes, model.ChangeoverMinutes, model.SessionCount, CancellationToken.None);

            errors = sent.Failures;
            switch (outcome)
            {
                case RoundRobinWriteOutcome.Success:
                    await ChangeBreaksAsync(afterTiming, sent);
                    await SaveBreaksAndCloseAsync(saved!, sent);
                    return;
                case RoundRobinWriteOutcome.Invalid:
                    errors = [.. sent.Failures, .. apiErrors];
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

            NoteBreaksWrittenBeforeTiming(sent);
        }
        catch (RoundRobinDataUnavailableException)
        {
            alertMessage = IsEdit
                ? "Something went wrong saving the Round Robin. Try again."
                : "Something went wrong creating the Round Robin. Try again.";
            NoteBreaksWrittenBeforeTiming(sent);
        }
        finally
        {
            isBusy = false;
        }
    }

    /// <remarks>
    /// Removals and early changes land before the timing, so a refused or failed timing can leave them written. Say so,
    /// and make Cancel close with the stored Round Robin so the page behind reloads and shows them.
    /// </remarks>
    private void NoteBreaksWrittenBeforeTiming(BreakSendResult sent)
    {
        if (!sent.Wrote || Existing is null)
        {
            return;
        }

        savedWhileOpen ??= Existing;
        alertMessage = $"Your break changes were saved, but the timing wasn't. {alertMessage ?? "Fix the fields below and save again."}";
    }


    /// <remarks>
    /// A saved Break the lowered count left without a Session after it was deleted by Api with the save, so its row goes
    /// too. Changes that follow the timing and then the additions are sent next; one that fails stays in the list with
    /// its message and doesn't stop the rest, so the Director sees every problem at once. In create mode the Round Robin
    /// exists whatever happens, so the dialog closes with a count of the Breaks that didn't make it, and the page says
    /// so.
    /// </remarks>
    private async Task SaveBreaksAndCloseAsync(RoundRobinDto saved, BreakSendResult sent)
    {
        savedWhileOpen = saved;
        model.Breaks.RemoveAll(row => row.IsSaved && row.SavedAfterSession >= saved.SessionCount);

        await AddBreaksAsync(saved, sent);

        int notSaved = model.Breaks.Count(row => !row.IsSaved && row.AfterSession < saved.SessionCount);
        bool everythingLanded = notSaved == 0 && model.ChangedBreaks().Count == 0 && model.RemovedBreaks.Count == 0
            && sent.Failures.Count == 0 && !sent.Forbidden && !sent.Unavailable && !sent.Gone;
        if (everythingLanded)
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
            ? "The timing was saved, but you don't have permission to change breaks on this Round Robin."
            : sent.Unavailable
                ? "The timing was saved, but something went wrong saving a break. Try again."
                : sent.Gone && sent.Failures.Count == 0
                    ? "The timing was saved, but a break was removed by someone else. Save again, or cancel to see what is stored."
                    : "The timing was saved, but a break was refused. Fix it below and save again, or cancel to keep what is saved.";
    }

    /// <summary>What sending the Breaks left behind.</summary>
    private sealed class BreakSendResult
    {
        /// <summary>The per-field messages for Breaks Api refused, keyed to their rows.</summary>
        public List<FormError> Failures { get; } = [];

        /// <summary>Whether Api refused the caller on any Break.</summary>
        public bool Forbidden { get; set; }

        /// <summary>Whether Api couldn't be reached for any Break.</summary>
        public bool Unavailable { get; set; }

        /// <summary>Whether a Break the Director changed was already gone, removed by someone else.</summary>
        public bool Gone { get; set; }

        /// <summary>Whether any Break write has landed in Api.</summary>
        public bool Wrote { get; set; }
    }

    /// <remarks>Deletes each Break the Director removed. One that fails stays on <see cref="RoundRobinFormModel.RemovedBreaks"/> for the next save.</remarks>
    private async Task RemoveBreaksAsync(BreakSendResult sent)
    {
        foreach (BreakRow row in model.RemovedBreaks.ToList())
        {
            try
            {
                switch (await BreakClient.RemoveAsync(row.SavedId!.Value, CancellationToken.None))
                {
                    case RoundRobinBreakWriteOutcome.Success:
                        model.RemovedBreaks.Remove(row);
                        sent.Wrote = true;
                        break;
                    case RoundRobinBreakWriteOutcome.Forbidden:
                        sent.Forbidden = true;
                        break;
                }
            }
            catch (RoundRobinDataUnavailableException)
            {
                sent.Unavailable = true;
            }
        }
    }

    /// <remarks>
    /// Sends each changed Break in the order given, marking the ones that saved as stored. A Break that is already gone
    /// drops out of the list, since there is nothing left to change.
    /// </remarks>
    private async Task ChangeBreaksAsync(IReadOnlyList<BreakRow> rows, BreakSendResult sent)
    {
        foreach (BreakRow row in rows)
        {
            int index = model.Breaks.IndexOf(row);
            try
            {
                (RoundRobinBreakWriteOutcome outcome, _, IReadOnlyList<FormError> breakErrors) =
                    await BreakClient.UpdateAsync(row.SavedId!.Value, row.AfterSession, row.Minutes, row.Label, CancellationToken.None);

                switch (outcome)
                {
                    case RoundRobinBreakWriteOutcome.Success:
                        row.MarkSaved(row.SavedId.Value);
                        sent.Wrote = true;
                        break;
                    case RoundRobinBreakWriteOutcome.NotFound:
                        model.Breaks.Remove(row);
                        sent.Gone = true;
                        break;
                    default:
                        AddRefusal(sent, index, row, outcome, breakErrors);
                        break;
                }
            }
            catch (RoundRobinDataUnavailableException)
            {
                sent.Unavailable = true;
            }
        }
    }

    /// <remarks>Sends each unsaved Break in Session order, marking the ones that saved and collecting what the rest were refused for.</remarks>
    private async Task AddBreaksAsync(RoundRobinDto saved, BreakSendResult sent)
    {
        foreach (BreakRow row in model.UnsavedBreaks())
        {
            int index = model.Breaks.IndexOf(row);
            try
            {
                (RoundRobinBreakWriteOutcome outcome, RoundRobinBreakDto? added, IReadOnlyList<FormError> breakErrors) =
                    await BreakClient.AddAsync(saved.Id, row.AfterSession, row.Minutes, row.Label, CancellationToken.None);

                if (outcome == RoundRobinBreakWriteOutcome.Success)
                {
                    row.MarkSaved(added!.Id);
                    sent.Wrote = true;
                }
                else
                {
                    AddRefusal(sent, index, row, outcome, breakErrors);
                }
            }
            catch (RoundRobinDataUnavailableException)
            {
                sent.Unavailable = true;
            }
        }
    }

    /// <summary>Records why Api refused a Break write: the messages go on the row's own fields.</summary>
    private static void AddRefusal(
        BreakSendResult sent, int index, BreakRow row, RoundRobinBreakWriteOutcome outcome, IReadOnlyList<FormError> breakErrors)
    {
        switch (outcome)
        {
            case RoundRobinBreakWriteOutcome.Invalid:
                sent.Failures.AddRange(breakErrors.Count == 0
                    ? [new FormError(BreakRow.ErrorKey(index, "minutes"), "This break was refused. Check it and try again.")]
                    : breakErrors.Select(error => new FormError(BreakRow.ErrorKey(index, error.Field), error.Message)));
                break;
            case RoundRobinBreakWriteOutcome.AlreadyExists:
                sent.Failures.Add(new FormError(
                    BreakRow.ErrorKey(index, "afterSession"),
                    $"There's already a break after Session {row.AfterSession}. Pick another session or lengthen that one."));
                break;
            case RoundRobinBreakWriteOutcome.Forbidden:
                sent.Forbidden = true;
                break;
        }
    }
}
