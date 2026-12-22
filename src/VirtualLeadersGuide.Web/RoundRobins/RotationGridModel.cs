namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>What a cell of the grid shows.</summary>
public enum GridCellKind
{
    /// <summary>A Station, named and coloured.</summary>
    Station,

    /// <summary>No Station (ADR-0063).</summary>
    FreeTime
}

/// <summary>One Session's column header.</summary>
/// <param name="Heading">"SESSION 1".</param>
/// <param name="Times">The clock range in the viewer's zone, e.g. <c>9:00–9:40</c>.</param>
public sealed record GridColumn(string Heading, string Times);

/// <summary>One cell of the grid.</summary>
/// <param name="Kind">Station or Free Time.</param>
/// <param name="Label">The Station's name, or "Free Time".</param>
/// <param name="Color">The Station's stripe colour, or <see langword="null"/> for Free Time.</param>
/// <param name="Tint">The Station's cell background, or <see langword="null"/> for Free Time.</param>
public sealed record GridCell(GridCellKind Kind, string Label, string? Color, string? Tint);

/// <summary>One Group's row.</summary>
/// <param name="GroupName">The Group's name.</param>
/// <param name="Cells">One per Session.</param>
public sealed record GridRow(string GroupName, IReadOnlyList<GridCell> Cells);

/// <summary>One legend entry.</summary>
/// <param name="Label">What it names.</param>
/// <param name="Color">The swatch colour, or <see langword="null"/> for Free Time's dashed swatch.</param>
public sealed record GridLegendEntry(string Label, string? Color);

/// <summary>
/// What the rotation grid shows (wireframe 7d; VLG1-7-11, #155): the shaping of Api's computed grid into headers, rows,
/// a legend, a summary line and any notes. Pure, so it needs no request of its own.
/// </summary>
public sealed class RotationGridModel
{
    /// <summary>Builds the model.</summary>
    /// <param name="grid">Api's computed grid.</param>
    /// <param name="zone">The viewer's timezone (ADR-0043).</param>
    /// <param name="screenLabel">The owning screen's name, for the no-Sections note.</param>
    /// <param name="kindLabel">"Tab" or "Sub Tab".</param>
    /// <param name="screenHasSections">Whether the screen has any Section that could be a Station.</param>
    public RotationGridModel(RoundRobinGridDto grid, TimeZoneInfo zone, string screenLabel, string kindLabel, bool screenHasSections)
    {
        Columns = [.. grid.Sessions.Select(session => new GridColumn(
            $"SESSION {session.Number}",
            SessionSchedule.Range(new SessionSlot(session.Number, session.StartsAt, session.EndsAt), zone)))];

        Dictionary<Guid, GridStationDto> stationsBySection = grid.Stations.ToDictionary(station => station.SectionId);

        Rows = [.. grid.Rows.Select(row => new GridRow(row.Name, [.. row.Cells.Select(cell =>
            cell is { } sectionId && stationsBySection.TryGetValue(sectionId, out GridStationDto? station)
                ? new GridCell(GridCellKind.Station, station.Name, StationPalette.ColorVar(station.SortOrder), StationPalette.Tint(station.SortOrder))
                : new GridCell(GridCellKind.FreeTime, "Free Time", null, null))]))];

        Summary = $"{Count(grid.Stations.Count, "Station")}, {Count(grid.Rows.Count, "Group")}, {Count(grid.Sessions.Count, "Session")}.";

        List<GridLegendEntry> legend = [.. grid.Stations.Select(station => new GridLegendEntry(station.Name, StationPalette.ColorVar(station.SortOrder)))];
        if (Rows.Any(row => row.Cells.Any(cell => cell.Kind == GridCellKind.FreeTime)))
        {
            legend.Add(new GridLegendEntry("Free Time", null));
        }

        Legend = legend;

        List<string> notes = [];
        if (grid.Stations.Count == 0)
        {
            notes.Add(screenHasSections
                ? "No Stations chosen yet. Every Group has Free Time until a Section is added as a Station."
                : $"{screenLabel} has no Sections yet, so there's nothing to rotate through. Place an Activity under this {kindLabel} and its Section can be added as a Station.");
        }

        if (grid.Rows.Count == 0)
        {
            notes.Add("Add Groups above to see the rotation.");
        }

        Notes = notes;
    }

    /// <summary>One header per Session.</summary>
    public IReadOnlyList<GridColumn> Columns { get; }

    /// <summary>One row per participating Group, in order.</summary>
    public IReadOnlyList<GridRow> Rows { get; }

    /// <summary>The Stations in order, then Free Time when any cell is one.</summary>
    public IReadOnlyList<GridLegendEntry> Legend { get; }

    /// <summary>"3 Stations, 4 Groups, 4 Sessions."</summary>
    public string Summary { get; }

    /// <summary>Why the grid is thin or empty, if it is: no Stations, no Groups, or both.</summary>
    public IReadOnlyList<string> Notes { get; }

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
