namespace VirtualLeadersGuide.Web.Groups;

/// <summary>Outcomes <see cref="ApiGroupClient.ListAsync"/> distinguishes.</summary>
public enum GroupReadOutcome
{
    /// <summary>The Groups were read.</summary>
    Success,

    /// <summary>The caller isn't an Admin or a Director assigned to the Event (ADR-0082).</summary>
    Forbidden
}
