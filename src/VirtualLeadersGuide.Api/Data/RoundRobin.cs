using JsonApiDotNetCore.Controllers;
using JsonApiDotNetCore.Resources;
using JsonApiDotNetCore.Resources.Annotations;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// A timed rotation plan owned by exactly one <see cref="Data.Tab"/> or <see cref="Data.SubTab"/> (CONTEXT.md's
/// Round Robin entry, #144). Holds only its timing: every Session's clock time is computed from
/// <see cref="StartsAt"/>, <see cref="SessionMinutes"/>, <see cref="ChangeoverMinutes"/> and
/// <see cref="SessionCount"/> (ADR-0062). Its Stations are <see cref="RoundRobinStation"/> rows (P7-9, #153) and its participating Groups are <see cref="RoundRobinGroup"/> rows (P7-10, #154).
/// </summary>
/// <remarks>
/// <para>
/// Exposed at <c>/api/roundRobins</c> with <see cref="JsonApiEndpoints.Query"/> and
/// <see cref="JsonApiEndpoints.Post"/> (P7-6, #150) and <see cref="JsonApiEndpoints.Patch"/> (P7-7, #151) - P7-8
/// (#152) adds Delete. Scoped
/// Admin/assigned-Director like <c>/api/infoPagePlacements</c> (ADR-0082); see
/// <see cref="RoundRobinResourceDefinition"/>.
/// </para>
/// <para>
/// At most one per screen - the exact (<see cref="TabId"/>, <see cref="SubTabId"/>) pair - and it keeps that
/// Tab or Sub Tab alive when nothing else does (ADR-0083). Like every Tier-referencing row it carries a
/// denormalized <see cref="EventId"/> and no foreign key to <see cref="Event"/> (ADR-0050, ADR-0072).
/// </para>
/// </remarks>
[Resource(PublicName = "roundRobins", GenerateControllerEndpoints = JsonApiEndpoints.Query | JsonApiEndpoints.Post | JsonApiEndpoints.Patch)]
public class RoundRobin : Identifiable<Guid>
{
    /// <summary>The fewest Sessions a Round Robin may have.</summary>
    public const int MinSessionCount = 1;

    /// <summary>The most Sessions a Round Robin may have - the grid fits this many columns without scrolling.</summary>
    public const int MaxSessionCount = 6;

    /// <summary>The shortest a Session may last, in minutes.</summary>
    public const int MinSessionMinutes = 5;

    /// <summary>The longest a Session may last, in minutes.</summary>
    public const int MaxSessionMinutes = 240;

    /// <summary>The shortest changeover between Sessions, in minutes. Zero means back to back.</summary>
    public const int MinChangeoverMinutes = 0;

    /// <summary>The longest changeover between Sessions, in minutes.</summary>
    public const int MaxChangeoverMinutes = 60;

    /// <summary>The longest <see cref="Name"/> may be.</summary>
    public const int MaxNameLength = 200;

    /// <summary>
    /// The <see cref="Data.Event.Id"/> this Round Robin belongs to, denormalized from its Tab's. Never accepted
    /// from the caller - <see cref="RoundRobinResourceDefinition"/> derives it - and, like
    /// <see cref="ActivityPlacement.EventId"/>, has no foreign key or navigation.
    /// </summary>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowFilter | AttrCapabilities.AllowSort)]
    public required Guid EventId { get; set; }

    /// <summary>The Tab this Round Robin renders under, or the Tab of <see cref="SubTabId"/> when that is set.</summary>
    /// <remarks>Create-only: without <see cref="AttrCapabilities.AllowChange"/> a PATCH naming it is refused, since a Round Robin never moves screens (P7-7, #151).</remarks>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate | AttrCapabilities.AllowFilter)]
    public Guid? TabId { get; set; }

    /// <summary>The Tab. Not <c>[HasOne]</c>, mirroring <see cref="InfoPagePlacement.Tab"/>.</summary>
    public Tab? Tab { get; set; }

    /// <summary>The Sub Tab this Round Robin renders under, or <see langword="null"/> when it owns the bare Tab's screen.</summary>
    /// <remarks>Create-only, like <see cref="TabId"/>.</remarks>
    [Attr(Capabilities = AttrCapabilities.AllowView | AttrCapabilities.AllowCreate | AttrCapabilities.AllowFilter)]
    public Guid? SubTabId { get; set; }

    /// <summary>The Sub Tab. Not <c>[HasOne]</c>.</summary>
    public SubTab? SubTab { get; set; }

    /// <summary>The grid's heading, or <see langword="null"/> to read "Rotation".</summary>
    /// <remarks>The setter trims, and a blank value becomes <see langword="null"/>; <c>CK_RoundRobins_Name_NotEmpty</c> is the backstop.</remarks>
    [Attr]
    public string? Name { get; set => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); }

    /// <summary>When Session 1 starts (UTC, ADR-0043). Every later Session is computed from it (ADR-0062).</summary>
    [Attr]
    public DateTimeOffset StartsAt { get; set => field = value.ToUniversalTime(); }

    /// <summary>How long each Session lasts, in minutes.</summary>
    [Attr]
    public int SessionMinutes { get; set; }

    /// <summary>The gap between one Session ending and the next starting, in minutes.</summary>
    [Attr]
    public int ChangeoverMinutes { get; set; }

    /// <summary>How many Sessions the rotation runs, <see cref="MinSessionCount"/> to <see cref="MaxSessionCount"/>.</summary>
    [Attr]
    public int SessionCount { get; set; }

    /// <summary>When the last Session ends - the instant that must fit inside the Event's dates.</summary>
    /// <param name="breaks">This Round Robin's Breaks, each replacing the changeover at its gap (ADR-0085).</param>
    /// <returns>The end of the last Session.</returns>
    public DateTimeOffset EndsAt(IEnumerable<RoundRobinBreak> breaks) =>
        RoundRobinSchedule.EndsAt(StartsAt, SessionMinutes, ChangeoverMinutes, SessionCount, breaks);

    /// <summary>Creates a new <see cref="RoundRobin"/> from already-valid values - used by test seeding.</summary>
    /// <param name="eventId">The Event this Round Robin belongs to.</param>
    /// <param name="tabId">The owning Tab.</param>
    /// <param name="subTabId">The owning Sub Tab, if any.</param>
    /// <param name="startsAt">When Session 1 starts.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <param name="name">The heading, or <see langword="null"/>.</param>
    /// <returns>The newly constructed, not-yet-persisted Round Robin.</returns>
    public static RoundRobin Create(
        Guid eventId, Guid tabId, Guid? subTabId, DateTimeOffset startsAt, int sessionMinutes, int changeoverMinutes,
        int sessionCount, string? name = null) => new()
    {
        Id = Guid.NewGuid(),
        EventId = eventId,
        TabId = tabId,
        SubTabId = subTabId,
        Name = name,
        StartsAt = startsAt,
        SessionMinutes = sessionMinutes,
        ChangeoverMinutes = changeoverMinutes,
        SessionCount = sessionCount
    };
}
