using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.JsonApi;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>
/// The request, send and read plumbing shared by the clients over a Round Robin's Api resources -
/// <see cref="ApiRoundRobinClient"/>, <see cref="ApiRoundRobinStationClient"/>, <see cref="ApiRoundRobinGroupClient"/>
/// and <see cref="ApiRoundRobinGridClient"/> - so each holds only its own paths, outcomes and DTO mapping.
/// </summary>
/// <remarks>
/// Every failure the caller didn't plan for surfaces as <see cref="RoundRobinDataUnavailableException"/>, the one
/// exception these clients' callers handle.
/// </remarks>
internal static class RoundRobinApi
{
    /// <summary>The JSON:API media type, sent as both <c>Accept</c> and <c>Content-Type</c>.</summary>
    public const string JsonApiMediaType = "application/vnd.api+json";

    /// <summary>Web-default casing, and null members left off the wire so an update names only what it changes.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>A bodiless request for <paramref name="uri"/>.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="uri">The Api path.</param>
    /// <returns>The request, asking for JSON:API.</returns>
    public static HttpRequestMessage NewRequest(HttpMethod method, string uri) =>
        NewRequest<object>(method, uri, null);

    /// <summary>A request for <paramref name="uri"/> carrying <paramref name="body"/> as JSON:API, when there is one.</summary>
    /// <typeparam name="TBody">The document type.</typeparam>
    /// <param name="method">The HTTP method.</param>
    /// <param name="uri">The Api path.</param>
    /// <param name="body">The document to send, or <see langword="null"/> for none.</param>
    /// <returns>The request, asking for JSON:API.</returns>
    public static HttpRequestMessage NewRequest<TBody>(HttpMethod method, string uri, TBody? body)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonApiMediaType));

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        }

        return request;
    }

    /// <summary>Sends <paramref name="request"/> through <paramref name="apiClient"/>.</summary>
    /// <param name="apiClient">The authenticated Api client.</param>
    /// <param name="request">The request to send.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>The response.</returns>
    /// <exception cref="RoundRobinDataUnavailableException">The Api is unreachable.</exception>
    public static async Task<HttpResponseMessage> SendAsync(
        InternalApiClient apiClient, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await apiClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is not AuthorizationDataUnavailableException && !cancellationToken.IsCancellationRequested)
        {
            throw new RoundRobinDataUnavailableException("The Round Robin store (Api) is unreachable.", ex);
        }
    }

    /// <summary>Throws unless <paramref name="response"/> has one of the <paramref name="expected"/> statuses.</summary>
    /// <param name="response">The Api's response.</param>
    /// <param name="expected">The statuses the caller handles.</param>
    /// <exception cref="RoundRobinDataUnavailableException">The status is none of them.</exception>
    public static void EnsureExpectedStatus(HttpResponseMessage response, params ReadOnlySpan<HttpStatusCode> expected)
    {
        if (!expected.Contains(response.StatusCode))
        {
            throw Unexpected(response);
        }
    }

    /// <summary>The exception for a status the caller didn't plan for.</summary>
    /// <param name="response">The Api's response.</param>
    /// <returns>The exception to throw.</returns>
    public static RoundRobinDataUnavailableException Unexpected(HttpResponseMessage response) =>
        new($"The Round Robin store (Api) returned an unexpected {(int)response.StatusCode} response.",
            ApiFailure.Unexpected(response));

    /// <summary>Reads <paramref name="response"/>'s body as <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The document type.</typeparam>
    /// <param name="response">The Api's response.</param>
    /// <param name="cancellationToken">Propagated to the underlying read.</param>
    /// <returns>The document.</returns>
    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken))!;
}
