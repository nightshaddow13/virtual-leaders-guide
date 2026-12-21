using System.Collections.Immutable;
using System.Net;
using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Errors;
using JsonApiDotNetCore.Middleware;
using JsonApiDotNetCore.Queries.Expressions;
using JsonApiDotNetCore.Resources.Annotations;
using JsonApiDotNetCore.Serialization.Objects;
using VirtualLeadersGuide.Api.Authorization;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// Small pieces of <c>JsonApiResourceDefinition</c> plumbing shared across this Api's resource definitions -
/// <see cref="EventResourceDefinition"/>, <see cref="InfoPageResourceDefinition"/>, and (for
/// <see cref="ForbiddenException"/> only) <see cref="UserRoleResourceDefinition"/>.
/// </summary>
/// <remarks>
/// Each resource definition still owns its own <c>CurrentPolicy()</c> one-liner rather than sharing it here -
/// the policy type differs per resource (<see cref="Authorization.EventAccessPolicy"/>,
/// <see cref="Authorization.InfoPageAccessPolicy"/>, <see cref="Authorization.RoleGrantAccessPolicy"/>), and a
/// generic parameter to share three lines with no other shared behavior isn't worth the indirection.
/// <see cref="ScopeReadsToAssignedEvents{TPolicy}"/> is the exception that earns one: about thirty lines of identical
/// read scoping, for the policies that implement <see cref="IEventReadPolicy"/>. Only the definitions that have
/// moved onto it (<see cref="RoundRobinResourceDefinition"/>, <see cref="RoundRobinStationResourceDefinition"/> and
/// <see cref="ActivityResourceDefinition"/>) use it; the others still carry their own copy.
/// </remarks>
internal static class JsonApiResourceDefinitionHelpers
{
    /// <remarks>
    /// The <c>EventId</c>-equals-<see cref="Guid.Empty"/> sentinel a resource definition uses to mean "no Event to
    /// check against" - safe because <see cref="Event.Create"/> always assigns a fresh <see cref="Guid.NewGuid"/>
    /// and a resource's <c>EventId</c> is a real foreign key, so no real row can ever resolve to this value. It's
    /// also what a nonexistent row's id resolves to, which is why a non-Admin probing one gets 403 rather than a
    /// distinguishing 404 (ADR-0031's posture).
    /// </remarks>
    public static readonly Guid NoEventSentinel = Guid.Empty;

    /// <summary>ANDs <paramref name="right"/> onto <paramref name="left"/>, or returns <paramref name="right"/> alone when there's nothing yet to AND it with.</summary>
    public static FilterExpression? And(FilterExpression? left, FilterExpression right) =>
        left is null ? right : new LogicalExpression(LogicalOperator.And, left, right);

    /// <summary>Resolves the current request's <see cref="IJsonApiRequest"/> - for a resource definition's <c>OnApplyFilter</c>.</summary>
    /// <param name="httpContextAccessor">The calling resource definition's own accessor.</param>
    /// <param name="requiringTypeName">The calling resource definition's type name, named in the exception thrown when there's no active request.</param>
    public static IJsonApiRequest GetRequest(IHttpContextAccessor httpContextAccessor, string requiringTypeName) =>
        httpContextAccessor.HttpContext?.RequestServices.GetRequiredService<IJsonApiRequest>()
            ?? throw new InvalidOperationException($"{requiringTypeName} requires an active HttpContext.");

    /// <summary>A 403 <see cref="JsonApiException"/> carrying <paramref name="title"/>.</summary>
    public static JsonApiException ForbiddenException(string title) =>
        new(new ErrorObject(HttpStatusCode.Forbidden) { Title = title });

    /// <summary>
    /// A resource definition's <c>OnApplyFilter</c>: an Admin reads everything, a single-resource read outside the
    /// caller's Events is a 403, and a collection read is narrowed to the caller's assigned Events.
    /// </summary>
    /// <typeparam name="TPolicy">The resource's access policy.</typeparam>
    /// <param name="existingFilter">The filter JsonApiDotNetCore built from the request.</param>
    /// <param name="policy">The current caller's policy.</param>
    /// <param name="httpContextAccessor">The calling resource definition's own accessor.</param>
    /// <param name="requiringTypeName">The calling resource definition's type name, named in the exception thrown when there's no active request.</param>
    /// <param name="resourceType">The resource being read (<c>ResourceType</c> on the definition).</param>
    /// <param name="eventIdPropertyName">The resource's <c>EventId</c> property name.</param>
    /// <param name="storedEventId">Looks up the Event a stored row belongs to, resolving a missing row to <see cref="NoEventSentinel"/>.</param>
    /// <param name="forbidden">Builds the 403 for this resource.</param>
    /// <returns>The filter to apply.</returns>
    public static FilterExpression? ScopeReadsToAssignedEvents<TPolicy>(
        FilterExpression? existingFilter, TPolicy policy, IHttpContextAccessor httpContextAccessor, string requiringTypeName,
        ResourceType resourceType, string eventIdPropertyName, Func<Guid, Guid> storedEventId, Func<JsonApiException> forbidden)
        where TPolicy : IEventReadPolicy
    {
        if (policy.IsAdmin)
        {
            return existingFilter;
        }

        IJsonApiRequest request = GetRequest(httpContextAccessor, requiringTypeName);
        if (request.PrimaryId is not null)
        {
            if (!policy.CanRead(storedEventId(Guid.Parse(request.PrimaryId))))
            {
                throw forbidden();
            }

            return existingFilter;
        }

        AttrAttribute eventIdAttribute = resourceType.GetAttributeByPropertyName(eventIdPropertyName);
        IImmutableSet<LiteralConstantExpression> constants = policy.AssignedEventIds.Count == 0
            ? ImmutableHashSet.Create(new LiteralConstantExpression(NoEventSentinel))
            : policy.AssignedEventIds
                .Select(eventId => new LiteralConstantExpression(eventId))
                .ToImmutableHashSet();

        return And(existingFilter, new AnyExpression(new ResourceFieldChainExpression(eventIdAttribute), constants));
    }
}
