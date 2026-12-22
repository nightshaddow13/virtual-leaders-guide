using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Errors;
using JsonApiDotNetCore.Middleware;
using JsonApiDotNetCore.Queries.Expressions;
using JsonApiDotNetCore.Resources;
using Microsoft.EntityFrameworkCore;
using VirtualLeadersGuide.Api.Authorization;
using VirtualLeadersGuide.Contracts;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// Enforces Admin/Director scoping on <c>/api/roundRobinBreaks</c> (P7-18, #247; VLG-1-7-19, #248; ADR-0082) and
/// validates a new or changed Break: that its Round Robin exists, that it follows a Session that has a next one, its
/// ranges, that the rotation still fits inside the Event, and that the gap isn't already taken.
/// </summary>
/// <remarks>
/// Scoping mirrors <see cref="RoundRobinStationResourceDefinition"/>: a collection read is narrowed to the caller's
/// assigned Events, a single-resource read outside them is a 403, and a write is authorized against the Event of the
/// Round Robin the caller names (create) or the stored row's own Event (update, delete) - never an Event id the caller
/// supplies, since <see cref="RoundRobinBreak.EventId"/> accepts none. Create, update and
/// <see cref="WriteOperationKind.DeleteResource"/> exist. An update is checked the way a create is, against the
/// <em>other</em> Breaks of its Round Robin (ADR-0085's amendment).
/// </remarks>
public sealed class RoundRobinBreakResourceDefinition : JsonApiResourceDefinition<RoundRobinBreak, Guid>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly VirtualLeadersGuideDbContext _dbContext;

    /// <summary>Constructs the definition with the services it needs to authorize and validate writes.</summary>
    /// <param name="resourceGraph">Passed through to <see cref="JsonApiResourceDefinition{TResource,TId}"/>.</param>
    /// <param name="httpContextAccessor">Resolves the current request's user.</param>
    /// <param name="dbContext">Backs every lookup below.</param>
    public RoundRobinBreakResourceDefinition(
        IResourceGraph resourceGraph, IHttpContextAccessor httpContextAccessor, VirtualLeadersGuideDbContext dbContext)
        : base(resourceGraph)
    {
        _httpContextAccessor = httpContextAccessor;
        _dbContext = dbContext;
    }

    /// <inheritdoc/>
    public override FilterExpression? OnApplyFilter(FilterExpression? existingFilter) =>
        JsonApiResourceDefinitionHelpers.ScopeReadsToAssignedEvents(
            existingFilter, CurrentPolicy(), _httpContextAccessor, nameof(RoundRobinBreakResourceDefinition), ResourceType,
            nameof(RoundRobinBreak.EventId), StoredEventId, ForbiddenException);

    /// <remarks>A missing row resolves to <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>, failing every non-Admin's read.</remarks>
    private Guid StoredEventId(Guid breakId) =>
        _dbContext.RoundRobinBreaks.AsNoTracking()
            .Where(b => b.Id == breakId)
            .Select(b => b.EventId)
            .FirstOrDefault();

    /// <remarks>A missing row resolves to <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>.</remarks>
    private async Task<Guid> StoredEventIdAsync(Guid breakId, CancellationToken cancellationToken) =>
        await _dbContext.RoundRobinBreaks.AsNoTracking()
            .Where(b => b.Id == breakId)
            .Select(b => b.EventId)
            .FirstOrDefaultAsync(cancellationToken);
    /// <inheritdoc/>
    public override async Task OnWritingAsync(
        RoundRobinBreak resource, WriteOperationKind writeOperation, CancellationToken cancellationToken)
    {
        if (writeOperation == WriteOperationKind.CreateResource)
        {
            await CreateAsync(resource, cancellationToken);
        }
        else if (writeOperation == WriteOperationKind.UpdateResource)
        {
            await UpdateAsync(resource, cancellationToken);
        }
        else if (writeOperation == WriteOperationKind.DeleteResource)
        {
            await DeleteAsync(resource, cancellationToken);
        }

        await base.OnWritingAsync(resource, writeOperation, cancellationToken);
    }

    /// <remarks>
    /// <paramref name="resource"/> is JsonApiDotNetCore's id-only placeholder here, so the Event is read from the
    /// stored row. A missing row resolves to <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>: a non-Admin
    /// gets 403 and learns nothing, an Admin falls through to JsonApiDotNetCore's own 404.
    /// </remarks>
    private async Task DeleteAsync(RoundRobinBreak resource, CancellationToken cancellationToken)
    {
        Guid eventId = await StoredEventIdAsync(resource.Id, cancellationToken);
        Authorize(eventId);
    }

    /// <remarks>
    /// <paramref name="resource"/> is the tracked stored row with the request's attributes already copied over it, so
    /// the checks see the merged values. The Event is the stored row's, never the caller's, and the Round Robin can't
    /// change (<see cref="RoundRobinBreak.RoundRobinId"/> is create-only). The gap check and the fit check look at the
    /// <em>other</em> Breaks only, so a Break keeps its own gap and never collides with itself.
    /// </remarks>
    private async Task UpdateAsync(RoundRobinBreak resource, CancellationToken cancellationToken)
    {
        Guid eventId = await StoredEventIdAsync(resource.Id, cancellationToken);
        Authorize(eventId);

        RoundRobin roundRobin = await _dbContext.RoundRobins.AsNoTracking()
            .FirstAsync(r => r.Id == resource.RoundRobinId, cancellationToken);
        await ValidateAsync(resource, roundRobin, cancellationToken);
    }

    /// <remarks>
    /// An unknown Round Robin resolves to the sentinel Event: a non-Admin gets 403 and learns nothing, an Admin gets
    /// the 422. Validation then runs cheapest first - ranges, fit - and the 409 last, since it needs the database.
    /// </remarks>
    private async Task CreateAsync(RoundRobinBreak resource, CancellationToken cancellationToken)
    {
        RoundRobin? roundRobin = await _dbContext.RoundRobins.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == resource.RoundRobinId, cancellationToken);
        Authorize(roundRobin?.EventId ?? JsonApiResourceDefinitionHelpers.NoEventSentinel);

        if (roundRobin is null)
        {
            throw PlacementErrors.Unprocessable(
                "Unknown Round Robin.", "A Break needs the Round Robin it belongs to.", "/data/attributes/roundRobinId");
        }

        await ValidateAsync(resource, roundRobin, cancellationToken);

        resource.EventId = roundRobin.EventId;
    }

    /// <remarks>Ranges first, then the gap against the other Breaks (409), then the fit counting them (422).</remarks>
    private async Task ValidateAsync(RoundRobinBreak resource, RoundRobin roundRobin, CancellationToken cancellationToken)
    {
        ValidateRanges(resource, roundRobin);

        List<RoundRobinBreak> others = await _dbContext.RoundRobinBreaks.AsNoTracking()
            .Where(b => b.RoundRobinId == roundRobin.Id && b.Id != resource.Id)
            .ToListAsync(cancellationToken);

        if (others.Any(b => b.AfterSession == resource.AfterSession))
        {
            throw PlacementErrors.Conflict(
                PlacementErrors.BreakExists, $"There is already a Break after Session {resource.AfterSession}.");
        }

        await ValidateFitsInEventAsync(roundRobin, [.. others, resource], cancellationToken);
    }

    private static void ValidateRanges(RoundRobinBreak resource, RoundRobin roundRobin)
    {
        if (resource.AfterSession < 1 || resource.AfterSession >= roundRobin.SessionCount)
        {
            throw PlacementErrors.Unprocessable(
                "No Session to follow.",
                roundRobin.SessionCount <= 1
                    ? "A Round Robin with one Session has no gap for a Break."
                    : $"A Break follows Session 1 to {roundRobin.SessionCount - 1}; there is no Break after the last Session.",
                "/data/attributes/afterSession");
        }

        if (resource.Minutes < RoundRobinBreakLimits.MinMinutes || resource.Minutes > RoundRobinBreakLimits.MaxMinutes)
        {
            throw PlacementErrors.Unprocessable(
                "Length is out of range.",
                $"A Break lasts {RoundRobinBreakLimits.MinMinutes} to {RoundRobinBreakLimits.MaxMinutes} minutes.",
                "/data/attributes/minutes");
        }

        if (resource.Label is { Length: > RoundRobinBreakLimits.MaxLabelLength })
        {
            throw PlacementErrors.Unprocessable(
                "Label is too long.",
                $"A label may be at most {RoundRobinBreakLimits.MaxLabelLength} characters.",
                "/data/attributes/label");
        }
    }

    /// <remarks>Applies only when the Event has an end date: an Event may have no dates at all.</remarks>
    private async Task ValidateFitsInEventAsync(
        RoundRobin roundRobin, IReadOnlyList<RoundRobinBreak> breaks, CancellationToken cancellationToken)
    {
        DateTimeOffset? eventEnd = await _dbContext.Events.AsNoTracking()
            .Where(e => e.Id == roundRobin.EventId)
            .Select(e => e.EndsAt)
            .FirstAsync(cancellationToken);

        DateTimeOffset end = roundRobin.EndsAt(breaks);
        if (eventEnd is { } limit && end > limit)
        {
            throw PlacementErrors.Unprocessable(
                "Runs past the Event.",
                $"With this Break the last Session would end at {end:u}, after the Event ends. Shorten it or start earlier.",
                "/data/attributes/minutes");
        }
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
            "RoundRobinBreakResourceDefinition requires an active HttpContext."));

    private static JsonApiException ForbiddenException() =>
        JsonApiResourceDefinitionHelpers.ForbiddenException("You do not have permission to access this Break.");
}
