using Microsoft.AspNetCore.Components;
using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Components.Pages;

/// <summary>
/// The rotation grid of the Round Robin page (wireframe 7d; VLG1-7-11, #155): Groups down the side, Sessions across the
/// top with their clock times, and each Group's Station in each cell.
/// </summary>
/// <remarks>
/// Draws what it is given and loads nothing: <see cref="RoundRobinDetail"/> reads Api's computed grid (ADR-0085) and
/// hands it over again after every change that could alter it. Read-only; Generate and swapping arrive with later stories.
/// </remarks>
public partial class RoundRobinGrid
{
    /// <summary>Api's computed grid.</summary>
    [Parameter, EditorRequired]
    public RoundRobinGridDto Grid { get; set; } = default!;

    /// <summary>The viewer's timezone, for the Session times (ADR-0043).</summary>
    [Parameter, EditorRequired]
    public TimeZoneInfo Zone { get; set; } = default!;

    /// <summary>The owning screen's name, for the no-Sections note.</summary>
    [Parameter, EditorRequired]
    public string ScreenLabel { get; set; } = "";

    /// <summary>"Tab" or "Sub Tab".</summary>
    [Parameter, EditorRequired]
    public string KindLabel { get; set; } = "";

    /// <summary>Whether the screen has any Section that could be a Station.</summary>
    [Parameter]
    public bool ScreenHasSections { get; set; }

    private RotationGridModel model = default!;

    /// <inheritdoc/>
    protected override void OnParametersSet() =>
        model = new RotationGridModel(Grid, Zone, ScreenLabel, KindLabel, ScreenHasSections);
}
