using Microsoft.AspNetCore.Components;
using VirtualLeadersGuide.Web.Groups;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>
/// The Groups panel of the Round Robin page (wireframe 7d; P7-10, #154): which of the Event's Groups rotate through
/// this Round Robin, added and removed as the Director clicks, with no Save button.
/// </summary>
/// <remarks>
/// Holds the participating Groups and the writes to them; <see cref="ParticipationPanel"/> draws the list and runs how a
/// write plays out. A write that succeeds changes this panel's own list in place, with no reload. A refusal raises
/// <see cref="OnStale"/> so the page reloads the Groups and participation.
/// </remarks>
public partial class RoundRobinGroupsPanel
{
    [Inject]
    private ApiRoundRobinGroupClient GroupClient { get; set; } = default!;

    /// <summary>Every Group on the Event.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<GroupDto> Groups { get; set; } = [];

    /// <summary>The Round Robin's participating Groups as last loaded.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<RoundRobinGroupDto> Participation { get; set; } = [];

    /// <summary>The Round Robin whose Groups these are.</summary>
    [Parameter, EditorRequired]
    public RoundRobinDto RoundRobin { get; set; } = default!;

    /// <summary>The Event, for the link to its Groups screen.</summary>
    [Parameter, EditorRequired]
    public Guid EventId { get; set; }

    /// <summary>Raised when a write found the page's data out of date, so the page should reload.</summary>
    [Parameter]
    public EventCallback OnStale { get; set; }

    /// <summary>Raised after a Station or Group was added or removed, so the page can redraw the rotation grid.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Raised when the caller turns out not to be allowed to write to this Event's Round Robins.</summary>
    [Parameter]
    public EventCallback OnDenied { get; set; }

    private IReadOnlyList<RoundRobinGroupDto>? loadedParticipation;
    private List<RoundRobinGroupDto> participation = [];
    private GroupParticipationListModel list = default!;
    private IReadOnlyList<ParticipationRow> rows = [];
    private IReadOnlyList<ParticipationOption> addable = [];

    private string ManageGroupsHref => $"dashboard/events/{EventId}/groups";

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(loadedParticipation, Participation))
        {
            loadedParticipation = Participation;
            participation = [.. Participation];
        }

        Rebuild();
    }

    private void Rebuild()
    {
        list = new GroupParticipationListModel(Groups, RoundRobin.Id, participation);
        rows = [.. list.Rows.Select(row => new ParticipationRow(row.Participation.Id, row.Position, row.GroupName))];
        addable = [.. list.Addable.Select(group => new ParticipationOption(group.Id, group.Name))];
    }

    /// <remarks>Only for a write that succeeded: redraws the list, then lets the page redraw the grid. <see cref="OnParametersSet"/> rebuilds without it.</remarks>
    private async Task ChangedAsync()
    {
        Rebuild();
        await OnChanged.InvokeAsync();
    }

    private async Task<ParticipationWriteOutcome> AddAsync(Guid groupId)
    {
        (ParticipationWriteOutcome outcome, RoundRobinGroupDto? row) =
            await GroupClient.AddAsync(RoundRobin.Id, groupId, CancellationToken.None);
        if (outcome == ParticipationWriteOutcome.Success)
        {
            participation.Add(row!);
        }

        return outcome;
    }

    private async Task<ParticipationWriteOutcome> RemoveAsync(Guid rowId)
    {
        ParticipationWriteOutcome outcome = await GroupClient.RemoveAsync(rowId, CancellationToken.None);
        if (outcome == ParticipationWriteOutcome.Success)
        {
            participation.RemoveAll(row => row.Id == rowId);
        }

        return outcome;
    }
}
