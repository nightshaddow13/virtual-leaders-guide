namespace VirtualLeadersGuide.Web;

/// <summary>Builds the exception an Api client wraps when Api answers with a status it doesn't handle.</summary>
/// <remarks>
/// Keeps the status code on the exception so <c>ColdStartClassifier</c> can tell a 502/503/504 (Api still
/// waking) from a real 500. Every client's <c>EnsureExpectedStatus</c> goes through here; see ADR-0084.
/// </remarks>
public static class ApiFailure
{
    /// <summary>An <see cref="HttpRequestException"/> carrying <paramref name="response"/>'s status code.</summary>
    /// <param name="response">The unexpected response.</param>
    public static HttpRequestException Unexpected(HttpResponseMessage response) =>
        new(response.ReasonPhrase, null, response.StatusCode);
}
