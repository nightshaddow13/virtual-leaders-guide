using JsonApiDotNetCore.Controllers;
using JsonApiDotNetCore.Resources;
using JsonApiDotNetCore.Resources.Annotations;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// A named pause after one Session of a <see cref="Data.RoundRobin"/>, taken by every Group at once (CONTEXT.md's
/// Break entry; ADR-0085). It replaces the changeover at its gap and is computed into the Session times - it is not a
/// Session and holds no Stops.
/// </summary>
/// <remarks>
/// <para>
/// Exposed at <c>/api/roundRobinBreaks</c> (P7-18, #247) with <see cref="JsonApiEndpoints.Query"/> and
/// <see cref="JsonApiEndpoints.Post"/>; P7-19 (#248) adds Patch and Delete. Scoped Admin/assigned-Director like
/// <c>/api/roundRobinStations</c>, under the same <see cref="Authorization.RoundRobinAccessPolicy"/> (ADR-0082); see
/// <see cref="RoundRobinBreakResourceDefinition"/>.
/// </para>
/// <para>
/// Like every Tier-referencing row it carries a denormalized <see cref="EventId"/> and no foreign key to
/// <see cref="Event"/> (ADR-0050, ADR-0072). Deleting the Round Robin deletes the row through the database.
/// </para>
/// </remarks>
[Resource(PublicName = "roundRobinBreaks", GenerateControllerEndpoints = JsonApiEndpoints.Query | JsonApiEndpoints.Post)]
public class RoundRobinBreak : Identifiable<Guid>
{
    /// <summary>The shortest a Break may last, in minutes.</summary>
    public const int MinMinutes = 5;

    /// <summary>The longest a Break may last, in minutes.</summary>
    public const int MaxMinutes = 120;

    /// <summary>The longest <see cref="Label"/> may be.</summary>
    public const int MaxLabelLength = 40;

    /// <summary>What a Break with no <see cref="Label"/> is called.</summary>
    public const string DefaultLabel = "Break";

    /// <summary>
    /// The <see cref="Data.Event.Id"/> this Break belongs to, denormalized from its Round Robin's. Never accepted from
    /// the caller - <see cref="RoundRobinBreakResourceDefinition"/> derives it - and has no foreign key or navigation.
    /// </summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowFilter | AttrCapabilities.AllowSort)]
    public required Guid EventId { get; set; }

    /// <summary>The Round Robin this Break belongs to. Set at creation and permanent.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate | AttrCapabilities.AllowFilter)]
    public required Guid RoundRobinId { get; set; }

    /// <summary>The Round Robin. Not <c>[HasOne]</c>, mirroring <see cref="RoundRobinStation.RoundRobin"/>.</summary>
    public RoundRobin? RoundRobin { get; set; }

    /// <summary>The Session this Break follows, 1 to the Round Robin's <c>SessionCount - 1</c>.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate | AttrCapabilities.AllowFilter | AttrCapabilities.AllowSort)]
    public int AfterSession { get; set; }

    /// <summary>How long the Break lasts, in minutes - the whole gap, in place of the changeover.</summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate)]
    public int Minutes { get; set; }

    /// <summary>What the Break is called, or <see langword="null"/> to read <see cref="DefaultLabel"/>.</summary>
    /// <remarks>The setter trims, and a blank value becomes <see langword="null"/>; <c>CK_RoundRobinBreaks_Label_NotEmpty</c> is the backstop.</remarks>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate)]
    public string? Label { get; set => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); }

    /// <summary>Creates a new <see cref="RoundRobinBreak"/> from already-valid values - used by test seeding.</summary>
    /// <param name="eventId">The Event this Break belongs to.</param>
    /// <param name="roundRobinId">The Round Robin it belongs to.</param>
    /// <param name="afterSession">The Session it follows.</param>
    /// <param name="minutes">How long it lasts.</param>
    /// <param name="label">Its name, or <see langword="null"/>.</param>
    /// <returns>The newly constructed, not-yet-persisted Break.</returns>
    public static RoundRobinBreak Create(Guid eventId, Guid roundRobinId, int afterSession, int minutes, string? label = null) => new()
    {
        Id = Guid.NewGuid(),
        EventId = eventId,
        RoundRobinId = roundRobinId,
        AfterSession = afterSession,
        Minutes = minutes,
        Label = label
    };
}
