using System.Net;
using VirtualLeadersGuide.Api.Readiness;

namespace VirtualLeadersGuide.Api.Tests;

public class InternalReadinessShould : IAsyncLifetime
{
    private ApiWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task ReturnOk_WhenTheDatabaseAcceptsAConnection()
    {
        using HttpClient client = _factory.CreateAuthenticatedClient();

        HttpResponseMessage response = await client.GetAsync(InternalReadinessEndpoints.Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ReturnUnauthorized_WhenXInternalKeyHeaderIsMissing()
    {
        using HttpClient client = _factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(InternalReadinessEndpoints.Path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
