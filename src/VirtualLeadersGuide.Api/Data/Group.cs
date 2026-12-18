using System.ComponentModel.DataAnnotations;
using JsonApiDotNetCore.Resources;
using JsonApiDotNetCore.Resources.Annotations;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// A named unit that rotates as one through a Round Robin (CONTEXT.md's Group entry), e.g. "Den 1". Belongs to
/// exactly one <see cref="Event"/> and is shared by every Round Robin on it.
/// </summary>
/// <remarks>
/// Exposed at <c>/api/groups</c> (P7-2, #146), scoped Admin/assigned-Director - see
/// <see cref="GroupResourceDefinition"/> for the enforcement and ADR-0082 for why a Director may write.
/// </remarks>
[Resource]
public class Group : Identifiable<Guid>
{
    /// <summary>The most characters a <see cref="Name"/> may hold.</summary>
    /// <remarks>Short on purpose: a Name labels one row of a rotation grid, including on a phone.</remarks>
    public const int NameMaxLength = 50;

    /// <summary>The <see cref="Data.Event.Id"/> this Group belongs to. Set at creation and permanent - no <see cref="AttrCapabilities.AllowChange"/>.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate
        | AttrCapabilities.AllowFilter | AttrCapabilities.AllowSort)]
    public required Guid EventId { get; set; }

    /// <summary>The Event this Group belongs to. Not <c>[HasOne]</c>, for the reason <see cref="Activity.Event"/> gives.</summary>
    public Event? Event { get; set; }

    /// <summary>This Group's display name, unique within its Event ignoring case.</summary>
    /// <remarks>
    /// The setter trims on assignment, matching <see cref="Activity.Name"/>. The <see cref="MaxLengthAttribute"/>
    /// is what makes an over-length Name a 422 from JsonApiDotNetCore's model validation instead of a 500 from
    /// the database column.
    /// </remarks>
    [Attr]
    [MaxLength(NameMaxLength)]
    public required string Name { get; set => field = value.Trim(); }

    /// <summary>This Group's position among its Event's Groups. Assigned by the server on create.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowSort)]
    public int SortOrder { get; set; }

    /// <summary>Creates a new <see cref="Group"/> for <paramref name="eventId"/>.</summary>
    /// <param name="eventId">The <see cref="Data.Event"/> this Group belongs to.</param>
    /// <param name="name">This Group's display name.</param>
    /// <param name="sortOrder">This Group's position among its Event's Groups.</param>
    /// <returns>The newly constructed, not-yet-persisted <see cref="Group"/>.</returns>
    public static Group Create(Guid eventId, string name, int sortOrder) => new()
    {
        Id = Guid.NewGuid(),
        EventId = eventId,
        Name = name,
        SortOrder = sortOrder
    };
}
