using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Errors;
using JsonApiDotNetCore.Middleware;
using JsonApiDotNetCore.Queries.Expressions;
using JsonApiDotNetCore.Resources;
using Microsoft.EntityFrameworkCore;
using VirtualLeadersGuide.Api.Authorization;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// Enforces Admin/Director scoping on <c>/api/roundRobinGroups</c> (P7-10, #154; ADR-0082) and validates a new row:
/// that its Group belongs to the Round Robin's own Event and isn't already taking part in it.
/// </summary>
/// <remarks>
/// <para>
/// Scoping mirrors <see cref="RoundRobinStationResourceDefinition"/>, and uses the same
/// <see cref="RoundRobinAccessPolicy"/>: a participating Group is part of its Round Robin's content, so its rule is the
/// Round Robin's (ADR-0082's amendment). A collection read is narrowed to the caller's assigned Events, a
/// single-resource read outside them is a 403, and a write is authorized against the Event of the Round Robin the
/// caller names - never an Event id the caller supplies, since <see cref="RoundRobinGroup.EventId"/> accepts none.
/// </para>
/// <para>
/// A Group is eligible when it belongs to the Round Robin's own Event: a Group is shared by every Round Robin on its
/// Event (CONTEXT.md). Create and <see cref="WriteOperationKind.DeleteResource"/> exist; there is no update.
/// </para>
/// </remarks>
public sealed class RoundRobinGroupResourceDefinition : JsonApiResourceDefinition<RoundRobinGroup, Guid>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly VirtualLeadersGuideDbContext _dbContext;

    /// <summary>Constructs the definition with the services it needs to authorize and validate writes.</summary>
    /// <param name="resourceGraph">Passed through to <see cref="JsonApiResourceDefinition{TResource,TId}"/>.</param>
    /// <param name="httpContextAccessor">Resolves the current request's user.</param>
    /// <param name="dbContext">Backs every lookup below.</param>
    public RoundRobinGroupResourceDefinition(
        IResourceGraph resourceGraph, IHttpContextAccessor httpContextAccessor, VirtualLeadersGuideDbContext dbContext)
        : base(resourceGraph)
    {
        _httpContextAccessor = httpContextAccessor;
        _dbContext = dbContext;
    }

    /// <inheritdoc/>
    public override FilterExpression? OnApplyFilter(FilterExpression? existingFilter) =>
        JsonApiResourceDefinitionHelpers.ScopeReadsToAssignedEvents(
            existingFilter, CurrentPolicy(), _httpContextAccessor, nameof(RoundRobinGroupResourceDefinition), ResourceType,
            nameof(RoundRobinGroup.EventId), StoredEventId, ForbiddenException);

    /// <remarks>A missing row resolves to <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>, failing every non-Admin's read.</remarks>
    private Guid StoredEventId(Guid id) =>
        _dbContext.RoundRobinGroups.AsNoTracking()
            .Where(row => row.Id == id)
            .Select(row => row.EventId)
            .FirstOrDefault();

    /// <inheritdoc/>
    public override async Task OnWritingAsync(
        RoundRobinGroup resource, WriteOperationKind writeOperation, CancellationToken cancellationToken)
    {
        if (writeOperation == WriteOperationKind.CreateResource)
        {
            await CreateAsync(resource, cancellationToken);
        }
        else if (writeOperation == WriteOperationKind.DeleteResource)
        {
            await DeleteAsync(resource, cancellationToken);
        }

        await base.OnWritingAsync(resource, writeOperation, cancellationToken);
    }

    /// <remarks>
    /// <paramref name="resource"/> is JsonApiDotNetCore's id-only placeholder here, so the Event is read from the
    /// stored row. A missing row resolves to <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>: a non-Admin gets 403 and learns nothing,
    /// an Admin falls through to JsonApiDotNetCore's own 404.
    /// </remarks>
    private async Task DeleteAsync(RoundRobinGroup resource, CancellationToken cancellationToken)
    {
        Guid eventId = await _dbContext.RoundRobinGroups.AsNoTracking()
            .Where(row => row.Id == resource.Id)
            .Select(row => row.EventId)
            .FirstOrDefaultAsync(cancellationToken);
        Authorize(eventId);
    }

    /// <remarks>
    /// The Event comes from the Round Robin the caller names. A missing one resolves to
    /// <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>: a non-Admin gets 403 and learns nothing, an Admin gets the 422. The Group
    /// check then runs before the duplicate check, so a Group that can't take part here is never reported as one that
    /// already does.
    /// </remarks>
    private async Task CreateAsync(RoundRobinGroup resource, CancellationToken cancellationToken)
    {
        Guid? eventId = await _dbContext.RoundRobins.AsNoTracking()
            .Where(r => r.Id == resource.RoundRobinId)
            .Select(r => (Guid?)r.EventId)
            .FirstOrDefaultAsync(cancellationToken);
        Authorize(eventId ?? JsonApiResourceDefinitionHelpers.NoEventSentinel);

        if (eventId is not { } roundRobinEventId)
        {
            throw PlacementErrors.Unprocessable(
                "Unknown Round Robin.", "A Group needs the Round Robin it takes part in.", "/data/attributes/roundRobinId");
        }

        await ValidateGroupIsOnEventAsync(resource.GroupId, roundRobinEventId, cancellationToken);
        await ValidateNotAlreadyTakingPartAsync(resource, cancellationToken);

        resource.EventId = roundRobinEventId;
        resource.SortOrder = await NextSortOrderAsync(resource.RoundRobinId, cancellationToken);
    }

    private async Task ValidateGroupIsOnEventAsync(Guid groupId, Guid eventId, CancellationToken cancellationToken)
    {
        bool onEvent = await _dbContext.Groups.AsNoTracking()
            .AnyAsync(group => group.Id == groupId && group.EventId == eventId, cancellationToken);
        if (!onEvent)
        {
            throw PlacementErrors.Unprocessable(
                "Not a Group on this Event.",
                "Only Groups on the Round Robin's own Event can take part in it.",
                "/data/attributes/groupId");
        }
    }

    private async Task ValidateNotAlreadyTakingPartAsync(RoundRobinGroup resource, CancellationToken cancellationToken)
    {
        if (await _dbContext.RoundRobinGroups.AsNoTracking()
                .AnyAsync(
                    row => row.RoundRobinId == resource.RoundRobinId && row.GroupId == resource.GroupId,
                    cancellationToken))
        {
            throw PlacementErrors.Conflict(PlacementErrors.RoundRobinGroupDuplicate, "This Group already takes part in this Round Robin.");
        }
    }

    /// <remarks>
    /// One more than the highest, not the row count, so a new Group lands last even after a removal left a gap
    /// (ADR-0079). Two concurrent adds can read the same highest; the unique <c>(RoundRobinId, SortOrder)</c> index
    /// rejects the second and <see cref="RoundRobinGroupRepository"/> answers it with a 409.
    /// </remarks>
    private async Task<int> NextSortOrderAsync(Guid roundRobinId, CancellationToken cancellationToken)
    {
        int? highest = await _dbContext.RoundRobinGroups.AsNoTracking()
            .Where(row => row.RoundRobinId == roundRobinId)
            .MaxAsync(row => (int?)row.SortOrder, cancellationToken);
        return highest + 1 ?? 0;
    }

    private void Authorize(Guid eventId)
    {
        if (!CurrentPolicy().CanWrite(eventId))
        {
            throw ForbiddenException();
        }
    }

    private RoundRobinAccessPolicy CurrentPolicy() =>
        new(_httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException(
            "RoundRobinGroupResourceDefinition requires an active HttpContext."));

    private static JsonApiException ForbiddenException() =>
        JsonApiResourceDefinitionHelpers.ForbiddenException("You do not have permission to access this Round Robin's Groups.");
}
