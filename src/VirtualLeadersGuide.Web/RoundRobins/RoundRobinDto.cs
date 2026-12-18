namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One Round Robin as <see cref="ApiRoundRobinClient"/> reads it - its owning screen and timing, no Stations or Groups yet (P7-6, #150).</summary>
public sealed class RoundRobinDto
{
    /// <summary>What the grid is headed when <see cref="Name"/> is blank (wireframe 7c).</summary>
    public const string DefaultName = "Rotation";

    /// <summary>The Round Robin's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The Tab it renders under, or the parent Tab of <see cref="SubTabId"/>.</summary>
    public required Guid TabId { get; init; }

    /// <summary>The Sub Tab it renders under, or <see langword="null"/> when it owns the bare Tab's screen.</summary>
    public Guid? SubTabId { get; init; }

    /// <summary>The Director's heading for the grid, or <see langword="null"/> when none was given.</summary>
    public string? Name { get; init; }

    /// <summary>When Session 1 starts (UTC, ADR-0043).</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>How long each Session lasts, in minutes.</summary>
    public required int SessionMinutes { get; init; }

    /// <summary>The gap between Sessions, in minutes.</summary>
    public required int ChangeoverMinutes { get; init; }

    /// <summary>How many Sessions the rotation runs.</summary>
    public required int SessionCount { get; init; }

    /// <summary>The heading to show: <see cref="Name"/>, or <see cref="DefaultName"/> when blank.</summary>
    public string Title => string.IsNullOrWhiteSpace(Name) ? DefaultName : Name;
}
