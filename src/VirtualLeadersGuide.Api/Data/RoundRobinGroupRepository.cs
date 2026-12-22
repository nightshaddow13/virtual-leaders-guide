using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Queries;
using JsonApiDotNetCore.Repositories;
using JsonApiDotNetCore.Resources;
using Microsoft.EntityFrameworkCore;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// The data-store access for <c>/api/roundRobinGroups</c> (P7-10, #154): the stock repository, except that a lost
/// race on adding a Group is a 409, not a 500.
/// </summary>
/// <remarks>
/// <see cref="RoundRobinGroupResourceDefinition"/> pre-checks for a duplicate Group and picks the next
/// <see cref="RoundRobinGroup.SortOrder"/> by reading, so two Directors adding to the same Round Robin at once can
/// both pass it. The unique <c>(RoundRobinId, GroupId)</c> and <c>(RoundRobinId, SortOrder)</c> indexes then reject
/// the loser at save time. Unlike <see cref="EventResourceDefinition.CheckForConflictsAsync"/>'s columns, the two
/// collisions mean the same thing to the caller - someone else just changed this Round Robin's Groups - and get the
/// same answer, so no provider-specific error code has to be read to tell them apart. The page treats the 409 as stale
/// and reloads.
/// </remarks>
public sealed class RoundRobinGroupRepository : EntityFrameworkCoreRepository<RoundRobinGroup, Guid>
{
    private readonly VirtualLeadersGuideDbContext _dbContext;

    /// <summary>Constructs the repository with the services JsonApiDotNetCore's stock repository needs.</summary>
    /// <param name="targetedFields">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="dbContextResolver">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceGraph">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceFactory">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="constraintProviders">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="loggerFactory">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceDefinitionAccessor">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    public RoundRobinGroupRepository(
        ITargetedFields targetedFields, IDbContextResolver dbContextResolver, IResourceGraph resourceGraph,
        IResourceFactory resourceFactory, IEnumerable<IQueryConstraintProvider> constraintProviders,
        ILoggerFactory loggerFactory, IResourceDefinitionAccessor resourceDefinitionAccessor)
        : base(targetedFields, dbContextResolver, resourceGraph, resourceFactory, constraintProviders, loggerFactory, resourceDefinitionAccessor)
    {
        _dbContext = (VirtualLeadersGuideDbContext)dbContextResolver.GetContext();
    }

    /// <inheritdoc/>
    public override async Task CreateAsync(
        RoundRobinGroup resourceFromRequest, RoundRobinGroup resourceForDatabase, CancellationToken cancellationToken)
    {
        try
        {
            await base.CreateAsync(resourceFromRequest, resourceForDatabase, cancellationToken);
        }
        catch (DataStoreUpdateException)
        {
            if (!await ParentsStillExistAsync(resourceForDatabase, cancellationToken))
            {
                throw;
            }

            throw PlacementErrors.Conflict(PlacementErrors.RoundRobinGroupDuplicate, "Another change to this Round Robin's Groups got there first.");
        }
    }

    /// <summary>Whether the Round Robin and the Group a failed add named are both still there.</summary>
    /// <remarks>
    /// Only a lost race on the unique indexes is a 409. If either was deleted between the pre-check and the save, the
    /// failure is a foreign-key one and says nothing about another Director's change, so it stays a server error. This
    /// reads the rows rather than the database's error code, so it needs no provider-specific handling.
    /// </remarks>
    private async Task<bool> ParentsStillExistAsync(RoundRobinGroup added, CancellationToken cancellationToken) =>
        await _dbContext.RoundRobins.AsNoTracking().AnyAsync(r => r.Id == added.RoundRobinId, cancellationToken)
        && await _dbContext.Groups.AsNoTracking().AnyAsync(p => p.Id == added.GroupId, cancellationToken);
}
