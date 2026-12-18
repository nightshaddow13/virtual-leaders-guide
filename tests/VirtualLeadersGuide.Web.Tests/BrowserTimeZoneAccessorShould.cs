using VirtualLeadersGuide.Web.Time;

namespace VirtualLeadersGuide.Web.Tests;

public class BrowserTimeZoneAccessorShould
{
    [Fact]
    public void AssumeUsEastern_UntilTheBrowsersOwnZoneIsRead_ForAssumedTimeZone()
    {
        var summerNoonUtc = new DateTimeOffset(2026, 6, 13, 16, 0, 0, TimeSpan.Zero);
        var winterNoonUtc = new DateTimeOffset(2026, 12, 13, 17, 0, 0, TimeSpan.Zero);

        Assert.Equal(TimeSpan.FromHours(-4), BrowserTimeZoneAccessor.AssumedTimeZone.GetUtcOffset(summerNoonUtc));
        Assert.Equal(TimeSpan.FromHours(-5), BrowserTimeZoneAccessor.AssumedTimeZone.GetUtcOffset(winterNoonUtc));
    }
}
