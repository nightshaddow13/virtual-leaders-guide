using System.Collections.Immutable;
using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Errors;
using JsonApiDotNetCore.Middleware;
using JsonApiDotNetCore.Queries.Expressions;
using JsonApiDotNetCore.Resources;
using JsonApiDotNetCore.Resources.Annotations;
using Microsoft.EntityFrameworkCore;
using VirtualLeadersGuide.Api.Authorization;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// Enforces Admin/Director scoping on <c>/api/roundRobinStations</c> (P7-9, #153; ADR-0082) and validates a new
/// Station: that its Section belongs to the Round Robin's own screen and isn't already a Station of it.
/// </summary>
/// <remarks>
/// <para>
/// Scoping mirrors <see cref="RoundRobinResourceDefinition"/>, and uses the same <see cref="RoundRobinAccessPolicy"/>:
/// a Station is part of its Round Robin's content, so its rule is the Round Robin's (ADR-0082's amendment). A
/// collection read is narrowed to the caller's assigned Events, a single-resource read outside them is a 403, and a
/// write is authorized against the Event of the Round Robin the caller names - never an Event id the caller
/// supplies, since <see cref="RoundRobinStation.EventId"/> accepts none.
/// </para>
/// <para>
/// A Section is eligible when it is scoped to the Round Robin's exact screen (ADR-0061, ADR-0046): a Round Robin on
/// a bare Tab takes that Tab's own Sections, one on a Sub Tab takes that Sub Tab's. Create and
/// <see cref="WriteOperationKind.DeleteResource"/> exist; there is no update.
/// </para>
/// </remarks>
public sealed class RoundRobinStationResourceDefinition : JsonApiResourceDefinition<RoundRobinStation, Guid>
{
    /// <remarks>See <see cref="ActivityResourceDefinition.NoEventSentinel"/> for why this sentinel is safe.</remarks>
    private static readonly Guid NoEventSentinel = Guid.Empty;

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly VirtualLeadersGuideDbContext _dbContext;

    /// <summary>Constructs the definition with the services it needs to authorize and validate writes.</summary>
    /// <param name="resourceGraph">Passed through to <see cref="JsonApiResourceDefinition{TResource,TId}"/>.</param>
    /// <param name="httpContextAccessor">Resolves the current request's user.</param>
    /// <param name="dbContext">Backs every lookup below.</param>
    public RoundRobinStationResourceDefinition(
        IResourceGraph resourceGraph, IHttpContextAccessor httpContextAccessor, VirtualLeadersGuideDbContext dbContext)
        : base(resourceGraph)
    {
        _httpContextAccessor = httpContextAccessor;
        _dbContext = dbContext;
    }

    /// <inheritdoc/>
    public override FilterExpression? OnApplyFilter(FilterExpression? existingFilter)
    {
        var policy = CurrentPolicy();
        if (policy.IsAdmin)
        {
            return existingFilter;
        }

        IJsonApiRequest request = JsonApiResourceDefinitionHelpers.GetRequest(_httpContextAccessor, nameof(RoundRobinStationResourceDefinition));
        if (request.PrimaryId is not null)
        {
            if (!policy.CanRead(StoredEventId(Guid.Parse(request.PrimaryId))))
            {
                throw ForbiddenException();
            }

            return existingFilter;
        }

        return JsonApiResourceDefinitionHelpers.And(existingFilter, BuildAssignedEventsFilter(policy));
    }

    private FilterExpression BuildAssignedEventsFilter(RoundRobinAccessPolicy policy)
    {
        AttrAttribute eventIdAttribute = ResourceType.GetAttributeByPropertyName(nameof(RoundRobinStation.EventId));
        var eventIdChain = new ResourceFieldChainExpression(eventIdAttribute);

        IImmutableSet<LiteralConstantExpression> constants = policy.AssignedEventIds.Count == 0
            ? ImmutableHashSet.Create(new LiteralConstantExpression(NoEventSentinel))
            : policy.AssignedEventIds
                .Select(eventId => new LiteralConstantExpression(eventId))
                .ToImmutableHashSet();

        return new AnyExpression(eventIdChain, constants);
    }

    /// <remarks>A missing row resolves to <see cref="NoEventSentinel"/>, failing every non-Admin's read.</remarks>
    private Guid StoredEventId(Guid stationId) =>
        _dbContext.RoundRobinStations.AsNoTracking()
            .Where(station => station.Id == stationId)
            .Select(station => station.EventId)
            .FirstOrDefault();

    /// <inheritdoc/>
    public override async Task OnWritingAsync(
        RoundRobinStation resource, WriteOperationKind writeOperation, CancellationToken cancellationToken)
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
    /// stored row. A missing row resolves to <see cref="NoEventSentinel"/>: a non-Admin gets 403 and learns nothing,
    /// an Admin falls through to JsonApiDotNetCore's own 404.
    /// </remarks>
    private async Task DeleteAsync(RoundRobinStation resource, CancellationToken cancellationToken)
    {
        Guid eventId = await _dbContext.RoundRobinStations.AsNoTracking()
            .Where(station => station.Id == resource.Id)
            .Select(station => station.EventId)
            .FirstOrDefaultAsync(cancellationToken);
        Authorize(eventId);
    }

    /// <remarks>
    /// The Event comes from the Round Robin the caller names. A missing one resolves to
    /// <see cref="NoEventSentinel"/>: a non-Admin gets 403 and learns nothing, an Admin gets the 422. The Section
    /// check then runs before the duplicate check, so a Section that can't be a Station here is never reported as
    /// one that already is.
    /// </remarks>
    private async Task CreateAsync(RoundRobinStation resource, CancellationToken cancellationToken)
    {
        RoundRobinScreen? roundRobin = await _dbContext.RoundRobins.AsNoTracking()
            .Where(r => r.Id == resource.RoundRobinId)
            .Select(r => new RoundRobinScreen(r.EventId, r.TabId, r.SubTabId))
            .FirstOrDefaultAsync(cancellationToken);
        Authorize(roundRobin?.EventId ?? NoEventSentinel);

        if (roundRobin is null)
        {
            throw PlacementErrors.Unprocessable(
                "Unknown Round Robin.", "A Station needs the Round Robin it takes part in.", "/data/attributes/roundRobinId");
        }

        await ValidateSectionIsOnScreenAsync(resource.SectionId, roundRobin, cancellationToken);
        await ValidateNotAlreadyAStationAsync(resource, cancellationToken);

        resource.EventId = roundRobin.EventId;
        resource.SortOrder = await NextSortOrderAsync(resource.RoundRobinId, cancellationToken);
    }

    private async Task ValidateSectionIsOnScreenAsync(
        Guid sectionId, RoundRobinScreen roundRobin, CancellationToken cancellationToken)
    {
        bool onScreen = await _dbContext.Sections.AsNoTracking()
            .AnyAsync(
                section => section.Id == sectionId
                    && (roundRobin.SubTabId == null
                        ? section.ParentTabId == roundRobin.TabId
                        : section.ParentSubTabId == roundRobin.SubTabId),
                cancellationToken);
        if (!onScreen)
        {
            throw PlacementErrors.Unprocessable(
                "Not a Section on this screen.",
                "Only Sections on the Round Robin's own Tab or Sub Tab can be Stations.",
                "/data/attributes/sectionId");
        }
    }

    private async Task ValidateNotAlreadyAStationAsync(RoundRobinStation resource, CancellationToken cancellationToken)
    {
        if (await _dbContext.RoundRobinStations.AsNoTracking()
                .AnyAsync(
                    station => station.RoundRobinId == resource.RoundRobinId && station.SectionId == resource.SectionId,
                    cancellationToken))
        {
            throw PlacementErrors.Conflict(PlacementErrors.StationDuplicate, "This Section is already a Station of this Round Robin.");
        }
    }

    /// <remarks>One more than the highest, not the row count, so a new Station lands last even after a removal left a gap (ADR-0079).</remarks>
    private async Task<int> NextSortOrderAsync(Guid roundRobinId, CancellationToken cancellationToken)
    {
        int? highest = await _dbContext.RoundRobinStations.AsNoTracking()
            .Where(station => station.RoundRobinId == roundRobinId)
            .MaxAsync(station => (int?)station.SortOrder, cancellationToken);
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
            "RoundRobinStationResourceDefinition requires an active HttpContext."));

    private static JsonApiException ForbiddenException() =>
        JsonApiResourceDefinitionHelpers.ForbiddenException("You do not have permission to access this Station.");

    /// <summary>The slice of a Round Robin a Station's validation needs.</summary>
    private sealed record RoundRobinScreen(Guid EventId, Guid? TabId, Guid? SubTabId);
}
