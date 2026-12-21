namespace VirtualLeadersGuide.Api.Authorization;

/// <summary>
/// The read-side questions a resource definition asks of a per-resource access policy to scope a read to the caller's
/// Events - what <c>JsonApiResourceDefinitionHelpers.ScopeReadsToAssignedEvents</c> needs, so the policies that all
/// delegate to <see cref="EventAccessPolicy"/> need not each be re-asked in a hand-copied <c>OnApplyFilter</c>.
/// </summary>
public interface IEventReadPolicy
{
    /// <summary>Whether this caller may read every row, not just ones on an assigned Event.</summary>
    bool IsAdmin { get; }

    /// <summary>The Event ids a Director claim assigns this caller to - empty for an Admin or a bare User.</summary>
    IReadOnlySet<Guid> AssignedEventIds { get; }

    /// <summary>Whether this caller may read a row on the Event identified by <paramref name="eventId"/>.</summary>
    /// <param name="eventId">The row's Event.</param>
    bool CanRead(Guid eventId);
}
