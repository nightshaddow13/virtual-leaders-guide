using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Errors;
using JsonApiDotNetCore.Middleware;
using JsonApiDotNetCore.Queries.Expressions;
using JsonApiDotNetCore.Resources;
using Microsoft.EntityFrameworkCore;
using VirtualLeadersGuide.Api.Authorization;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// Enforces Admin/Director scoping on <c>/api/roundRobins</c> (P7-6, #150; ADR-0082) and validates a new Round
/// Robin: its ranges, that it fits inside the Event's dates, and that its screen is free.
/// </summary>
/// <remarks>
/// <para>
/// Scoping mirrors <see cref="InfoPagePlacementResourceDefinition"/>: a collection read is narrowed to the
/// caller's assigned Events, a single-resource read outside them is a 403, and a write is authorized against the
/// Event of the Tab the caller names - never an Event id the caller supplies, since
/// <see cref="RoundRobin.EventId"/> accepts none.
/// </para>
/// <para>
/// A "screen" is the exact (Tab, Sub Tab) pair, as for InfoPage Placement (ADR-0047's amendment): a Round Robin
/// on a bare Tab and one on each of its Sub Tabs are separate. A screen that holds an InfoPage can't get one
/// (ADR-0083). Create and <see cref="WriteOperationKind.UpdateResource"/> (P7-7, #151) exist today; Delete arrives
/// with P7-8 (#152).
/// </para>
/// </remarks>
public sealed class RoundRobinResourceDefinition : JsonApiResourceDefinition<RoundRobin, Guid>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly VirtualLeadersGuideDbContext _dbContext;

    /// <summary>Constructs the definition with the services it needs to authorize and validate writes.</summary>
    /// <param name="resourceGraph">Passed through to <see cref="JsonApiResourceDefinition{TResource,TId}"/>.</param>
    /// <param name="httpContextAccessor">Resolves the current request's user.</param>
    /// <param name="dbContext">Backs every lookup below.</param>
    public RoundRobinResourceDefinition(
        IResourceGraph resourceGraph, IHttpContextAccessor httpContextAccessor, VirtualLeadersGuideDbContext dbContext)
        : base(resourceGraph)
    {
        _httpContextAccessor = httpContextAccessor;
        _dbContext = dbContext;
    }

    /// <inheritdoc/>
    public override FilterExpression? OnApplyFilter(FilterExpression? existingFilter) =>
        JsonApiResourceDefinitionHelpers.ScopeReadsToAssignedEvents(
            existingFilter, CurrentPolicy(), _httpContextAccessor, nameof(RoundRobinResourceDefinition), ResourceType,
            nameof(RoundRobin.EventId), StoredEventId, ForbiddenException);

    /// <remarks>A missing row resolves to <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>, failing every non-Admin's read.</remarks>
    private Guid StoredEventId(Guid roundRobinId) =>
        _dbContext.RoundRobins.AsNoTracking()
            .Where(roundRobin => roundRobin.Id == roundRobinId)
            .Select(roundRobin => roundRobin.EventId)
            .FirstOrDefault();

    /// <inheritdoc/>
    public override async Task OnWritingAsync(
        RoundRobin resource, WriteOperationKind writeOperation, CancellationToken cancellationToken)
    {
        if (writeOperation == WriteOperationKind.CreateResource)
        {
            await CreateAsync(resource, cancellationToken);
        }
        else if (writeOperation == WriteOperationKind.UpdateResource)
        {
            await UpdateAsync(resource, cancellationToken);
        }

        await base.OnWritingAsync(resource, writeOperation, cancellationToken);
    }

    /// <remarks>
    /// <paramref name="resource"/> is the tracked stored row with the request's attributes already copied over it,
    /// so the checks below see the merged values - a PATCH naming only <c>sessionCount</c> is still checked against
    /// the stored start. The Event is the stored row's, never the caller's (<see cref="RoundRobin.EventId"/> accepts
    /// none), and a missing row resolves to <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>: a non-Admin gets 403 and learns nothing.
    /// Fit is re-checked on every save, a rename included, so a Round Robin is never saved in a state that doesn't
    /// fit its Event. The screen can't change (<see cref="RoundRobin.TabId"/> is create-only), so no screen checks run.
    /// </remarks>
    private async Task UpdateAsync(RoundRobin resource, CancellationToken cancellationToken)
    {
        Guid eventId = await _dbContext.RoundRobins.AsNoTracking()
            .Where(roundRobin => roundRobin.Id == resource.Id)
            .Select(roundRobin => roundRobin.EventId)
            .FirstOrDefaultAsync(cancellationToken);
        Authorize(eventId);

        ValidateRanges(resource);
        List<RoundRobinBreak> breaks = await _dbContext.RoundRobinBreaks.AsNoTracking()
            .Where(b => b.RoundRobinId == resource.Id)
            .ToListAsync(cancellationToken);
        await ValidateFitsInEventAsync(resource, eventId, breaks, cancellationToken);
    }

    /// <remarks>
    /// Lowering <see cref="RoundRobin.SessionCount"/> deletes every Break that no longer has a Session after it
    /// (ADR-0085). It runs only once the Round Robin has saved, so a refused or failed PATCH prunes nothing; until it
    /// runs, <see cref="RoundRobinSchedule.EndsAt"/> ignores such a Break, so a leftover row never changes a time.
    /// Bulk and idempotent, so it runs on every update rather than only when the count changed.
    /// </remarks>
    /// <inheritdoc/>
    public override async Task OnWriteSucceededAsync(
        RoundRobin resource, WriteOperationKind writeOperation, CancellationToken cancellationToken)
    {
        if (writeOperation == WriteOperationKind.UpdateResource)
        {
            await _dbContext.RoundRobinBreaks
                .Where(b => b.RoundRobinId == resource.Id && b.AfterSession >= resource.SessionCount)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await base.OnWriteSucceededAsync(resource, writeOperation, cancellationToken);
    }

    /// <remarks>
    /// The Event comes from the Tab the caller names. A missing or unnamed Tab resolves to
    /// <see cref="JsonApiResourceDefinitionHelpers.NoEventSentinel"/>: a non-Admin gets 403 and learns nothing, an Admin gets the 422. Validation
    /// then runs cheapest first - shape, ranges, fit - and the two 409s last, since they need the database.
    /// </remarks>
    private async Task CreateAsync(RoundRobin resource, CancellationToken cancellationToken)
    {
        Guid eventId = resource.TabId is { } named
            ? await _dbContext.Tabs.AsNoTracking()
                .Where(tab => tab.Id == named)
                .Select(tab => tab.EventId)
                .FirstOrDefaultAsync(cancellationToken)
            : JsonApiResourceDefinitionHelpers.NoEventSentinel;
        Authorize(eventId);

        if (eventId == JsonApiResourceDefinitionHelpers.NoEventSentinel)
        {
            throw PlacementErrors.Unprocessable(
                "Unknown Tab.", "A Round Robin needs the Tab it renders under.", "/data/attributes/tabId");
        }

        Guid tabId = resource.TabId!.Value;
        await ValidateSubTabAsync(tabId, resource.SubTabId, cancellationToken);
        ValidateRanges(resource);
        await ValidateFitsInEventAsync(resource, eventId, [], cancellationToken);
        await ValidateScreenIsFreeAsync(tabId, resource.SubTabId, cancellationToken);

        resource.EventId = eventId;
    }

    private async Task ValidateSubTabAsync(Guid tabId, Guid? subTabId, CancellationToken cancellationToken)
    {
        if (subTabId is { } named
            && !await _dbContext.SubTabs.AsNoTracking().AnyAsync(s => s.Id == named && s.TabId == tabId, cancellationToken))
        {
            throw PlacementErrors.Unprocessable(
                "Unknown Sub Tab.", $"Sub Tab '{named}' does not exist under this Tab.", "/data/attributes/subTabId");
        }
    }

    private static void ValidateRanges(RoundRobin resource)
    {
        if (resource.Name is { Length: > RoundRobin.MaxNameLength })
        {
            throw PlacementErrors.Unprocessable(
                "Name is too long.", $"A name may be at most {RoundRobin.MaxNameLength} characters.", "/data/attributes/name");
        }

        if (resource.StartsAt == default)
        {
            throw PlacementErrors.Unprocessable("Start is required.", "Give the first Session's start time.", "/data/attributes/startsAt");
        }

        RequireInRange(resource.SessionCount, RoundRobin.MinSessionCount, RoundRobin.MaxSessionCount, "sessionCount", "Sessions");
        RequireInRange(resource.SessionMinutes, RoundRobin.MinSessionMinutes, RoundRobin.MaxSessionMinutes, "sessionMinutes", "Session length");
        RequireInRange(resource.ChangeoverMinutes, RoundRobin.MinChangeoverMinutes, RoundRobin.MaxChangeoverMinutes, "changeoverMinutes", "Changeover");
    }

    private static void RequireInRange(int value, int min, int max, string attribute, string label)
    {
        if (value < min || value > max)
        {
            throw PlacementErrors.Unprocessable(
                $"{label} is out of range.", $"{label} must be {min} to {max}.", $"/data/attributes/{attribute}");
        }
    }

    /// <remarks>Each bound applies only when the Event has that date: an Event may have no dates at all, and cannot have an end without a start.</remarks>
    private async Task ValidateFitsInEventAsync(
        RoundRobin resource, Guid eventId, IReadOnlyList<RoundRobinBreak> breaks, CancellationToken cancellationToken)
    {
        (DateTimeOffset? eventStart, DateTimeOffset? eventEnd) = await _dbContext.Events.AsNoTracking()
            .Where(e => e.Id == eventId)
            .Select(e => new ValueTuple<DateTimeOffset?, DateTimeOffset?>(e.StartsAt, e.EndsAt))
            .FirstAsync(cancellationToken);

        if (eventStart is { } start && resource.StartsAt < start)
        {
            throw PlacementErrors.Unprocessable(
                "Starts before the Event.", "The first Session can't start before the Event does.", "/data/attributes/startsAt");
        }

        DateTimeOffset endsAt = resource.EndsAt(breaks);
        if (eventEnd is { } end && endsAt > end)
        {
            int kept = breaks.Count(b => b.AfterSession < resource.SessionCount);
            string breakNote = kept switch { 0 => "", 1 => " and 1 break", _ => $" and {kept} breaks" };
            throw PlacementErrors.Unprocessable(
                "Runs past the Event.",
                $"{resource.SessionCount} sessions{breakNote} would end at {endsAt:u}, after the Event ends. Start earlier or run fewer sessions.",
                "/data/attributes/startsAt");
        }
    }

    private async Task ValidateScreenIsFreeAsync(Guid tabId, Guid? subTabId, CancellationToken cancellationToken)
    {
        if (await _dbContext.InfoPagePlacements.AsNoTracking()
                .AnyAsync(placement => placement.TabId == tabId && placement.SubTabId == subTabId, cancellationToken))
        {
            throw PlacementErrors.Conflict(PlacementErrors.SlotHasInfoPage, "This screen already shows an InfoPage.");
        }

        if (await _dbContext.RoundRobins.AsNoTracking()
                .AnyAsync(roundRobin => roundRobin.TabId == tabId && roundRobin.SubTabId == subTabId, cancellationToken))
        {
            throw PlacementErrors.Conflict(PlacementErrors.RoundRobinExists, "This screen already has a Round Robin.");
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
            "RoundRobinResourceDefinition requires an active HttpContext."));

    private static JsonApiException ForbiddenException() =>
        JsonApiResourceDefinitionHelpers.ForbiddenException("You do not have permission to access this Round Robin.");
}
