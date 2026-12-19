namespace VirtualLeadersGuide.Web.Groups;

/// <summary>Outcomes <see cref="ApiGroupClient"/>'s writes distinguish.</summary>
public enum GroupWriteOutcome
{
    /// <summary>The write was applied.</summary>
    Success,

    /// <summary>The caller isn't an Admin or a Director assigned to the Event (ADR-0082).</summary>
    Forbidden,

    /// <summary>The Group being changed no longer exists, e.g. it was deleted since the page loaded.</summary>
    NotFound,

    /// <summary>Another Group on the Event already has this Name, ignoring case.</summary>
    Conflict,

    /// <summary>Api rejected the request as invalid: an unknown Event, or a Name it won't accept (the client's pointers say which).</summary>
    Invalid
}
