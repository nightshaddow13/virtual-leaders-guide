using System.Net;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.JsonApi;
using static VirtualLeadersGuide.Web.RoundRobins.RoundRobinApi;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Thin HTTP client over Api's <c>/api/roundRobinBreaks</c> resource (P7-18, #247).</summary>
/// <remarks>
/// Mirrors <see cref="ApiRoundRobinStationClient"/>'s shape: typed outcomes for the expected non-2xx responses and
/// <see cref="RoundRobinDataUnavailableException"/> for everything else. Read and add only; editing and removing a
/// saved Break arrive with P7-19 (#248).
/// </remarks>
public sealed class ApiRoundRobinBreakClient(InternalApiClient apiClient)
{
    private const string BreaksPath = "/api/roundRobinBreaks";
    private const string ResourceType = "roundRobinBreaks";

    /// <summary>Reads one Round Robin's Breaks, in Session order.</summary>
    /// <param name="roundRobinId">The Round Robin.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>The Breaks, earliest first; empty when it has none or the caller may not read them.</returns>
    public async Task<IReadOnlyList<RoundRobinBreakDto>> ListAsync(Guid roundRobinId, CancellationToken cancellationToken)
    {
        using var request = NewRequest(
            HttpMethod.Get, $"{BreaksPath}?filter=equals(roundRobinId,'{roundRobinId}')&sort=afterSession&page[size]=9999");
        using HttpResponseMessage response = await SendAsync(apiClient, request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return [];
        }

        EnsureExpectedStatus(response, HttpStatusCode.OK);
        var document = await ReadAsync<TierCollectionDocument<RoundRobinBreakAttributesDto>>(response, cancellationToken);
        return [.. document.Data.Select(ToDto)];
    }

    /// <summary>Adds a Break after a Session of <paramref name="roundRobinId"/>.</summary>
    /// <param name="roundRobinId">The Round Robin.</param>
    /// <param name="afterSession">The Session it follows.</param>
    /// <param name="minutes">How long it lasts.</param>
    /// <param name="label">What it is called; blank is stored as none.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="RoundRobinBreakWriteOutcome.Success"/> with the created Break; <see cref="RoundRobinBreakWriteOutcome.Forbidden"/>;
    /// <see cref="RoundRobinBreakWriteOutcome.Invalid"/> with the Api's message for each offending field; or
    /// <see cref="RoundRobinBreakWriteOutcome.AlreadyExists"/>.
    /// </returns>
    public async Task<(RoundRobinBreakWriteOutcome Outcome, RoundRobinBreakDto? Break, IReadOnlyList<FormError> Errors)> AddAsync(
        Guid roundRobinId, int afterSession, int minutes, string? label, CancellationToken cancellationToken)
    {
        var body = new TierDocument<RoundRobinBreakAttributesDto>
        {
            Data = new TierResourceObject<RoundRobinBreakAttributesDto>
            {
                Type = ResourceType,
                Attributes = new RoundRobinBreakAttributesDto
                {
                    RoundRobinId = roundRobinId,
                    AfterSession = afterSession,
                    Minutes = minutes,
                    Label = string.IsNullOrWhiteSpace(label) ? null : label.Trim()
                }
            }
        };
        using var request = NewRequest(HttpMethod.Post, BreaksPath, body);
        using HttpResponseMessage response = await SendAsync(apiClient, request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (RoundRobinBreakWriteOutcome.Forbidden, null, []);
            case HttpStatusCode.UnprocessableEntity:
                return (RoundRobinBreakWriteOutcome.Invalid, null,
                    await ApiRoundRobinClient.ReadFieldErrorsAsync(response, cancellationToken));
            case HttpStatusCode.Conflict:
                string? code = await ErrorDocument.ReadCodeAsync(response, JsonOptions, cancellationToken);
                return code == PlacementErrorCodes.BreakExists
                    ? (RoundRobinBreakWriteOutcome.AlreadyExists, null, [])
                    : throw Unexpected(response);
        }

        EnsureExpectedStatus(response, HttpStatusCode.Created);
        var created = await ReadAsync<TierDocument<RoundRobinBreakAttributesDto>>(response, cancellationToken);
        return (RoundRobinBreakWriteOutcome.Success, ToDto(created.Data), []);
    }

    private static RoundRobinBreakDto ToDto(TierResourceObject<RoundRobinBreakAttributesDto> resource) => new()
    {
        Id = Guid.Parse(resource.Id!),
        RoundRobinId = resource.Attributes!.RoundRobinId!.Value,
        AfterSession = resource.Attributes.AfterSession!.Value,
        Minutes = resource.Attributes.Minutes!.Value,
        Label = resource.Attributes.Label
    };
}
