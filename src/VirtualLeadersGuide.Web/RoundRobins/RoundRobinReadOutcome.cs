namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Outcomes <see cref="ApiRoundRobinClient.GetAsync"/> distinguishes.</summary>
public enum RoundRobinReadOutcome
{
    /// <summary>Read.</summary>
    Success,

    /// <summary>Outside the caller's access - indistinguishable, to them, from "no such Round Robin" (ADR-0031's posture).</summary>
    Forbidden,

    /// <summary>An Admin asked for an id that doesn't exist.</summary>
    NotFound
}
