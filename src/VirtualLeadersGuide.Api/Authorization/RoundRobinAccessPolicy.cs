using System.Security.Claims;

namespace VirtualLeadersGuide.Api.Authorization;

/// <summary>
/// What one request's signed-in caller may do to <c>RoundRobin</c> rows - the enforcement rules
/// <c>RoundRobinResourceDefinition</c> applies to <c>/api/roundRobins</c> (ADR-0082).
/// </summary>
/// <remarks>
/// Delegates every check to <see cref="EventAccessPolicy"/> rather than re-parsing role claims, for the reason
/// <see cref="InfoPageAccessPolicy"/> gives: a Round Robin is visible and writable exactly when its Event is
/// visible, so expressing that as delegation makes the two structurally unable to drift apart. A separate type
/// because <see cref="EventAccessPolicy"/>'s write checks encode Event-<em>details</em> semantics (Admin-only,
/// ADR-0031) that are deliberately wrong here.
/// </remarks>
public sealed class RoundRobinAccessPolicy
{
    private readonly EventAccessPolicy _eventPolicy;

    /// <summary>Builds the policy for <paramref name="user"/>'s role claims.</summary>
    /// <param name="user">The authenticated caller, as populated from the internal JWT (ADR-0007).</param>
    public RoundRobinAccessPolicy(ClaimsPrincipal user) => _eventPolicy = new EventAccessPolicy(user);

    /// <summary>Whether this caller may read every Round Robin, not just ones on an assigned Event.</summary>
    public bool IsAdmin => _eventPolicy.IsAdmin;

    /// <summary>The Event ids a Director claim assigns this caller to - empty for an Admin or a bare User.</summary>
    public IReadOnlySet<Guid> AssignedEventIds => _eventPolicy.AssignedEventIds;

    /// <summary>Whether this caller may read a Round Robin on the Event identified by <paramref name="eventId"/>.</summary>
    public bool CanRead(Guid eventId) => _eventPolicy.CanRead(eventId);

    /// <summary>
    /// Whether this caller may create, update, or delete a Round Robin on the Event identified by
    /// <paramref name="eventId"/>.
    /// </summary>
    /// <remarks>Deliberately <see cref="EventAccessPolicy.CanRead"/>, not <c>CanUpdate</c> - see ADR-0082.</remarks>
    public bool CanWrite(Guid eventId) => _eventPolicy.CanRead(eventId);
}
