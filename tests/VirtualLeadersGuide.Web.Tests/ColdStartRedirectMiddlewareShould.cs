using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using VirtualLeadersGuide.Web.ColdStart;
using VirtualLeadersGuide.Web.Identity;

namespace VirtualLeadersGuide.Web.Tests;

public class ColdStartRedirectMiddlewareShould
{
    private static readonly IdentityStoreUnavailableException ColdStart =
        new("wrapped", new HttpRequestException("no response"));

    [Fact]
    public async Task RedirectToTheWakingUpPage_WhenAColdStartFailureEscapes()
    {
        var context = NewContext("/Account/Login", "?ReturnUrl=%2Fdashboard");
        var middleware = NewMiddleware(_ => throw ColdStart);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status303SeeOther, context.Response.StatusCode);
        string location = context.Response.Headers.Location.ToString();
        Assert.StartsWith("/waking-up.html?returnUrl=", location);
        Assert.Contains(Uri.EscapeDataString("/Account/Login?ReturnUrl=%2Fdashboard"), location);
        Assert.Contains("&requestId=", location);
    }

    [Fact]
    public async Task RethrowTheFailure_WhenItIsNotAColdStart()
    {
        var context = NewContext("/dashboard", "");
        var middleware = NewMiddleware(_ => throw new InvalidOperationException("bug"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));
    }

    [Fact]
    public async Task RethrowTheFailure_WhenAServerErrorStatusIsWrapped()
    {
        var context = NewContext("/dashboard", "");
        var middleware = NewMiddleware(_ => throw new IdentityStoreUnavailableException(
            "wrapped", new HttpRequestException("error", null, HttpStatusCode.InternalServerError)));

        await Assert.ThrowsAsync<IdentityStoreUnavailableException>(() => middleware.InvokeAsync(context));
    }

    [Fact]
    public async Task RethrowTheFailure_WhenTheResponseHasAlreadyStarted()
    {
        var context = NewContext("/dashboard", "");
        var features = new StartedResponseFeatures();
        context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpResponseFeature>(features);
        var middleware = NewMiddleware(_ => throw ColdStart);

        await Assert.ThrowsAsync<IdentityStoreUnavailableException>(() => middleware.InvokeAsync(context));
    }

    [Fact]
    public async Task RethrowTheFailure_WhenTheVisitorHasGoneAway()
    {
        var context = NewContext("/dashboard", "");
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        context.RequestAborted = aborted.Token;
        var middleware = NewMiddleware(_ => throw ColdStart);

        await Assert.ThrowsAsync<IdentityStoreUnavailableException>(() => middleware.InvokeAsync(context));
    }

    [Fact]
    public async Task PassTheRequestThrough_WhenNothingFails()
    {
        var context = NewContext("/", "");
        var middleware = NewMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    private static DefaultHttpContext NewContext(string path, string query) => new()
    {
        Request = { Path = path, QueryString = new QueryString(query) }
    };

    private static ColdStartRedirectMiddleware NewMiddleware(RequestDelegate next) =>
        new(next, NullLogger<ColdStartRedirectMiddleware>.Instance);

    private sealed class StartedResponseFeatures : Microsoft.AspNetCore.Http.Features.IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = Stream.Null;
        public bool HasStarted => true;
        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }
}
