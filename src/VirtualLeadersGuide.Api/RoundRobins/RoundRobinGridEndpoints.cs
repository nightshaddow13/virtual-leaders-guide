using Microsoft.EntityFrameworkCore;
using VirtualLeadersGuide.Api.Authorization;
using VirtualLeadersGuide.Api.Data;
using VirtualLeadersGuide.Identity.Contracts;

namespace VirtualLeadersGuide.Api.RoundRobins;

/// <summary>
/// <c>GET /api/roundRobinGrids/{roundRobinId}</c> - a Round Robin's computed rotation (VLG1-7-11, #155; ADR-0086).
/// </summary>
/// <remarks>
/// Plain JSON, not JSON:API: nothing here is a stored resource. Lives under <c>/api</c> beside the resources, on the
/// same internal-JWT policy as <c>MapControllers</c>, and at its own path so it can't collide with
/// JsonApiDotNetCore's <c>/api/roundRobins/{id}/{relationship}</c> routes. Authorized as a read of the Round Robin's
/// Event (<see cref="RoundRobinAccessPolicy"/>, ADR-0082).
/// </remarks>
public static class RoundRobinGridEndpoints
{
    /// <summary>Maps the grid endpoint onto <paramref name="app"/>.</summary>
    /// <param name="app">The route builder, typically the top-level <c>WebApplication</c>.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IEndpointRouteBuilder MapRoundRobinGridEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/roundRobinGrids/{roundRobinId:guid}", GetGridAsync)
            .RequireAuthorization(InternalJwtDefaults.PolicyName);
        return app;
    }

    /// <remarks>
    /// A missing Round Robin is a 404 for an Admin and a 403 for anyone else, who must not learn which ids exist; a
    /// Round Robin outside the caller's Events is a 403.
    /// </remarks>
    private static async Task<IResult> GetGridAsync(
        Guid roundRobinId, HttpContext http, VirtualLeadersGuideDbContext db, CancellationToken cancellationToken)
    {
        var policy = new RoundRobinAccessPolicy(http.User);
        RoundRobin? roundRobin = await db.RoundRobins.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == roundRobinId, cancellationToken);

        if (roundRobin is null)
        {
            return policy.IsAdmin ? Results.NotFound() : Results.Forbid();
        }

        if (!policy.CanRead(roundRobin.EventId))
        {
            return Results.Forbid();
        }

        List<GridStation> stations = await db.RoundRobinStations.AsNoTracking()
            .Where(s => s.RoundRobinId == roundRobinId)
            .OrderBy(s => s.SortOrder)
            .Select(s => new GridStation(s.SectionId, s.Section!.Name, s.SortOrder))
            .ToListAsync(cancellationToken);

        var groups = await db.RoundRobinGroups.AsNoTracking()
            .Where(g => g.RoundRobinId == roundRobinId)
            .OrderBy(g => g.SortOrder)
            .Select(g => new { g.GroupId, g.Group!.Name })
            .ToListAsync(cancellationToken);

        List<RoundRobinBreak> breaks = await db.RoundRobinBreaks.AsNoTracking()
            .Where(b => b.RoundRobinId == roundRobinId && b.AfterSession < roundRobin.SessionCount)
            .ToListAsync(cancellationToken);

        IReadOnlyList<IReadOnlyList<Guid?>> cells = Rotation.Compute(
            [.. stations.Select(s => s.SectionId)], groups.Count, roundRobin.SessionCount);

        return Results.Ok(new RoundRobinGridResponse(
            Rotation.Sessions(roundRobin.StartsAt, roundRobin.SessionMinutes, roundRobin.ChangeoverMinutes, roundRobin.SessionCount, breaks),
            stations,
            [.. groups.Select((g, index) => new GridRow(g.GroupId, g.Name, cells[index]))]));
    }
}
