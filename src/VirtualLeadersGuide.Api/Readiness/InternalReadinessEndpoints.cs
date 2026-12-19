using VirtualLeadersGuide.Api.Data;

namespace VirtualLeadersGuide.Api.Readiness;

/// <summary>Api's readiness check, probed by Web's public <c>/ready</c>.</summary>
/// <remarks>
/// Gated by the same <c>X-Internal-Key</c> fallback policy as every other Api endpoint (ADR-0015). Opening a
/// database connection is the point: it wakes a paused serverless database. See ADR-0084.
/// </remarks>
public static class InternalReadinessEndpoints
{
    /// <summary>The route Web probes.</summary>
    public const string Path = "/internal/ready";

    /// <summary>Maps <c>GET /internal/ready</c>: 200 when the database accepts a connection, otherwise 503.</summary>
    /// <param name="app">The endpoint builder.</param>
    public static IEndpointRouteBuilder MapInternalReadiness(this IEndpointRouteBuilder app)
    {
        app.MapGet(Path, async (VirtualLeadersGuideDbContext db, CancellationToken cancellationToken) =>
        {
            try
            {
                return await db.Database.CanConnectAsync(cancellationToken)
                    ? Results.Ok()
                    : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        });

        return app;
    }
}
