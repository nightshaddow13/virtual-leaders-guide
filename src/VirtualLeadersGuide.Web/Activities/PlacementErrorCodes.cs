namespace VirtualLeadersGuide.Web.Activities;

/// <summary>
/// The <c>code</c> values Api puts on a Placement 409 (ADR-0047's amendment) - mirrors Api's
/// <c>PlacementErrors</c>, which can't be shared across the project boundary.
/// </summary>
internal static class PlacementErrorCodes
{
    /// <summary>An Activity was placed on a screen an InfoPage fills.</summary>
    public const string SlotHasInfoPage = "slot-has-infopage";

    /// <summary>An InfoPage was placed on a screen that shows Activities.</summary>
    public const string SlotHasActivities = "slot-has-activities";

    /// <summary>An InfoPage was placed on a screen another InfoPage fills.</summary>
    public const string SlotHasOtherInfoPage = "slot-has-other-infopage";

    /// <summary>The InfoPage already has its one Placement.</summary>
    public const string InfoPageAlreadyPlaced = "infopage-already-placed";

    /// <summary>A Round Robin was created on a screen that already has one (P7-6, #150).</summary>
    public const string RoundRobinExists = "round-robin-exists";

    /// <summary>A Section was added as a Station of a Round Robin it already takes part in (P7-9, #153).</summary>
    public const string StationDuplicate = "station-duplicate";

    /// <summary>A Break was added after a Session that already has one (P7-18, #247).</summary>
    public const string BreakExists = "break-exists";

    /// <summary>A Group was added to a Round Robin it already takes part in (P7-10, #154).</summary>
    public const string RoundRobinGroupDuplicate = "round-robin-group-duplicate";
}
