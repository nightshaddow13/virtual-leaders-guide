namespace VirtualLeadersGuide.Web.Groups;

/// <summary>A Group resource object, as <see cref="ApiGroupClient"/> sends and reads it.</summary>
internal sealed class GroupResourceObject
{
    /// <summary>The JSON:API resource type - always <c>"groups"</c>.</summary>
    public required string Type { get; init; }

    /// <summary>This Group's id - absent on a create request body.</summary>
    public string? Id { get; init; }

    /// <summary>This Group's attributes.</summary>
    public GroupAttributesDto? Attributes { get; init; }
}

/// <summary>A Group's attributes, as sent or received.</summary>
/// <remarks>Every property is nullable so a request can omit one: <c>sortOrder</c> is server-assigned, and sending it is a 422.</remarks>
internal sealed class GroupAttributesDto
{
    /// <summary>The Event this Group belongs to.</summary>
    public Guid? EventId { get; init; }

    /// <summary>This Group's display name.</summary>
    public string? Name { get; init; }

    /// <summary>This Group's position among its Event's Groups - only ever present in a response.</summary>
    public int? SortOrder { get; init; }
}

/// <summary>A JSON:API collection document carrying Groups.</summary>
internal sealed class GroupCollectionDocument
{
    /// <summary>The Group resource objects this document carries.</summary>
    public required List<GroupResourceObject> Data { get; init; }
}

/// <summary>A single-resource JSON:API document carrying a Group.</summary>
internal sealed class GroupDocument
{
    /// <summary>The Group resource object this document carries.</summary>
    public required GroupResourceObject Data { get; init; }
}
