using System.Collections.Immutable;
using System.Net;
using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Errors;
using JsonApiDotNetCore.Middleware;
using JsonApiDotNetCore.Queries.Expressions;
using JsonApiDotNetCore.Resources;
using JsonApiDotNetCore.Resources.Annotations;
using JsonApiDotNetCore.Serialization.Objects;
using Microsoft.EntityFrameworkCore;
using VirtualLeadersGuide.Api.Authorization;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// Enforces Admin/assigned-Director scoping on <c>/api/groups</c> (P7-2, #146; ADR-0082), checks the Name is free
/// on the Event when a Group is created or renamed (P7-4, #148), and on create also checks the Event exists and
/// puts the new Group last.
/// </summary>
/// <remarks>
/// The same shape as <see cref="ActivityResourceDefinition"/>: a collection request is narrowed to the caller's
/// assigned Events, a single-resource request outside them is a 403 (ADR-0031).
/// </remarks>
public sealed class GroupResourceDefinition : JsonApiResourceDefinition<Group, Guid>
{
    /// <remarks>Means "no Event to check against", and is what a nonexistent Group id resolves to - see <see cref="ActivityResourceDefinition"/>'s identical sentinel.</remarks>
    private static readonly Guid NoEventSentinel = Guid.Empty;

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly VirtualLeadersGuideDbContext _dbContext;

    /// <summary>Constructs the definition with the services it needs to authorize Group reads and writes.</summary>
    /// <param name="resourceGraph">Passed through to <see cref="JsonApiResourceDefinition{TResource,TId}"/>.</param>
    /// <param name="httpContextAccessor">Resolves the current request's <see cref="System.Security.Claims.ClaimsPrincipal"/>.</param>
    /// <param name="dbContext">Backs the stored-Event re-reads and the create-time checks.</param>
    public GroupResourceDefinition(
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

        IJsonApiRequest request = JsonApiResourceDefinitionHelpers.GetRequest(_httpContextAccessor, nameof(GroupResourceDefinition));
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

    private FilterExpression BuildAssignedEventsFilter(GroupAccessPolicy policy)
    {
        AttrAttribute eventIdAttribute = ResourceType.GetAttributeByPropertyName(nameof(Group.EventId));
        var eventIdChain = new ResourceFieldChainExpression(eventIdAttribute);

        IImmutableSet<LiteralConstantExpression> constants = policy.AssignedEventIds.Count == 0
            ? ImmutableHashSet.Create(new LiteralConstantExpression(NoEventSentinel))
            : policy.AssignedEventIds
                .Select(eventId => new LiteralConstantExpression(eventId))
                .ToImmutableHashSet();

        return new AnyExpression(eventIdChain, constants);
    }

    private Guid StoredEventId(Guid groupId) =>
        _dbContext.Groups.AsNoTracking()
            .Where(group => group.Id == groupId)
            .Select(group => group.EventId)
            .FirstOrDefault();

    private async Task<Guid> StoredEventIdAsync(Guid groupId, CancellationToken cancellationToken) =>
        await _dbContext.Groups.AsNoTracking()
            .Where(group => group.Id == groupId)
            .Select(group => group.EventId)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// Update and delete authorize against the stored <see cref="Group.EventId"/> - on delete JsonApiDotNetCore
    /// passes a resource with only its Id set. Authorization runs before the existence and Name checks, so a caller
    /// without access learns neither whether the Event exists nor what its Groups are called.
    /// On update the resource is the stored Group with the patched attributes applied, so its
    /// <see cref="Group.EventId"/> is the stored one - a PATCH body carries none.
    /// </remarks>
    public override async Task OnWritingAsync(
        Group resource, WriteOperationKind writeOperation, CancellationToken cancellationToken)
    {
        var policy = CurrentPolicy();

        bool allowed = writeOperation switch
        {
            WriteOperationKind.CreateResource => policy.CanWrite(resource.EventId),
            WriteOperationKind.UpdateResource or WriteOperationKind.DeleteResource =>
                policy.CanWrite(await StoredEventIdAsync(resource.Id, cancellationToken)),
            _ => true
        };

        if (!allowed)
        {
            throw ForbiddenException();
        }

        if (writeOperation == WriteOperationKind.CreateResource)
        {
            await ValidateEventExistsAsync(resource.EventId, cancellationToken);
        }

        if (writeOperation is WriteOperationKind.CreateResource or WriteOperationKind.UpdateResource)
        {
            await CheckForConflictsAsync(resource, cancellationToken);
        }

        if (writeOperation == WriteOperationKind.CreateResource)
        {
            resource.SortOrder = await NextSortOrderAsync(resource.EventId, cancellationToken);
        }

        await base.OnWritingAsync(resource, writeOperation, cancellationToken);
    }

    private async Task ValidateEventExistsAsync(Guid eventId, CancellationToken cancellationToken)
    {
        bool exists = await _dbContext.Events.AsNoTracking()
            .AnyAsync(e => e.Id == eventId, cancellationToken);

        if (exists)
        {
            return;
        }

        throw new JsonApiException(new ErrorObject(HttpStatusCode.UnprocessableEntity)
        {
            Title = "Unknown Event.",
            Detail = $"Event '{eventId}' does not exist.",
            Source = new ErrorSource { Pointer = "/data/attributes/eventId" }
        });
    }

    /// <remarks>
    /// A pre-check ahead of <c>IX_Groups_EventId_Name</c>, for the reasons
    /// <see cref="FacilityTypeResourceDefinition"/>'s identical check gives. Compares case-insensitively to match
    /// SQL Server's default collation, since SQLite's is case-sensitive (ADR-0014). Runs on rename as well as create
    /// (P7-4, #148): without it a rename to another Group's name in a different case passes here and fails on the
    /// index as a 500. The Group's own id is excluded, so changing only the case of its own name is allowed.
    /// Two concurrent writes of the same name (two adds, two renames, or an add and a rename) can still both pass
    /// this check: the loser then hits the unique index and surfaces as a 500, and <see cref="NextSortOrderAsync"/>
    /// can hand two adds the same position. Accepted, the same gap <see cref="FacilityTypeResourceDefinition"/>
    /// accepts, since Groups are named by one Director at a time.
    /// </remarks>
    private async Task CheckForConflictsAsync(Group resource, CancellationToken cancellationToken)
    {
        string normalizedName = resource.Name.ToUpperInvariant();

        bool nameTaken = await _dbContext.Groups.AsNoTracking()
            .AnyAsync(
                group => group.EventId == resource.EventId && group.Id != resource.Id
                    && group.Name.ToUpper() == normalizedName,
                cancellationToken);

        if (!nameTaken)
        {
            return;
        }

        throw new JsonApiException(new ErrorObject(HttpStatusCode.Conflict)
        {
            Title = "Resource conflict.",
            Detail = $"Group '{resource.Name}' already exists on this Event.",
            Source = new ErrorSource { Pointer = "/data/attributes/name" }
        });
    }

    private async Task<int> NextSortOrderAsync(Guid eventId, CancellationToken cancellationToken)
    {
        int? last = await _dbContext.Groups
            .Where(group => group.EventId == eventId)
            .MaxAsync(group => (int?)group.SortOrder, cancellationToken);
        return last + 1 ?? 0;
    }

    private GroupAccessPolicy CurrentPolicy() =>
        new(_httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException(
            "GroupResourceDefinition requires an active HttpContext."));

    private static JsonApiException ForbiddenException() =>
        JsonApiResourceDefinitionHelpers.ForbiddenException("You do not have permission to access this Group.");
}
