using System.Net;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.JsonApi;
using static VirtualLeadersGuide.Web.RoundRobins.RoundRobinApi;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Thin HTTP client over Api's <c>/api/roundRobinStations</c> writes (P7-9, #153).</summary>
/// <remarks>
/// Mirrors <see cref="ApiRoundRobinClient"/>'s shape: typed outcomes for the expected non-2xx responses and
/// <see cref="RoundRobinDataUnavailableException"/> for everything else. Writes only - the Event's Stations are read
/// with the rest of its tree, <see cref="ApiPlacementClient.GetTreeForEventAsync"/>.
/// </remarks>
public sealed class ApiRoundRobinStationClient(InternalApiClient apiClient)
{
    private const string StationsPath = "/api/roundRobinStations";
    private const string ResourceType = "roundRobinStations";

    /// <summary>Makes <paramref name="sectionId"/> a Station of <paramref name="roundRobinId"/>, last in its order.</summary>
    /// <param name="roundRobinId">The Round Robin.</param>
    /// <param name="sectionId">The Section to add.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="ParticipationWriteOutcome.Success"/> with the created Station;
    /// <see cref="ParticipationWriteOutcome.Forbidden"/>; <see cref="ParticipationWriteOutcome.Invalid"/> when
    /// the Section can't be a Station on this screen (or the Round Robin is gone); or
    /// <see cref="ParticipationWriteOutcome.AlreadyTakingPart"/>.
    /// </returns>
    public async Task<(ParticipationWriteOutcome Outcome, RoundRobinStationDto? Station)> AddAsync(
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
        using HttpResponseMessage response = await SendAsync(apiClient, request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (ParticipationWriteOutcome.Forbidden, null);
            case HttpStatusCode.UnprocessableEntity:
                return (ParticipationWriteOutcome.Invalid, null);
            case HttpStatusCode.Conflict:
                string? code = await ErrorDocument.ReadCodeAsync(response, JsonOptions, cancellationToken);
                return code == PlacementErrorCodes.StationDuplicate
                    ? (ParticipationWriteOutcome.AlreadyTakingPart, null)
                    : throw Unexpected(response);
        }

        EnsureExpectedStatus(response, HttpStatusCode.Created);
        var created = await ReadAsync<TierDocument<RoundRobinStationAttributesDto>>(response, cancellationToken);
        return (ParticipationWriteOutcome.Success, ToDto(created.Data));
    }

    /// <summary>Removes a Station. The Section itself, and its Activities, are untouched.</summary>
    /// <param name="id">The Station row's id.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="ParticipationWriteOutcome.Success"/> - a 404 counts too, since a Station that is already gone is
    /// the outcome the caller wanted - or <see cref="ParticipationWriteOutcome.Forbidden"/>.
    /// </returns>
    public async Task<ParticipationWriteOutcome> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Delete, $"{StationsPath}/{id}");
        using HttpResponseMessage response = await SendAsync(apiClient, request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return ParticipationWriteOutcome.Forbidden;
            case HttpStatusCode.NotFound:
                return ParticipationWriteOutcome.Success;
        }

        EnsureExpectedStatus(response, HttpStatusCode.NoContent);
        return ParticipationWriteOutcome.Success;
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

}
