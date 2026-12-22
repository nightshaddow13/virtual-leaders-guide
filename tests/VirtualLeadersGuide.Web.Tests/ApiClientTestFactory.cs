using System.Net;
using Microsoft.Extensions.Configuration;
using VirtualLeadersGuide.Identity.Contracts;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.Directors;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.Facilities;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.InfoPages;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>
/// Builds a real <see cref="ApiEventClient"/>/<see cref="ApiDirectorClient"/> over a stubbed
/// <see cref="HttpMessageHandler"/>, for any test that needs one of this app's sealed API clients without a
/// live Api - both clients wrap the same <see cref="InternalApiClient"/>/<see cref="InternalJwtProvider"/>
/// chain, previously built independently (and identically) by <see cref="ApiEventClientShould"/> and
/// <see cref="ApiDirectorClientShould"/>; the bUnit component tests are a third consumer of that same chain.
/// </remarks>
internal static class ApiClientTestFactory
{
    private const string SigningKey = "test-internal-jwt-signing-key-at-least-32-bytes-long";

    public static ApiEventClient CreateEventClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    public static ApiDirectorClient CreateDirectorClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    public static ApiInfoPageClient CreateInfoPageClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    public static ApiActivityClient CreateActivityClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    public static VirtualLeadersGuide.Web.Groups.ApiGroupClient CreateGroupClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    public static ApiPlacementClient CreatePlacementClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    /// <summary>An <see cref="ApiInfoPagePlacementClient"/> answered by <paramref name="apiHandler"/>.</summary>
    /// <param name="apiHandler">Stands in for Api.</param>
    /// <returns>The client under test.</returns>
    public static ApiInfoPagePlacementClient CreateInfoPagePlacementClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    public static ApiRoundRobinClient CreateRoundRobinClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    /// <summary>An <see cref="ApiRoundRobinStationClient"/> answered by <paramref name="apiHandler"/>.</summary>
    /// <param name="apiHandler">Stands in for Api.</param>
    /// <returns>The client under test.</returns>
    public static ApiRoundRobinStationClient CreateRoundRobinStationClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    /// <summary>An <see cref="ApiRoundRobinBreakClient"/> answered by <paramref name="apiHandler"/>.</summary>
    /// <param name="apiHandler">Stands in for Api.</param>
    /// <returns>The client under test.</returns>
    public static ApiRoundRobinBreakClient CreateRoundRobinBreakClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    /// <summary>An <see cref="ApiRoundRobinGroupClient"/> answered by <paramref name="apiHandler"/>.</summary>
    /// <param name="apiHandler">Stands in for Api.</param>
    /// <returns>The client under test.</returns>
    public static ApiRoundRobinGroupClient CreateRoundRobinGroupClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    /// <summary>An <see cref="ApiRoundRobinGridClient"/> answered by <paramref name="apiHandler"/>.</summary>
    /// <param name="apiHandler">Stands in for Api.</param>
    /// <returns>The client under test.</returns>
    public static ApiRoundRobinGridClient CreateRoundRobinGridClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    public static ApiFacilityClient CreateFacilityClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    public static ApiFacilityTypeClient CreateFacilityTypeClient(HttpMessageHandler apiHandler) =>
        new(CreateInternalApiClient(apiHandler));

    private static InternalApiClient CreateInternalApiClient(HttpMessageHandler apiHandler)
    {
        var grantsClient = new ApiRoleGrantClient(new StubHttpClientFactory(
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound)));
        var jwtProvider = new InternalJwtProvider(new FixedAuthenticationStateProvider("user-1"), grantsClient, Configuration());
        return new InternalApiClient(new StubHttpClientFactory(apiHandler), jwtProvider);
    }

    private static IConfiguration Configuration() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            [InternalJwtDefaults.SigningKeyConfigurationKey] = SigningKey
        })
        .Build();
}
