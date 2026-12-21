using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.JsonApi;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Thin HTTP client over Api's <c>/api/roundRobinStations</c> writes (P7-9, #153).</summary>
/// <remarks>
/// Mirrors <see cref="ApiRoundRobinClient"/>'s shape: typed outcomes for the expected non-2xx responses and
/// <see cref="RoundRobinDataUnavailableException"/> for everything else. Writes only - the Event's Stations are read
/// with the rest of its tree, <see cref="ApiPlacementClient.GetTreeForEventAsync"/>.
/// </remarks>
public sealed class ApiRoundRobinStationClient(InternalApiClient apiClient)
{
    private const string JsonApiMediaType = "application/vnd.api+json";
    private const string StationsPath = "/api/roundRobinStations";
    private const string ResourceType = "roundRobinStations";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Makes <paramref name="sectionId"/> a Station of <paramref name="roundRobinId"/>, last in its order.</summary>
    /// <param name="roundRobinId">The Round Robin.</param>
    /// <param name="sectionId">The Section to add.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="RoundRobinStationWriteOutcome.Success"/> with the created Station;
    /// <see cref="RoundRobinStationWriteOutcome.Forbidden"/>; <see cref="RoundRobinStationWriteOutcome.Invalid"/> when
    /// the Section can't be a Station on this screen (or the Round Robin is gone); or
    /// <see cref="RoundRobinStationWriteOutcome.AlreadyStation"/>.
    /// </returns>
    public async Task<(RoundRobinStationWriteOutcome Outcome, RoundRobinStationDto? Station)> AddAsync(
        Guid roundRobinId, Guid sectionId, CancellationToken cancellationToken)
    {
        var body = new TierDocument<RoundRobinStationAttributesDto>
        {
            Data = new TierResourceObject<RoundRobinStationAttributesDto>
            {
                Type = ResourceType,
                Attributes = new RoundRobinStationAttributesDto { RoundRobinId = roundRobinId, SectionId = sectionId }
            }
        };
        using var request = NewRequest(HttpMethod.Post, StationsPath, body);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (RoundRobinStationWriteOutcome.Forbidden, null);
            case HttpStatusCode.UnprocessableEntity:
                return (RoundRobinStationWriteOutcome.Invalid, null);
            case HttpStatusCode.Conflict:
                string? code = await ErrorDocument.ReadCodeAsync(response, JsonOptions, cancellationToken);
                return code == PlacementErrorCodes.StationDuplicate
                    ? (RoundRobinStationWriteOutcome.AlreadyStation, null)
                    : throw Unexpected(response);
        }

        EnsureExpectedStatus(response, HttpStatusCode.Created);
        var created = await ReadAsync<TierDocument<RoundRobinStationAttributesDto>>(response, cancellationToken);
        return (RoundRobinStationWriteOutcome.Success, ToDto(created.Data));
    }

    /// <summary>Removes a Station. The Section itself, and its Activities, are untouched.</summary>
    /// <param name="id">The Station row's id.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="RoundRobinStationWriteOutcome.Success"/> - a 404 counts too, since a Station that is already gone is
    /// the outcome the caller wanted - or <see cref="RoundRobinStationWriteOutcome.Forbidden"/>.
    /// </returns>
    public async Task<RoundRobinStationWriteOutcome> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Delete, $"{StationsPath}/{id}");
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return RoundRobinStationWriteOutcome.Forbidden;
            case HttpStatusCode.NotFound:
                return RoundRobinStationWriteOutcome.Success;
        }

        EnsureExpectedStatus(response, HttpStatusCode.NoContent);
        return RoundRobinStationWriteOutcome.Success;
    }

    /// <summary>Maps one wire-format resource to a <see cref="RoundRobinStationDto"/> - shared with <see cref="ApiPlacementClient"/>'s tree load.</summary>
    /// <param name="resource">A resource object read from <c>/api/roundRobinStations</c>.</param>
    /// <returns>The DTO.</returns>
    internal static RoundRobinStationDto ToDto(TierResourceObject<RoundRobinStationAttributesDto> resource) => new()
    {
        Id = Guid.Parse(resource.Id!),
        RoundRobinId = resource.Attributes!.RoundRobinId!.Value,
        SectionId = resource.Attributes.SectionId!.Value,
        SortOrder = resource.Attributes.SortOrder!.Value
    };

    private static HttpRequestMessage NewRequest(HttpMethod method, string uri) =>
        NewRequest<object>(method, uri, null);

    private static HttpRequestMessage NewRequest<TBody>(HttpMethod method, string uri, TBody? body)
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

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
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

    private static void EnsureExpectedStatus(HttpResponseMessage response, params ReadOnlySpan<HttpStatusCode> expected)
    {
        if (!expected.Contains(response.StatusCode))
        {
            throw Unexpected(response);
        }
    }

    private static RoundRobinDataUnavailableException Unexpected(HttpResponseMessage response) =>
        new($"The Round Robin store (Api) returned an unexpected {(int)response.StatusCode} response.",
            new HttpRequestException(response.ReasonPhrase));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken))!;
}
