namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>
/// Outcomes the writes of <see cref="ApiRoundRobinStationClient"/> and <see cref="ApiRoundRobinGroupClient"/>
/// distinguish (P7-9, #153; P7-10, #154) - which of a Round Robin's Sections or Groups take part, added and removed.
/// </summary>
public enum ParticipationWriteOutcome
{
    /// <summary>Added or removed.</summary>
    Success,

    /// <summary>The caller may not write to this Event's Round Robins.</summary>
    Forbidden,

    /// <summary>What was added can't take part here (422): it is gone, or isn't one this Round Robin may use, or the Round Robin is gone.</summary>
    Invalid,

    /// <summary>What was added already takes part in this Round Robin, or another add took its place (409).</summary>
    AlreadyTakingPart
}
