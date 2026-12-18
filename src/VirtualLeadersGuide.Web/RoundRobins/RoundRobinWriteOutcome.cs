namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>Outcomes <see cref="ApiRoundRobinClient.CreateAsync"/> and <see cref="ApiRoundRobinClient.UpdateAsync"/> distinguish.</summary>
public enum RoundRobinWriteOutcome
{
    /// <summary>Created or updated.</summary>
    Success,

    /// <summary>The caller may not write to this Event's Round Robins.</summary>
    Forbidden,

    /// <summary>A value was refused (422); the offending JSON pointers come back alongside.</summary>
    Invalid,

    /// <summary>The screen holds an InfoPage (409 <c>slot-has-infopage</c>).</summary>
    SlotHasInfoPage,

    /// <summary>The screen already has its one Round Robin (409 <c>round-robin-exists</c>).</summary>
    AlreadyExists,

    /// <summary>The Round Robin being updated no longer exists (404) - someone deleted it.</summary>
    NotFound
}
