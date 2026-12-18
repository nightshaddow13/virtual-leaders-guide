namespace VirtualLeadersGuide.Web.Groups;

/// <summary>The dashboard's view of a single Group, mapped from Api's <c>/api/groups</c> resource (P7-2, #146).</summary>
public sealed class GroupDto
{
    /// <summary>This Group's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The Event this Group belongs to.</summary>
    public required Guid EventId { get; init; }

    /// <summary>This Group's display name.</summary>
    public required string Name { get; init; }

    /// <summary>This Group's position among its Event's Groups.</summary>
    public required int SortOrder { get; init; }
}
