using Microsoft.Playwright;
using static VirtualLeadersGuide.E2E.Tests.ContrastProbe;

namespace VirtualLeadersGuide.E2E.Tests;

/// <remarks>
/// P15-3 (#259), ADR-0084. Drives the static waking-up page with Playwright answering <c>/ready</c> itself, so
/// no scenario stops the shared Api (ADR-0075); the real "Api stopped, then sign in" path is checked by hand.
/// </remarks>
public class WakingUpScenarios : E2ETestBase
{
    private int _readyStatus = 503;

    private string WakingUpUrl(string returnUrl) =>
        new Uri(Fixture.WebBaseUrl, $"waking-up.html?returnUrl={Uri.EscapeDataString(returnUrl)}&requestId=e2e-request-id").ToString();

    private Task RouteReadyAsync() =>
        Page.RouteAsync("**/ready", route => route.FulfillAsync(new RouteFulfillOptions { Status = _readyStatus }));

    [Fact(DisplayName = "Given the camp wakes while nobody is playing, when the page retries, then it goes on to the return URL")]
    public async Task GivenTheCampWakesWhileNobodyIsPlaying_WhenThePageRetries_ThenItGoesOnToTheReturnUrl() =>
        await RunAsync(async () =>
        {
            await RouteReadyAsync();
            await Page.GotoAsync(WakingUpUrl("/Account/Login"));
            await Expect(Page.GetByText("Camp is waking up, usually under a minute.")).ToBeVisibleAsync();

            _readyStatus = 200;

            await Expect(Page).ToHaveURLAsync(
                new Uri(Fixture.WebBaseUrl, "Account/Login").ToString(), InteractiveUrl());
        });

    [Fact(DisplayName = "Given a game is under way, when the camp wakes, then a banner offers Continue and the page stays put")]
    public async Task GivenAGameIsUnderWay_WhenTheCampWakes_ThenABannerOffersContinueAndThePageStaysPut() =>
        await RunAsync(async () =>
        {
            await RouteReadyAsync();
            await Page.GotoAsync(WakingUpUrl("/Account/Login"));
            await Page.Locator("#play-link").ClickAsync();
            await Expect(Page.Locator("body")).ToHaveAttributeAsync("data-scene", "game");

            _readyStatus = 200;
            await Page.Locator("#try-now").ClickAsync();

            await Expect(Page.Locator("#ready-banner")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            Assert.Contains("waking-up.html", Page.Url);

            await Page.Locator("#continue").ClickAsync();
            await Expect(Page).ToHaveURLAsync(
                new Uri(Fixture.WebBaseUrl, "Account/Login").ToString(), InteractiveUrl());
        });

    [Fact(DisplayName = "Given the play parameter, when opening the page, then the game starts without a click")]
    public async Task GivenThePlayParameter_WhenOpeningThePage_ThenTheGameStartsWithoutAClick() =>
        await RunAsync(async () =>
        {
            await RouteReadyAsync();
            await Page.GotoAsync(WakingUpUrl("/Account/Login") + "&play=1");

            await Expect(Page.Locator("body")).ToHaveAttributeAsync("data-scene", "game");
        });

    [Fact(DisplayName = "Given reduced motion and the play parameter, when opening the page, then the game waits for the link")]
    public async Task GivenReducedMotionAndThePlayParameter_WhenOpeningThePage_ThenTheGameWaitsForTheLink() =>
        await RunAsync(async () =>
        {
            await Page.EmulateMediaAsync(new PageEmulateMediaOptions { ReducedMotion = ReducedMotion.Reduce });
            await RouteReadyAsync();
            await Page.GotoAsync(WakingUpUrl("/") + "&play=1");

            await Expect(Page.Locator("body")).ToHaveAttributeAsync("data-scene", "ambience");
            await Expect(Page.Locator("#play-link")).ToBeVisibleAsync();
        });

    [Fact(DisplayName = "Given the waiting screen, when pressing a key, then the game does not start until the play link is chosen")]
    public async Task GivenTheWaitingScreen_WhenPressingAKey_ThenTheGameDoesNotStartUntilThePlayLinkIsChosen() =>
        await RunAsync(async () =>
        {
            await RouteReadyAsync();
            await Page.GotoAsync(WakingUpUrl("/"));

            await Page.Keyboard.PressAsync("x");
            await Expect(Page.Locator("body")).ToHaveAttributeAsync("data-scene", "ambience");

            await Page.Locator("#play-link").ClickAsync();
            await Expect(Page.Locator("#exit-game")).ToBeVisibleAsync();
            await Page.Locator("#exit-game").ClickAsync();
            await Expect(Page.Locator("body")).ToHaveAttributeAsync("data-scene", "ambience");
            await Page.Locator("#play-link").ClickAsync();
            await Expect(Page.Locator("body")).ToHaveAttributeAsync("data-scene", "game");
        });

    [Fact(DisplayName = "Given a return URL pointing at another host, when the camp is ready, then the page goes to the home page instead")]
    public async Task GivenAReturnUrlPointingAtAnotherHost_WhenTheCampIsReady_ThenThePageGoesToTheHomePageInstead() =>
        await RunAsync(async () =>
        {
            _readyStatus = 200;
            await RouteReadyAsync();

            await Page.GotoAsync(WakingUpUrl("//example.com/evil"));

            await Expect(Page).ToHaveURLAsync(Fixture.WebBaseUrl.ToString(), InteractiveUrl());
        });

    [Fact(DisplayName = "Given a return URL hiding a second slash behind a tab, when the camp is ready, then the page goes to the home page instead")]
    public async Task GivenAReturnUrlHidingASecondSlashBehindATab_WhenTheCampIsReady_ThenThePageGoesToTheHomePageInstead() =>
        await RunAsync(async () =>
        {
            _readyStatus = 200;
            await RouteReadyAsync();

            await Page.GotoAsync(WakingUpUrl("/\t/example.com/evil"));

            await Expect(Page).ToHaveURLAsync(Fixture.WebBaseUrl.ToString(), InteractiveUrl());
        });

    [Fact(DisplayName = "Given the camp never answers, when three minutes pass, then the page shows the request ID")]
    public async Task GivenTheCampNeverAnswers_WhenThreeMinutesPass_ThenThePageShowsTheRequestId() =>
        await RunAsync(async () =>
        {
            await Page.Clock.InstallAsync();
            await RouteReadyAsync();
            await Page.GotoAsync(WakingUpUrl("/"));

            for (int i = 0; i < 25 && !await Page.Locator("#gave-up").IsVisibleAsync(); i++)
            {
                await Page.Clock.RunForAsync(10_000);
                await Page.WaitForTimeoutAsync(150);
            }

            await Expect(Page.Locator("#gave-up")).ToBeVisibleAsync();
            await Expect(Page.Locator("#request-id")).ToHaveTextAsync("e2e-request-id");
        });

    [Theory(DisplayName = "Given a theme, when waiting, then the status text is readable")]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task GivenATheme_WhenWaiting_ThenTheStatusTextIsReadable(string theme) =>
        await RunAsync(async () =>
        {
            await Page.AddInitScriptAsync($"localStorage.setItem('vlg-theme', '{theme}');");
            await RouteReadyAsync();
            await Page.GotoAsync(WakingUpUrl("/"));
            await Expect(Page.GetByText("Camp is waking up, usually under a minute.")).ToBeVisibleAsync();

            foreach (string selector in new[] { ".wu-lead", "#countdown", "#play-link", ".wu-title" })
            {
                Assert.True(
                    (await MeasureAsync(Page.Locator(selector).First)).Contrast >= MinTextContrast,
                    $"{selector} is too faint in the {theme} theme");
            }
        });
}
