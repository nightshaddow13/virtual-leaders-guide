using System.Net;
using VirtualLeadersGuide.Web.Identity;
using static VirtualLeadersGuide.Web.RoundRobins.RoundRobinApi;

namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Thin HTTP client over Api's <c>/api/roundRobinGrids/{id}</c> - a Round Robin's computed rotation (VLG1-7-11, #155).</summary>
/// <remarks>
/// Mirrors <see cref="ApiRoundRobinGroupClient"/>'s shape: typed outcomes for the expected non-2xx responses and
/// <see cref="RoundRobinDataUnavailableException"/> for everything else. Plain JSON rather than JSON:API, since the grid
/// is computed on every read and never stored (ADR-0086).
/// </remarks>
public sealed class ApiRoundRobinGridClient(InternalApiClient apiClient)
{
    private const string GridsPath = "/api/roundRobinGrids";

    /// <summary>Reads a Round Robin's grid as it stands now.</summary>
    /// <param name="roundRobinId">The Round Robin.</param>
    /// <param name="cancellationToken">Propagated to the underlying HTTP call.</param>
    /// <returns>
    /// <see cref="RoundRobinReadOutcome.Success"/> with the grid, <see cref="RoundRobinReadOutcome.Forbidden"/>, or
    /// <see cref="RoundRobinReadOutcome.NotFound"/>, with no grid.
    /// </returns>
    /// <exception cref="RoundRobinDataUnavailableException">Api is unreachable or answered with an unexpected status.</exception>
    public async Task<(RoundRobinReadOutcome Outcome, RoundRobinGridDto? Grid)> GetAsync(
        Guid roundRobinId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{GridsPath}/{roundRobinId}");
        using HttpResponseMessage response = await SendAsync(apiClient, request, cancellationToken);

        switch (response.StatusCode)
        {
            case HttpStatusCode.Forbidden:
                return (RoundRobinReadOutcome.Forbidden, null);
            case HttpStatusCode.NotFound:
                return (RoundRobinReadOutcome.NotFound, null);
        }

        EnsureExpectedStatus(response, HttpStatusCode.OK);
        return (RoundRobinReadOutcome.Success, await ReadAsync<RoundRobinGridDto>(response, cancellationToken));
    }
}
