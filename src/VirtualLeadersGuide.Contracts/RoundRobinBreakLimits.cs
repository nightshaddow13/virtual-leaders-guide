namespace VirtualLeadersGuide.Contracts;

/// <summary>Limits on a Round Robin Break's fields that Api, Web and the database must all agree on (P7-18, #247; ADR-0085).</summary>
/// <remarks>
/// Lives in this project, like <see cref="GroupLimits"/>, so the Api checks, the database constraints and the dialog's own
/// validation can't drift apart.
/// </remarks>
public static class RoundRobinBreakLimits
{
    /// <summary>The shortest a Break may last, in minutes.</summary>
    public const int MinMinutes = 5;

    /// <summary>The longest a Break may last, in minutes.</summary>
    public const int MaxMinutes = 120;

    /// <summary>The most characters a Break's label may hold.</summary>
    public const int MaxLabelLength = 40;

    /// <summary>What a Break with no label is called.</summary>
    public const string DefaultLabel = "Break";
}
