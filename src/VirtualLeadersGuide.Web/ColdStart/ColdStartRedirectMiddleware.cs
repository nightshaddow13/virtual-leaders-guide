using System.Diagnostics;

namespace VirtualLeadersGuide.Web.ColdStart;

/// <summary>
/// Sends a request that failed because Api or the database is still waking up to the static waking-up page,
/// and rethrows every other failure to the normal error handling.
/// </summary>
/// <remarks>
/// A middleware rather than an <c>IExceptionHandler</c> so it behaves the same in every environment: the
/// exception handler is only registered outside Development. See ADR-0084.
/// </remarks>
public sealed class ColdStartRedirectMiddleware(RequestDelegate next, ILogger<ColdStartRedirectMiddleware> logger)
{
    /// <summary>The static page the visitor is sent to.</summary>
    public const string WakingUpPath = "/waking-up.html";

    /// <summary>Runs the rest of the pipeline, redirecting a cold-start failure that escapes it.</summary>
    /// <param name="context">The current request.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex) when (
            !context.Response.HasStarted
            && !context.RequestAborted.IsCancellationRequested
            && ColdStartClassifier.IsColdStart(ex))
        {
            logger.LogWarning(ex, "Cold start suspected on {Path}; redirecting to the waking-up page.", context.Request.Path);

            string returnUrl = $"{context.Request.PathBase}{context.Request.Path}{context.Request.QueryString}";
            string requestId = Activity.Current?.Id ?? context.TraceIdentifier;

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status303SeeOther;
            context.Response.Headers.Location =
                $"{WakingUpPath}?returnUrl={Uri.EscapeDataString(returnUrl)}&requestId={Uri.EscapeDataString(requestId)}";
        }
    }
}
