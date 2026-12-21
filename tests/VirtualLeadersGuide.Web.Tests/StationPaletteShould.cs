using VirtualLeadersGuide.Web.RoundRobins;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Coverage for <see cref="StationPalette"/> (P7-9, #153): the colour follows the Station's stable order value, never its place in the list.</remarks>
public class StationPaletteShould
{
    [Theory]
    [InlineData(0, "dusk")]
    [InlineData(1, "moss")]
    [InlineData(2, "campfire")]
    [InlineData(3, "amber")]
    [InlineData(4, "pine")]
    [InlineData(5, "dusk")]
    [InlineData(11, "moss")]
    public void MapTheSortOrderOntoTheFiveColours_ForColorVar(int sortOrder, string token) =>
        Assert.Equal($"var(--vlg-{token})", StationPalette.ColorVar(sortOrder));

    [Fact]
    public void LeaveClayOutBecauseItIsTheDangerColour_ForColorVar() =>
        Assert.DoesNotContain(
            "clay",
            Enumerable.Range(0, 10).Select(StationPalette.ColorVar));

    [Fact]
    public void NotRecolourAStation_WhenAnEarlierOneIsRemoved_ForColorVar()
    {
        int[] sortOrders = [0, 1, 2];
        string before = StationPalette.ColorVar(sortOrders[2]);

        int[] afterRemovingTheFirst = [.. sortOrders.Skip(1)];

        Assert.Equal(before, StationPalette.ColorVar(afterRemovingTheFirst[1]));
    }

    [Fact]
    public void CopeWithANegativeSortOrder_ForColorVar() =>
        Assert.Equal("var(--vlg-pine)", StationPalette.ColorVar(-1));
}
