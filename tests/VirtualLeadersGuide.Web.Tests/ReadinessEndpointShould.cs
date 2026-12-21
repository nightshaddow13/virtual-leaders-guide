using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>
/// Boots Web the same way <see cref="SignInShould"/> does (the blob connection-string environment variable, file
/// system Data Protection keys), with the <c>"Api"</c> client's transport swapped for a stub per test.
/// </remarks>
public class ReadinessEndpointShould : IDisposable
{
    private readonly string _keysDirectory = Path.Combine(Path.GetTempPath(), "vlg-web-ready-keys-" + Guid.NewGuid());
    private WebApplicationFactory<Program>? _factory;

    [Fact]
    public async Task ReturnOk_WhenApiIsReady()
    {
        HttpResponseMessage response = await GetReadyAsync(StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ReturnServiceUnavailable_WhenApiIsNotReady()
    {
        HttpResponseMessage response = await GetReadyAsync(
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.ServiceUnavailable));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task ReturnServiceUnavailable_WhenApiCannotBeReached()
    {
        HttpResponseMessage response = await GetReadyAsync(
            StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("simulated Api outage")));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task NeverCacheTheAnswer_WhenAnonymous()
    {
        HttpResponseMessage response = await GetReadyAsync(StubHttpMessageHandler.RespondingWith(HttpStatusCode.OK));

        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    private async Task<HttpResponseMessage> GetReadyAsync(StubHttpMessageHandler api)
    {
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__blobs",
            "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;" +
            "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;" +
            "BlobEndpoint=http://127.0.0.1:10000/devstoreaccount1;");

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddHttpClient("Api").ConfigurePrimaryHttpMessageHandler(() => api);
                services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(_keysDirectory));
            }));

        _ = _factory.Services;

        using HttpClient client = _factory.CreateClient();
        return await client.GetAsync("/ready");
    }

    public void Dispose()
    {
        _factory?.Dispose();
        Environment.SetEnvironmentVariable("ConnectionStrings__blobs", null);

        if (Directory.Exists(_keysDirectory))
        {
            Directory.Delete(_keysDirectory, recursive: true);
        }
    }
}
