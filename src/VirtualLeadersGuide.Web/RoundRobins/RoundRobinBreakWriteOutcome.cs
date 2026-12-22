namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Outcomes <see cref="ApiRoundRobinBreakClient"/>'s writes distinguish (P7-18, #247; VLG-1-7-19, #248).</summary>
public enum RoundRobinBreakWriteOutcome
{
    /// <summary>Added or changed.</summary>
    Success,

    /// <summary>The caller may not write to this Event's Round Robins.</summary>
    Forbidden,

    /// <summary>A value was refused (422): see the field errors. Also the Round Robin being gone.</summary>
    Invalid,

    /// <summary>The Round Robin already has a Break after that Session (409 <c>break-exists</c>).</summary>
    AlreadyExists,

    /// <summary>The Break being changed is gone - someone else removed it (404).</summary>
    NotFound
}
