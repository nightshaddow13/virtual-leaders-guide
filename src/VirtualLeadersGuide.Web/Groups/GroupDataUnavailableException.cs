namespace VirtualLeadersGuide.Web.Groups;

/// <summary>
/// Thrown when a call to Api's <c>/api/groups</c> resource fails at the transport level, or returns a status
/// <see cref="ApiGroupClient"/> doesn't otherwise handle.
/// </summary>
/// <param name="message">What failed.</param>
/// <param name="innerException">The underlying failure.</param>
public sealed class GroupDataUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);
