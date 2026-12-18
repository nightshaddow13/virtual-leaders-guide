using System.Security.Claims;

namespace VirtualLeadersGuide.Api.Authorization;

/// <summary>
/// What one request's signed-in caller may do to <c>Group</c> rows - the rules <c>GroupResourceDefinition</c>
/// applies to <c>/api/groups</c>.
/// </summary>
/// <remarks>
/// Delegates to <see cref="EventAccessPolicy"/>, the same shape as <see cref="ActivityAccessPolicy"/>: a Group is
/// Event content, so it is visible and writable exactly when its Event is visible (ADR-0082).
/// </remarks>
public sealed class GroupAccessPolicy
{
    private readonly EventAccessPolicy _eventPolicy;

    /// <summary>Builds the policy for <paramref name="user"/>'s role claims.</summary>
    /// <param name="user">The authenticated caller, as populated from the internal JWT (ADR-0007).</param>
    public GroupAccessPolicy(ClaimsPrincipal user) => _eventPolicy = new EventAccessPolicy(user);

    /// <summary>Whether this caller may read every Group, not just ones on an assigned Event.</summary>
    public bool IsAdmin => _eventPolicy.IsAdmin;

    /// <summary>The Event ids a Director claim assigns this caller to - empty for an Admin or a bare User.</summary>
    public IReadOnlySet<Guid> AssignedEventIds => _eventPolicy.AssignedEventIds;

    /// <summary>Whether this caller may read a Group on the Event identified by <paramref name="eventId"/>.</summary>
    public bool CanRead(Guid eventId) => _eventPolicy.CanRead(eventId);

    /// <summary>Whether this caller may create, update, or delete a Group on the Event identified by <paramref name="eventId"/>.</summary>
    /// <remarks>Deliberately <see cref="EventAccessPolicy.CanRead"/>, not <see cref="EventAccessPolicy.CanUpdate"/> (ADR-0082).</remarks>
    public bool CanWrite(Guid eventId) => _eventPolicy.CanRead(eventId);
}
