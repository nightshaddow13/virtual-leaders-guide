using Microsoft.Playwright;
using VirtualLeadersGuide.Identity.Contracts;
using static VirtualLeadersGuide.E2E.Tests.ContrastProbe;

namespace VirtualLeadersGuide.E2E.Tests;

/// <remarks>
/// P2-24 (#226): Radzen's neutral tokens are aliased onto <c>--vlg-*</c> in <c>app.css</c> (ADR-0034), so
/// tables and Light buttons stay readable in the dark theme. Only a real browser resolves that stylesheet, so
/// these measure computed colours rather than markup, and are what would catch a Radzen upgrade undoing it.
/// They view the Dashboard as a Director holding exactly two Events: an Admin's grid lists every class's
/// Events, so a row could be paged away while other classes run (ADR-0075). The token-resolution theory is
/// separate because a token pointing at an undefined <c>--vlg-*</c> computes to nothing, which paints as
/// transparent and so slips past the contrast assertions.
/// </remarks>
public class ThemeContrastScenarios : E2ETestBase
{
    [Fact(DisplayName = "Given the dark theme was chosen, when viewing the dashboard, then rows and Light buttons are readable")]
    public async Task GivenTheDarkThemeWasChosen_WhenViewingTheDashboard_ThenRowsAndLightButtonsAreReadable() =>
        await RunAsync(async () =>
        {
            await ChooseThemeAsync("dark");
            await OpenDashboardWithTwoDraftEventsAsync();

            await ExpectRowsAndLightButtonsReadableAsync();
        });

    [Fact(DisplayName = "Given the OS prefers dark and no theme was chosen, when viewing the dashboard, then rows and Light buttons are readable")]
    public async Task GivenTheOsPrefersDarkAndNoThemeWasChosen_WhenViewingTheDashboard_ThenRowsAndLightButtonsAreReadable() =>
        await RunAsync(async () =>
        {
            await Page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = ColorScheme.Dark });
            await OpenDashboardWithTwoDraftEventsAsync();

            await ExpectRowsAndLightButtonsReadableAsync();
        });

    [Fact(DisplayName = "Given the light theme, when viewing the dashboard, then rows, buttons and the DRAFT badge are readable and stay light")]
    public async Task GivenTheLightTheme_WhenViewingTheDashboard_ThenRowsButtonsAndTheDraftBadgeAreReadableAndStayLight() =>
        await RunAsync(async () =>
        {
            await ChooseThemeAsync("light");
            (_, string name) = await OpenDashboardWithTwoDraftEventsAsync();

            await ExpectRowsAndLightButtonsReadableAsync();
            Assert.True((await MeasureAsync(Row(name).Locator(".rz-badge-light"))).Contrast >= MinTextContrast, "DRAFT badge text is too faint");
            foreach (ILocator surface in await Page.Locator(".rz-data-row td, .rz-data-row .rz-button.rz-light:not([disabled])").AllAsync())
            {
                Assert.True((await MeasureAsync(surface)).BackgroundLuminance > 0.75, "A light-theme row or button is not light");
            }
        });

    [Fact(DisplayName = "Given the dark theme and a Draft Event, when viewing the dashboard, then its disabled guide button is visible but dimmed")]
    public async Task GivenTheDarkThemeAndADraftEvent_WhenViewingTheDashboard_ThenTheDisabledGuideButtonIsVisibleButDimmed() =>
        await RunAsync(async () =>
        {
            await ChooseThemeAsync("dark");
            (_, string name) = await OpenDashboardWithTwoDraftEventsAsync();

            ILocator button = Row(name).Locator("button.rz-light[disabled]");
            double opacity = await button.EvaluateAsync<double>("e => Number(getComputedStyle(e).opacity)");

            Assert.InRange(opacity, 0.2, 0.99);
            Assert.True((await MeasureAsync(button.Locator("i"))).Contrast >= MinIconContrast, "Disabled icon is too faint even before the disabled opacity is applied");
        });

    [Fact(DisplayName = "Given the dark theme, when viewing an Event, then its Light text buttons and badge are readable")]
    public async Task GivenTheDarkTheme_WhenViewingAnEvent_ThenLightTextButtonsAndTheBadgeAreReadable() =>
        await RunAsync(async () =>
        {
            await ChooseThemeAsync("dark");
            (Guid eventId, _) = await OpenDashboardWithTwoDraftEventsAsync();

            await Page.GotoAsync(EventEditorUrl(eventId));
            await Expect(Page.GetByText("VIEW ONLY")).ToBeVisibleAsync(InteractiveVisible());

            IReadOnlyList<ILocator> labels = await Page.Locator(".rz-button.rz-light .rz-button-text, .rz-badge-light").AllAsync();
            Assert.NotEmpty(labels);
            foreach (ILocator label in labels)
            {
                double contrast = (await MeasureAsync(label)).Contrast;
                Assert.True(contrast >= MinTextContrast, $"'{await label.InnerTextAsync()}' has contrast {contrast:0.00}");
            }
        });

    [Theory(DisplayName = "Given either theme, when a page loads, then every aliased neutral token and the dialog backdrop resolve")]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task GivenEitherTheme_WhenAPageLoads_ThenEveryAliasedNeutralTokenAndTheDialogBackdropResolve(string theme) =>
        await RunAsync(
            async () =>
            {
                await ChooseThemeAsync(theme);
                await Page.GotoAsync(Fixture.WebBaseUrl.ToString());

                string[] unresolved = await Page.EvaluateAsync<string[]>(
                    """
                    () => ['50', '100', '200', '300', '400', '500', '600', '700', '800', '900']
                        .map(step => `--rz-base-${step}`)
                        .concat('--rz-base-darker', '--rz-dialog-mask-background-color')
                        .filter(token => !getComputedStyle(document.documentElement).getPropertyValue(token).trim())
                    """);

                Assert.Empty(unresolved);
            },
            $"{nameof(GivenEitherTheme_WhenAPageLoads_ThenEveryAliasedNeutralTokenAndTheDialogBackdropResolve)}_{theme}");

    private Task ChooseThemeAsync(string theme) =>
        Page.AddInitScriptAsync($"localStorage.setItem('vlg-theme', '{theme}');");

    /// <remarks>Two Events guarantee one striped and one unstriped row.</remarks>
    /// <returns>The second Event, whose row is on screen.</returns>
    private async Task<(Guid Id, string Name)> OpenDashboardWithTwoDraftEventsAsync()
    {
        await SignInAsAdminAsync();
        await ExpectDashboardAsync();
        (Guid firstId, _) = await CreateEventAsync("Contrast One");
        (Guid secondId, string name) = await CreateEventAsync("Contrast Two");
        await SignOutAsync();

        IdentityUserDto director = await CreateTrackedUserAsync("e2e-director", CancellationToken.None);
        await Fixture.IdentityApi.GrantDirectorAsync(director.Id, firstId, CancellationToken.None);
        await Fixture.IdentityApi.GrantDirectorAsync(director.Id, secondId, CancellationToken.None);
        await new LoginPage(Page).SignInAsync(Fixture.WebBaseUrl, director.Email!, TestCredentials.KnownPassword);
        await ExpectDashboardAsync();

        await Expect(Row(name)).ToBeVisibleAsync(InteractiveVisible());
        return (secondId, name);
    }

    /// <remarks>The actions and Status cells are skipped: they hold only buttons and badges, which have no text colour of their own.</remarks>
    private async Task ExpectRowsAndLightButtonsReadableAsync()
    {
        IReadOnlyList<ILocator> cells = await Page.Locator(".rz-data-row td .rz-cell-data:not(:empty)").AllAsync();
        Assert.NotEmpty(cells);
        foreach (ILocator cell in cells)
        {
            if (await cell.Locator("button, a, .rz-badge").CountAsync() > 0)
            {
                continue;
            }

            double contrast = (await MeasureAsync(cell)).Contrast;
            Assert.True(contrast >= MinTextContrast, $"'{await cell.InnerTextAsync()}' has contrast {contrast:0.00}");
        }

        ILocator header = Page.Locator(".rz-sortable-column > div").First;
        await header.HoverAsync();
        ILocator sortIcon = header.Locator(".rzi-sort");
        await sortIcon.EvaluateAsync("e => Promise.all(e.closest('th').getAnimations({ subtree: true }).map(a => a.finished))");
        double sortContrast = (await MeasureAsync(sortIcon)).Contrast;
        Assert.True(sortContrast >= MinIconContrast, $"Sort icon has contrast {sortContrast:0.00}");

        IReadOnlyList<ILocator> icons = await Page.Locator(".rz-data-row .rz-button.rz-light i").AllAsync();
        Assert.NotEmpty(icons);
        foreach (ILocator icon in icons)
        {
            double contrast = (await MeasureAsync(icon)).Contrast;
            Assert.True(contrast >= MinIconContrast, $"'{await icon.InnerTextAsync()}' icon has contrast {contrast:0.00}");
        }
    }
}
