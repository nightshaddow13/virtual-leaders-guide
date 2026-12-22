using VirtualLeadersGuide.Web.Groups;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One row of the Groups list - a participating Group beside its name (wireframe 7d).</summary>
/// <param name="Participation">The participation row.</param>
/// <param name="Position">Its 1-based place in the list.</param>
/// <param name="GroupName">The Group's name.</param>
public sealed record GroupParticipationRow(RoundRobinGroupDto Participation, int Position, string GroupName);

/// <summary>What the Groups panel shows for one Round Robin: the Groups taking part, and the Event's Groups that could still join.</summary>
/// <remarks>
/// Pure, so it needs no request of its own. Every Group on the Event is eligible - a Group is shared by all of an
/// Event's Round Robins (CONTEXT.md) - which mirrors the rule Api enforces on create.
/// </remarks>
public sealed class GroupParticipationListModel
{
    /// <summary>Builds the model.</summary>
    /// <param name="eventGroups">Every Group on the Event.</param>
    /// <param name="roundRobinId">The Round Robin whose Groups to list.</param>
    /// <param name="participation">The Round Robin's participating Groups as the panel holds them: as loaded, plus whatever it has added or removed since.</param>
    public GroupParticipationListModel(
        IEnumerable<GroupDto> eventGroups, Guid roundRobinId, IEnumerable<RoundRobinGroupDto> participation)
    {
        List<GroupDto> groups = [.. eventGroups
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Name, StringComparer.OrdinalIgnoreCase)];
        Dictionary<Guid, GroupDto> groupsById = groups.ToDictionary(group => group.Id);

        IEnumerable<RoundRobinGroupDto> ordered = participation
            .Where(row => row.RoundRobinId == roundRobinId && groupsById.ContainsKey(row.GroupId))
            .OrderBy(row => row.SortOrder);

        Rows = [.. ordered.Select((row, index) => new GroupParticipationRow(row, index + 1, groupsById[row.GroupId].Name))];

        HashSet<Guid> taking = [.. Rows.Select(row => row.Participation.GroupId)];
        Addable = [.. groups.Where(group => !taking.Contains(group.Id))];
        EventGroupCount = groups.Count;
    }

    /// <summary>The Groups taking part, in the order they were added.</summary>
    public IReadOnlyList<GroupParticipationRow> Rows { get; }

    /// <summary>The Event's Groups that don't take part yet, in the Groups' own order.</summary>
    public IReadOnlyList<GroupDto> Addable { get; }

    /// <summary>How many Groups the Event has.</summary>
    public int EventGroupCount { get; }

    /// <summary>"N of M Groups" - how many of the Event's Groups take part.</summary>
    public string Summary => $"{Rows.Count} of {EventGroupCount} Groups";

    /// <summary>The Event has no Groups at all, so there is nothing to choose from.</summary>
    public bool HasNoGroups => EventGroupCount == 0;

    /// <summary>Every Group on the Event already takes part.</summary>
    public bool AllAdded => EventGroupCount > 0 && Addable.Count == 0;
}
