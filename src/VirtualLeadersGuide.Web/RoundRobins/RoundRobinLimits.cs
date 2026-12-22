namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>
/// The ranges a Round Robin's timing numbers may take - mirrors Api's <c>RoundRobin</c> constants, which can't be
/// shared across the project boundary. Change one, change the other, and the paired test cases in
/// <c>RoundRobinsResourceShould</c> and <c>RoundRobinFormModelShould</c>.
/// </summary>
public static class RoundRobinLimits
{
    /// <summary>The fewest Sessions.</summary>
    public const int MinSessionCount = 1;

    /// <summary>The most Sessions - the grid fits this many columns without scrolling.</summary>
    public const int MaxSessionCount = 6;

    /// <summary>The shortest Session, in minutes.</summary>
    public const int MinSessionMinutes = 5;

    /// <summary>The longest Session, in minutes.</summary>
    public const int MaxSessionMinutes = 240;

    /// <summary>The shortest changeover, in minutes. Zero is back to back.</summary>
    public const int MinChangeoverMinutes = 0;

    /// <summary>The longest changeover, in minutes.</summary>
    public const int MaxChangeoverMinutes = 60;

    /// <summary>The longest name.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The Sessions a new Round Robin starts with (wireframe 7c).</summary>
    public const int DefaultSessionCount = 4;

    /// <summary>The Session length a new Round Robin starts with.</summary>
    public const int DefaultSessionMinutes = 40;

    /// <summary>The changeover a new Round Robin starts with.</summary>
    public const int DefaultChangeoverMinutes = 5;

    /// <summary>The shortest Break, in minutes.</summary>
    public const int MinBreakMinutes = 5;

    /// <summary>The longest Break, in minutes.</summary>
    public const int MaxBreakMinutes = 120;

    /// <summary>The longest Break label.</summary>
    public const int MaxBreakLabelLength = 40;

    /// <summary>The length a new Break starts with.</summary>
    public const int DefaultBreakMinutes = 30;
}
