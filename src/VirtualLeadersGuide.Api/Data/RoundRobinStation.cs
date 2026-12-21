using JsonApiDotNetCore.Controllers;
using JsonApiDotNetCore.Resources;
using JsonApiDotNetCore.Resources.Annotations;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// One <see cref="Data.Section"/> taking part in a <see cref="Data.RoundRobin"/> as a Station (CONTEXT.md's Station
/// entry; ADR-0061) - a join row that carries its own <see cref="SortOrder"/>, so it is a resource in its own
/// right (ADR-0050).
/// </summary>
/// <remarks>
/// <para>
/// Exposed at <c>/api/roundRobinStations</c> (P7-9, #153) with <see cref="JsonApiEndpoints.Query"/>,
/// <see cref="JsonApiEndpoints.Post"/> and <see cref="JsonApiEndpoints.Delete"/>. There is no Patch: Stations are
/// ordered as added and never reordered. Scoped Admin/assigned-Director like <c>/api/roundRobins</c>, under the
/// same <see cref="Authorization.RoundRobinAccessPolicy"/> (ADR-0082); see
/// <see cref="RoundRobinStationResourceDefinition"/>.
/// </para>
/// <para>
/// Like every Tier-referencing row it carries a denormalized <see cref="EventId"/> and no foreign key to
/// <see cref="Event"/> (ADR-0050, ADR-0072). Deleting the Section or the Round Robin deletes the row through the
/// database (ADR-0064's amendment).
/// </para>
/// </remarks>
[Resource(PublicName = "roundRobinStations", GenerateControllerEndpoints = JsonApiEndpoints.Query | JsonApiEndpoints.Post | JsonApiEndpoints.Delete)]
public class RoundRobinStation : Identifiable<Guid>
{
    /// <summary>
    /// The <see cref="Data.Event.Id"/> this Station belongs to, denormalized from its Round Robin's. Never accepted
    /// from the caller - <see cref="RoundRobinStationResourceDefinition"/> derives it - and, like
    /// <see cref="RoundRobin.EventId"/>, has no foreign key or navigation.
    /// </summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowFilter | AttrCapabilities.AllowSort)]
    public required Guid EventId { get; set; }

    /// <summary>The Round Robin this Station takes part in. Set at creation and permanent.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate | AttrCapabilities.AllowFilter)]
    public required Guid RoundRobinId { get; set; }

    /// <summary>The Round Robin. Not <c>[HasOne]</c>, mirroring <see cref="InfoPagePlacement.InfoPage"/>.</summary>
    public RoundRobin? RoundRobin { get; set; }

    /// <summary>The Section that is the Station. Set at creation and permanent.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate | AttrCapabilities.AllowFilter)]
    public required Guid SectionId { get; set; }

    /// <summary>The Section. Not <c>[HasOne]</c>.</summary>
    public Section? Section { get; set; }

    /// <summary>
    /// Where this Station sits among its Round Robin's Stations. Server-assigned as one more than the highest
    /// existing value, so a new Station lands last even after a removal left a gap, and never renumbered, so a
    /// removal changes no other Station's value (and so none's colour).
    /// </summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowSort)]
    public int SortOrder { get; set; }

    /// <summary>Creates a new <see cref="RoundRobinStation"/> from already-valid values - used by test seeding.</summary>
    /// <param name="eventId">The Event this Station belongs to.</param>
    /// <param name="roundRobinId">The Round Robin it takes part in.</param>
    /// <param name="sectionId">The Section that is the Station.</param>
    /// <param name="sortOrder">Its position among the Round Robin's Stations.</param>
    /// <returns>The newly constructed, not-yet-persisted Station.</returns>
    public static RoundRobinStation Create(Guid eventId, Guid roundRobinId, Guid sectionId, int sortOrder) => new()
    {
        Id = Guid.NewGuid(),
        EventId = eventId,
        RoundRobinId = roundRobinId,
        SectionId = sectionId,
        SortOrder = sortOrder
    };
}
