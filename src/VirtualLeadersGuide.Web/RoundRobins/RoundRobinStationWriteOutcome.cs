namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Outcomes <see cref="ApiRoundRobinStationClient"/>'s writes distinguish (P7-9, #153).</summary>
public enum RoundRobinStationWriteOutcome
{
    /// <summary>Added or removed.</summary>
    Success,

    /// <summary>The caller may not write to this Event's Round Robins.</summary>
    Forbidden,

    /// <summary>The Section can't be a Station here (422): it is gone, or not on this screen, or the Round Robin is gone.</summary>
    Invalid,

    /// <summary>The Section is already a Station of this Round Robin (409 <c>station-duplicate</c>).</summary>
    AlreadyStation
}
