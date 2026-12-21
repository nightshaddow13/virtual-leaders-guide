using JsonApiDotNetCore.Configuration;
using JsonApiDotNetCore.Queries;
using JsonApiDotNetCore.Repositories;
using JsonApiDotNetCore.Resources;

namespace VirtualLeadersGuide.Api.Data;

/// <summary>
/// The data-store access for <c>/api/roundRobinStations</c> (P7-9, #153): the stock repository, except that a lost
/// race on adding a Station is a 409, not a 500.
/// </summary>
/// <remarks>
/// <see cref="RoundRobinStationResourceDefinition"/> pre-checks for a duplicate Section and picks the next
/// <see cref="RoundRobinStation.SortOrder"/> by reading, so two Directors adding to the same Round Robin at once can
/// both pass it. The unique <c>(RoundRobinId, SectionId)</c> and <c>(RoundRobinId, SortOrder)</c> indexes then reject
/// the loser at save time. Unlike <see cref="EventResourceDefinition.CheckForConflictsAsync"/>'s columns, the two
/// collisions mean the same thing to the caller - someone else just changed this Round Robin's Stations - and get the
/// same answer, so no provider-specific error code has to be read to tell them apart. The page treats the 409 as stale
/// and reloads.
/// </remarks>
public sealed class RoundRobinStationRepository : EntityFrameworkCoreRepository<RoundRobinStation, Guid>
{
    /// <summary>Constructs the repository with the services JsonApiDotNetCore's stock repository needs.</summary>
    /// <param name="targetedFields">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="dbContextResolver">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceGraph">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceFactory">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="constraintProviders">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="loggerFactory">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    /// <param name="resourceDefinitionAccessor">Passed through to <see cref="EntityFrameworkCoreRepository{TResource,TId}"/>.</param>
    public RoundRobinStationRepository(
        ITargetedFields targetedFields, IDbContextResolver dbContextResolver, IResourceGraph resourceGraph,
        IResourceFactory resourceFactory, IEnumerable<IQueryConstraintProvider> constraintProviders,
        ILoggerFactory loggerFactory, IResourceDefinitionAccessor resourceDefinitionAccessor)
        : base(targetedFields, dbContextResolver, resourceGraph, resourceFactory, constraintProviders, loggerFactory, resourceDefinitionAccessor)
    {
    }

    /// <inheritdoc/>
    public override async Task CreateAsync(
        RoundRobinStation resourceFromRequest, RoundRobinStation resourceForDatabase, CancellationToken cancellationToken)
    {
        try
        {
            await base.CreateAsync(resourceFromRequest, resourceForDatabase, cancellationToken);
        }
        catch (DataStoreUpdateException)
        {
            throw PlacementErrors.Conflict(PlacementErrors.StationDuplicate, "Another change to this Round Robin's Stations got there first.");
        }
    }
}
