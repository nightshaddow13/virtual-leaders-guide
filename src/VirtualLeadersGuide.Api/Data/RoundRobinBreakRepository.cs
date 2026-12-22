using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Queries;
using JsonApiDotNetCore.Repositories;
using JsonApiDotNetCore.Resources;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// The data-store access for <c>/api/roundRobinBreaks</c> (P7-18, #247; VLG-1-7-19, #248): the stock repository, except
/// that a lost race on adding or moving a Break is a 409, not a 500.
/// </summary>
/// <remarks>
/// <see cref="RoundRobinBreakResourceDefinition"/> pre-checks for a Break already after that Session by reading, so two
/// Directors adding or moving Breaks in the same Round Robin at once can both pass it. The unique
/// <c>(RoundRobinId, AfterSession)</c> index then rejects the loser at save time, and the answer is the pre-check's own
/// 409. The page treats it as stale and reloads.
/// </remarks>
public sealed class RoundRobinBreakRepository : EntityFrameworkCoreRepository<RoundRobinBreak, Guid>
{
    /// <summary>Constructs the repository with the services JsonApiDotNetCore's stock repository needs.</summary>
    /// <param name="targetedFields">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="dbContextResolver">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceGraph">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceFactory">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="constraintProviders">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="loggerFactory">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceDefinitionAccessor">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    public RoundRobinBreakRepository(
        ITargetedFields targetedFields, IDbContextResolver dbContextResolver, IResourceGraph resourceGraph,
        IResourceFactory resourceFactory, IEnumerable<IQueryConstraintProvider> constraintProviders,
        ILoggerFactory loggerFactory, IResourceDefinitionAccessor resourceDefinitionAccessor)
        : base(targetedFields, dbContextResolver, resourceGraph, resourceFactory, constraintProviders, loggerFactory, resourceDefinitionAccessor)
    {
    }

    /// <inheritdoc/>
    public override async Task CreateAsync(
        RoundRobinBreak resourceFromRequest, RoundRobinBreak resourceForDatabase, CancellationToken cancellationToken)
    {
        try
        {
            await base.CreateAsync(resourceFromRequest, resourceForDatabase, cancellationToken);
        }
        catch (DataStoreUpdateException)
        {
            throw PlacementErrors.Conflict(PlacementErrors.BreakExists, "Another change to this Round Robin's Breaks got there first.");
        }
    }

    /// <inheritdoc/>
    public override async Task UpdateAsync(
        RoundRobinBreak resourceFromRequest, RoundRobinBreak resourceFromDatabase, CancellationToken cancellationToken)
    {
        try
        {
            await base.UpdateAsync(resourceFromRequest, resourceFromDatabase, cancellationToken);
        }
        catch (DataStoreUpdateException)
        {
            throw PlacementErrors.Conflict(PlacementErrors.BreakExists, "Another change to this Round Robin's Breaks got there first.");
        }
    }
}
