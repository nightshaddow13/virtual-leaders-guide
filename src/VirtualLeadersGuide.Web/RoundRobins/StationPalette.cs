namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>
/// The colour a Station wears wherever it appears - the stripe beside it in the Stations list (wireframe 7d), and
/// later its cells in the grid (P7-11, #155) - so the two read as one thing.
/// </summary>
/// <remarks>
/// Chosen from <see cref="RoundRobinStationDto.SortOrder"/>, not from list position: a Station's order value is
/// assigned once and never renumbered, so removing one Station never recolours the others. Clay is left out of
/// the palette because it is the remove button's and the danger colour. With more than five Stations the colours
/// repeat. Nothing is stored; this is display only. Returned as a CSS <c>var()</c> for an inline <c>background</c>,
/// because the grid is a different component and scoped CSS can't be shared across components.
/// </remarks>
public static class StationPalette
{
    private static readonly string[] Tokens = ["dusk", "moss", "campfire", "amber", "pine"];

    /// <summary>The CSS colour for the Station with order value <paramref name="sortOrder"/>.</summary>
    /// <param name="sortOrder">The Station's <see cref="RoundRobinStationDto.SortOrder"/>.</param>
    /// <returns>A <c>var(--vlg-...)</c> expression.</returns>
    public static string ColorVar(int sortOrder) =>
        $"var(--vlg-{Tokens[((sortOrder % Tokens.Length) + Tokens.Length) % Tokens.Length]})";
}
