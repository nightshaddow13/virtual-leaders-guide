using JsonApiDotNetCore.Controllers;
using JsonApiDotNetCore.Resources;
using JsonApiDotNetCore.Resources.Annotations;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// One <see cref="Data.Group"/> taking part in a <see cref="Data.RoundRobin"/> (CONTEXT.md's Group entry) - a join row
/// that carries its own <see cref="SortOrder"/>, so it is a resource in its own right (ADR-0050).
/// </summary>
/// <remarks>
/// <para>
/// Exposed at <c>/api/roundRobinGroups</c> (P7-10, #154) with <see cref="JsonApiEndpoints.Query"/>,
/// <see cref="JsonApiEndpoints.Post"/> and <see cref="JsonApiEndpoints.Delete"/>. There is no Patch: participating
/// Groups are ordered as added and never reordered. Scoped Admin/assigned-Director like <c>/api/roundRobins</c>, under
/// the same <see cref="Authorization.RoundRobinAccessPolicy"/> (ADR-0082); see
/// <see cref="RoundRobinGroupResourceDefinition"/>.
/// </para>
/// <para>
/// Like every Round-Robin-owned row it carries a denormalized <see cref="EventId"/> and no foreign key to
/// <see cref="Event"/> (ADR-0050, ADR-0072). Deleting the Group or the Round Robin deletes the row through the
/// database.
/// </para>
/// </remarks>
[Resource(PublicName = "roundRobinGroups", GenerateControllerEndpoints = JsonApiEndpoints.Query | JsonApiEndpoints.Post | JsonApiEndpoints.Delete)]
public class RoundRobinGroup : Identifiable<Guid>
{
    /// <summary>
    /// The <see cref="Data.Event.Id"/> this row belongs to, denormalized from its Round Robin's. Never accepted from
    /// the caller - <see cref="RoundRobinGroupResourceDefinition"/> derives it - and, like
    /// <see cref="RoundRobin.EventId"/>, has no foreign key or navigation.
    /// </summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowFilter | AttrCapabilities.AllowSort)]
    public required Guid EventId { get; set; }

    /// <summary>The Round Robin the Group takes part in. Set at creation and permanent.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate | AttrCapabilities.AllowFilter)]
    public required Guid RoundRobinId { get; set; }

    /// <summary>The Round Robin. Not <c>[HasOne]</c>, mirroring <see cref="RoundRobinStation.RoundRobin"/>.</summary>
    public RoundRobin? RoundRobin { get; set; }

    /// <summary>The Group that takes part. Set at creation and permanent.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate | AttrCapabilities.AllowFilter)]
    public required Guid GroupId { get; set; }

    /// <summary>The Group. Not <c>[HasOne]</c>.</summary>
    public Group? Group { get; set; }

    /// <summary>
    /// Where this Group sits among its Round Robin's participating Groups. Server-assigned as one more than the highest
    /// existing value, so a new one lands last even after a removal left a gap, and never renumbered.
    /// </summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowSort)]
    public int SortOrder { get; set; }

    /// <summary>Creates a new <see cref="RoundRobinGroup"/> from already-valid values - used by test seeding.</summary>
    /// <param name="eventId">The Event the Round Robin belongs to.</param>
    /// <param name="roundRobinId">The Round Robin the Group takes part in.</param>
    /// <param name="groupId">The Group.</param>
    /// <param name="sortOrder">Its position among the Round Robin's Groups.</param>
    /// <returns>The newly constructed, not-yet-persisted row.</returns>
    public static RoundRobinGroup Create(Guid eventId, Guid roundRobinId, Guid groupId, int sortOrder) => new()
    {
        Id = Guid.NewGuid(),
        EventId = eventId,
        RoundRobinId = roundRobinId,
        GroupId = groupId,
        SortOrder = sortOrder
    };
}
