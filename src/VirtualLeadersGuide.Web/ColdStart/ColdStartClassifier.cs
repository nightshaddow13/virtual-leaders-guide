using System.Net;
using System.Net.Sockets;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace VirtualLeadersGuide.Web.ColdStart;

/// <summary>Decides whether an exception means the services behind Web are still waking up.</summary>
/// <remarks>See ADR-0084 for what counts as a cold start and why a 500 never does.</remarks>
public static class ColdStartClassifier
{
    /// <summary>
    /// <see langword="true"/> when <paramref name="exception"/>, or anything in its <c>InnerException</c> chain, is
    /// a transport failure, a timeout, an open circuit, or an Api 502/503/504 response.
    /// </summary>
    /// <param name="exception">The exception that escaped the request pipeline.</param>
    public static bool IsColdStart(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case HttpRequestException { StatusCode: null }:
                case HttpRequestException { StatusCode: HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout }:
                case TimeoutRejectedException:
                case BrokenCircuitException:
                case TimeoutException:
                case TaskCanceledException:
                case SocketException:
                    return true;
                case HttpRequestException:
                    return false;
            }
        }

        return false;
    }
}
