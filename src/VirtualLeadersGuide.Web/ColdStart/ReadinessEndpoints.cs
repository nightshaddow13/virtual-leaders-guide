namespace VirtualLeadersGuide.Web.ColdStart;

/// <summary>The public <c>/ready</c> check the waking-up page polls.</summary>
/// <remarks>
/// Probes Web → Api → SQL through Api's <c>/internal/ready</c>, so it only reports ready once the whole chain
/// answers. Anonymous and unguarded on purpose; see ADR-0084.
/// </remarks>
public static class ReadinessEndpoints
{
    /// <summary>The route the waking-up page polls.</summary>
    public const string Path = "/ready";

    /// <summary>The Api route this endpoint probes.</summary>
    public const string ApiPath = "/internal/ready";

    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Maps <c>GET /ready</c>: 200 when Api and its database answer, otherwise 503, with no body.</summary>
    /// <param name="app">The endpoint builder.</param>
    public static IEndpointRouteBuilder MapReadiness(this IEndpointRouteBuilder app)
    {
        app.MapGet(Path, ProbeAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> ProbeAsync(
        IHttpClientFactory httpClientFactory, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProbeTimeout);

        try
        {
            HttpClient client = httpClientFactory.CreateClient("Api");
            using HttpResponseMessage response = await client.GetAsync(ApiPath, timeout.Token);
            return response.IsSuccessStatusCode
                ? Results.StatusCode(StatusCodes.Status200OK)
                : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
