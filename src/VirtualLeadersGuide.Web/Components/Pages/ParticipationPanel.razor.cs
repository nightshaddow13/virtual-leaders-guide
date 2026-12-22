using Microsoft.AspNetCore.Components;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>One row of a <see cref="ParticipationPanel"/>'s list.</summary>
/// <param name="Id">The row's id - what <see cref="ParticipationPanel.Remove"/> is given.</param>
/// <param name="Position">Its 1-based place in the list.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Color">A CSS colour for a stripe beside it, or <see langword="null"/> for no stripe.</param>
/// <param name="Detail">A short note after the name, or <see langword="null"/> for none.</param>
public sealed record ParticipationRow(Guid Id, int Position, string Name, string? Color = null, string? Detail = null);

/// <summary>One thing the panel's dropdown offers to add.</summary>
/// <param name="Id">Its id - what <see cref="ParticipationPanel.Add"/> is given.</param>
/// <param name="Name">What it is called.</param>
public sealed record ParticipationOption(Guid Id, string Name);

/// <summary>
/// The list-and-add panel the Stations and Groups panels share (wireframe 7d; P7-9, #153; P7-10, #154): what takes part
/// in the rotation, added and removed as the Director clicks, with no Save button.
/// </summary>
/// <remarks>
/// <para>
/// Owns how a write plays out, so the two can't drift apart: the controls are disabled while it is in flight, and the
/// outcome decides the reaction. A success raises <see cref="OnChanged"/> so the wrapper, which has already changed its
/// own list inside the delegate, redraws. One the server refuses because the world moved on (the Section was reaped, the
/// row was added from another tab) raises <see cref="OnStale"/> so the page reloads, and says so inline. A 403 raises
/// <see cref="OnDenied"/>.
/// </para>
/// <para>
/// Removing never asks first: it deletes nothing but the row, and adding the same thing back is one click.
/// </para>
/// </remarks>
public partial class ParticipationPanel
{
    /// <summary>The panel's heading, also the list's accessible name.</summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = "";

    /// <summary>The "N of M" summary beside the heading.</summary>
    [Parameter, EditorRequired]
    public string Summary { get; set; } = "";

    /// <summary>What takes part, in order.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<ParticipationRow> Rows { get; set; } = [];

    /// <summary>What the dropdown offers.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<ParticipationOption> Addable { get; set; } = [];

    /// <summary>There is nothing at all to choose from, so <see cref="Empty"/> replaces the list and the dropdown.</summary>
    [Parameter]
    public bool HasNone { get; set; }

    /// <summary>Everything already takes part, so the dropdown is disabled and shows <see cref="AllAddedPlaceholder"/>.</summary>
    [Parameter]
    public bool AllAdded { get; set; }

    /// <summary>The message shown when <see cref="HasNone"/>.</summary>
    [Parameter]
    public RenderFragment? Empty { get; set; }

    /// <summary>The note under the dropdown.</summary>
    [Parameter]
    public RenderFragment? Caption { get; set; }

    /// <summary>The dropdown's placeholder while there is something to add.</summary>
    [Parameter, EditorRequired]
    public string AddPlaceholder { get; set; } = "";

    /// <summary>The dropdown's placeholder once <see cref="AllAdded"/>.</summary>
    [Parameter, EditorRequired]
    public string AllAddedPlaceholder { get; set; } = "";

    /// <summary>The dropdown's accessible name.</summary>
    [Parameter, EditorRequired]
    public string AddLabel { get; set; } = "";

    /// <summary>Adds the chosen thing and, on success, changes the wrapper's own list. Given the chosen id.</summary>
    [Parameter, EditorRequired]
    public Func<Guid, Task<ParticipationWriteOutcome>> Add { get; set; } = default!;

    /// <summary>Removes a row and, on success, changes the wrapper's own list. Given the row's id.</summary>
    [Parameter, EditorRequired]
    public Func<Guid, Task<ParticipationWriteOutcome>> Remove { get; set; } = default!;

    /// <summary>Shown when an add is refused as invalid (422): what was chosen can no longer take part.</summary>
    [Parameter, EditorRequired]
    public string InvalidMessage { get; set; } = "";

    /// <summary>Shown when an add is refused as a duplicate (409): it already takes part.</summary>
    [Parameter, EditorRequired]
    public string DuplicateMessage { get; set; } = "";

    /// <summary>Raised after a write succeeded, so the wrapper redraws from the list it just changed.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Raised when a write found the page's data out of date, so the page should reload.</summary>
    [Parameter]
    public EventCallback OnStale { get; set; }

    /// <summary>Raised when the caller turns out not to be allowed to write to this Event's Round Robins.</summary>
    [Parameter]
    public EventCallback OnDenied { get; set; }

    private Guid? selectedId;
    private bool busy;
    private string? message;

    private async Task AddSelectedAsync()
    {
        if (selectedId is not { } id)
        {
            return;
        }

        await WriteAsync(() => Add(id), onSuccess: () => selectedId = null);
    }

    /// <remarks>
    /// Shared by Add and Remove. The two refusal messages are for the outcomes only Add can get, so a Remove that
    /// somehow reached them would show them too - harmless, since the Api never answers a delete that way.
    /// </remarks>
    private async Task WriteAsync(Func<Task<ParticipationWriteOutcome>> write, Action? onSuccess)
    {
        busy = true;
        message = null;
        try
        {
            ParticipationWriteOutcome outcome = await write();
            switch (outcome)
            {
                case ParticipationWriteOutcome.Success:
                    onSuccess?.Invoke();
                    busy = false;
                    await OnChanged.InvokeAsync();
                    return;
                case ParticipationWriteOutcome.Forbidden:
                    await OnDenied.InvokeAsync();
                    return;
                case ParticipationWriteOutcome.Invalid:
                    message = InvalidMessage;
                    await OnStale.InvokeAsync();
                    return;
                case ParticipationWriteOutcome.AlreadyTakingPart:
                    message = DuplicateMessage;
                    await OnStale.InvokeAsync();
                    return;
            }
        }
        catch (RoundRobinDataUnavailableException)
        {
            message = "Something went wrong saving that. Try again.";
        }
        finally
        {
            busy = false;
        }
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (selectedId is { } id && Addable.All(option => option.Id != id))
        {
            selectedId = null;
        }
    }
}
