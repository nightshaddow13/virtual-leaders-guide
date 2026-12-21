using System.Net;
using System.Net.Sockets;
using Polly.CircuitBreaker;
using Polly.Timeout;
using VirtualLeadersGuide.Web.ColdStart;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.Identity;

namespace VirtualLeadersGuide.Web.Tests;

public class ColdStartClassifierShould
{
    public static TheoryData<Exception> ColdStartFailures => new()
    {
        new HttpRequestException("no response"),
        new HttpRequestException("bad gateway", null, HttpStatusCode.BadGateway),
        new HttpRequestException("unavailable", null, HttpStatusCode.ServiceUnavailable),
        new HttpRequestException("gateway timeout", null, HttpStatusCode.GatewayTimeout),
        new TaskCanceledException("timed out"),
        new TimeoutException(),
        new SocketException(),
        new BrokenCircuitException(),
        new IdentityStoreUnavailableException("wrapped", new HttpRequestException("no response")),
        new EventDataUnavailableException(
            "wrapped", new HttpRequestException("unavailable", null, HttpStatusCode.ServiceUnavailable)),
        new IdentityStoreUnavailableException("wrapped", new TaskCanceledException("timed out"))
    };

    public static TheoryData<Exception> RealFailures => new()
    {
        new HttpRequestException("server error", null, HttpStatusCode.InternalServerError),
        new HttpRequestException("bad request", null, HttpStatusCode.BadRequest),
        new InvalidOperationException("bug"),
        new NullReferenceException(),
        new IdentityStoreUnavailableException(
            "wrapped", new HttpRequestException("server error", null, HttpStatusCode.InternalServerError)),
        new EventDataUnavailableException(
            "wrapped", new HttpRequestException("not found", null, HttpStatusCode.NotFound))
    };

    [Theory]
    [MemberData(nameof(ColdStartFailures))]
    public void ReturnTrue_WhenTheFailureLooksLikeAColdStart(Exception exception) =>
        Assert.True(ColdStartClassifier.IsColdStart(exception));

    [Theory]
    [MemberData(nameof(RealFailures))]
    public void ReturnFalse_WhenTheFailureIsARealError(Exception exception) =>
        Assert.False(ColdStartClassifier.IsColdStart(exception));
}
