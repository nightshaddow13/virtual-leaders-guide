using System.Net;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.JsonApi;
using static VirtualLeadersGuide.Web.RoundRobins.RoundRobinApi;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Thin HTTP client over Api's <c>/api/roundRobinGroups</c> - which Groups take part in a Round Robin (P7-10, #154).</summary>
/// <remarks>
/// Mirrors <see cref="ApiRoundRobinStationClient"/>'s shape: typed outcomes for the expected non-2xx responses and
/// <see cref="RoundRobinDataUnavailableException"/> for everything else. Unlike Stations, which load with the Event's
/// tree, a Round Robin's participating Groups are read here, because nothing outside the Round Robin page needs them.
/// </remarks>
public sealed class ApiRoundRobinGroupClient(InternalApiClient apiClient)
{
    private const string GroupsPath = "/api/roundRobinGroups";
    private const string ResourceType = "roundRobinGroups";

    /// <summary>The page size <see cref="ListAsync"/> asks for, since JsonApiDotNetCore returns only 10 rows when none is given.</summary>
    private const int MaxFetch = 9999;

    /// <summary>Lists the Groups taking part in a Round Robin, in the order they were added.</summary>
    /// <param name="roundRobinId">The Round Robin.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="RoundRobinReadOutcome.Success"/> with the rows ordered by <see cref="RoundRobinGroupDto.SortOrder"/>, or
    /// <see cref="RoundRobinReadOutcome.Forbidden"/> with none.
    /// </returns>
    /// <exception cref="RoundRobinDataUnavailableException">Api is unreachable or answered with an unexpected status.</exception>
    public async Task<(RoundRobinReadOutcome Outcome, IReadOnlyList<RoundRobinGroupDto> Groups)> ListAsync(
        Guid roundRobinId, CancellationToken cancellationToken)
    {
        string filter = Uri.EscapeDataString($"equals(roundRobinId,'{roundRobinId}')");
        using var request = NewRequest(HttpMethod.Get, $"{GroupsPath}?filter={filter}&sort=sortOrder&page[size]={MaxFetch}");
        using HttpResponseMessage response = await SendAsync(apiClient, request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return (RoundRobinReadOutcome.Forbidden, []);
        }

        EnsureExpectedStatus(response, HttpStatusCode.OK);
        var document = await ReadAsync<TierCollectionDocument<RoundRobinGroupAttributesDto>>(response, cancellationToken);
        return (RoundRobinReadOutcome.Success, [.. document.Data.Select(ToDto)]);
    }

    /// <summary>Makes <paramref name="groupId"/> take part in <paramref name="roundRobinId"/>, last in its order.</summary>
    /// <param name="roundRobinId">The Round Robin.</param>
    /// <param name="groupId">The Group to add.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="ParticipationWriteOutcome.Success"/> with the created row; <see cref="ParticipationWriteOutcome.Forbidden"/>;
    /// <see cref="ParticipationWriteOutcome.Invalid"/> when the Group can't take part here (or the Round Robin is gone); or
    /// <see cref="ParticipationWriteOutcome.AlreadyTakingPart"/>.
    /// </returns>
    public async Task<(ParticipationWriteOutcome Outcome, RoundRobinGroupDto? Group)> AddAsync(
        Guid roundRobinId, Guid groupId, CancellationToken cancellationToken)
    {
        var body = new TierDocument<RoundRobinGroupAttributesDto>
        {
            Data = new TierResourceObject<RoundRobinGroupAttributesDto>
            {
                Type = ResourceType,
                Attributes = new RoundRobinGroupAttributesDto { RoundRobinId = roundRobinId, GroupId = groupId }
            }
        };
        using var request = NewRequest(HttpMethod.Post, GroupsPath, body);
        using HttpResponseMessage response = await SendAsync(apiClient, request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (ParticipationWriteOutcome.Forbidden, null);
            case HttpStatusCode.UnprocessableEntity:
                return (ParticipationWriteOutcome.Invalid, null);
            case HttpStatusCode.Conflict:
                string? code = await ErrorDocument.ReadCodeAsync(response, JsonOptions, cancellationToken);
                return code == PlacementErrorCodes.RoundRobinGroupDuplicate
                    ? (ParticipationWriteOutcome.AlreadyTakingPart, null)
                    : throw Unexpected(response);
        }

        EnsureExpectedStatus(response, HttpStatusCode.Created);
        var created = await ReadAsync<TierDocument<RoundRobinGroupAttributesDto>>(response, cancellationToken);
        return (ParticipationWriteOutcome.Success, ToDto(created.Data));
    }

    /// <summary>Takes a Group out of a Round Robin. The Group itself is untouched.</summary>
    /// <param name="id">The participation row's id.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="ParticipationWriteOutcome.Success"/> - a 404 counts too, since a row that is already gone is the outcome
    /// the caller wanted - or <see cref="ParticipationWriteOutcome.Forbidden"/>.
    /// </returns>
    public async Task<ParticipationWriteOutcome> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Delete, $"{GroupsPath}/{id}");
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

    private static RoundRobinGroupDto ToDto(TierResourceObject<RoundRobinGroupAttributesDto> resource) => new()
    {
        Id = Guid.Parse(resource.Id!),
        RoundRobinId = resource.Attributes!.RoundRobinId!.Value,
        GroupId = resource.Attributes.GroupId!.Value,
        SortOrder = resource.Attributes.SortOrder!.Value
    };
}
