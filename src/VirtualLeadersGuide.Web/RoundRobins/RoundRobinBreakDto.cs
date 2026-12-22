namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>One Break between two Sessions of a Round Robin, as the dashboard reads it (P7-18, #247; ADR-0085).</summary>
public sealed class RoundRobinBreakDto
{
    /// <summary>What a Break with no label is called.</summary>
    public const string DefaultLabel = "Break";

    /// <summary>The Break's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The Round Robin it belongs to.</summary>
    public required Guid RoundRobinId { get; init; }

    /// <summary>The Session it follows.</summary>
    public required int AfterSession { get; init; }

    /// <summary>How long it lasts, in minutes - the whole gap, in place of the changeover.</summary>
    public required int Minutes { get; init; }

    /// <summary>What the Director called it, or <see langword="null"/> when they didn't.</summary>
    public string? Label { get; init; }

    /// <summary>The name to show: <see cref="Label"/>, or <see cref="DefaultLabel"/> when blank.</summary>
    public string Title => string.IsNullOrWhiteSpace(Label) ? DefaultLabel : Label;

    /// <summary>This Break as the schedule arithmetic takes it.</summary>
    /// <returns>The gap it fills.</returns>
    public BreakGap ToGap() => new(AfterSession, Minutes, Label);
}
