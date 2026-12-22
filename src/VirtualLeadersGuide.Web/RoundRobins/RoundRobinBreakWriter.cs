namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>What sending the timing dialog's Breaks left behind (P7-18, #247; VLG-1-7-19, #248).</summary>
public sealed class BreakSendResult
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

/// <summary>
/// Sends the timing dialog's Break writes to Api - removals, changes and additions - one at a time, keeping
/// <see cref="RoundRobinFormModel"/> in step with what has landed (ADR-0085's amendment).
/// </summary>
/// <remarks>
/// It sends nothing in any order of its own: the dialog calls it in the order that keeps every write inside the Event
/// (see <see cref="RoundRobinFormModel.OrderedChanges"/>). A write that fails never stops the rest, so the Director sees
/// every problem at once; what happened is collected on the <see cref="BreakSendResult"/> it is given.
/// </remarks>
/// <param name="client">The Api client the writes go through.</param>
/// <param name="model">The dialog's values, whose rows are marked as stored once a write lands.</param>
public sealed class RoundRobinBreakWriter(ApiRoundRobinBreakClient client, RoundRobinFormModel model)
{
    /// <summary>Deletes each Break the Director removed. One that fails stays on <see cref="RoundRobinFormModel.RemovedBreaks"/> for the next save.</summary>
    /// <param name="sent">Where what happened is recorded.</param>
    public async Task RemoveAsync(BreakSendResult sent)
    {
        foreach (BreakRow row in model.RemovedBreaks.ToList())
        {
            try
            {
                switch (await client.RemoveAsync(row.SavedId!.Value, CancellationToken.None))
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

    /// <summary>
    /// Sends each changed Break in the order given, marking the ones that saved as stored. A Break that is already gone
    /// drops out of the list, since there is nothing left to change.
    /// </summary>
    /// <param name="rows">The changed rows, in the order to send them.</param>
    /// <param name="sent">Where what happened is recorded.</param>
    public async Task ChangeAsync(IReadOnlyList<BreakRow> rows, BreakSendResult sent)
    {
        foreach (BreakRow row in rows)
        {
            int index = model.Breaks.IndexOf(row);
            try
            {
                (RoundRobinBreakWriteOutcome outcome, _, IReadOnlyList<FormError> breakErrors) =
                    await client.UpdateAsync(row.SavedId!.Value, row.AfterSession, row.Minutes, row.Label, CancellationToken.None);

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

    /// <summary>Sends each unsaved Break in Session order, marking the ones that saved and collecting what the rest were refused for.</summary>
    /// <param name="roundRobinId">The Round Robin the Breaks belong to.</param>
    /// <param name="sent">Where what happened is recorded.</param>
    public async Task AddAsync(Guid roundRobinId, BreakSendResult sent)
    {
        foreach (BreakRow row in model.UnsavedBreaks())
        {
            int index = model.Breaks.IndexOf(row);
            try
            {
                (RoundRobinBreakWriteOutcome outcome, RoundRobinBreakDto? added, IReadOnlyList<FormError> breakErrors) =
                    await client.AddAsync(roundRobinId, row.AfterSession, row.Minutes, row.Label, CancellationToken.None);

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
