namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>
/// Thrown when a call to Api's <c>/api/roundRobins</c> resource fails at the transport level, or returns a status
/// <see cref="ApiRoundRobinClient"/> doesn't otherwise handle - never swallowed into an empty result, so a caller
/// fails loudly instead of rendering as if there were no Round Robin.
/// </summary>
public sealed class RoundRobinDataUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);
