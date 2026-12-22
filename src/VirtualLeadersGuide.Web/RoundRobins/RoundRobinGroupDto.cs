namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One Group taking part in a Round Robin, as the dashboard reads it (P7-10, #154).</summary>
public sealed class RoundRobinGroupDto
{
    /// <summary>The participation row's id - what a removal targets.</summary>
    public required Guid Id { get; init; }

    /// <summary>The Round Robin the Group takes part in.</summary>
    public required Guid RoundRobinId { get; init; }

    /// <summary>The Group that takes part.</summary>
    public required Guid GroupId { get; init; }

    /// <summary>Its position among the Round Robin's Groups. Assigned as one more than the highest and never renumbered.</summary>
    public required int SortOrder { get; init; }
}
