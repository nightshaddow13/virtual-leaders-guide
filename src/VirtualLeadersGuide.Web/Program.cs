using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Radzen;
using VirtualLeadersGuide.Web;
using VirtualLeadersGuide.Web.Activities;
using VirtualLeadersGuide.Web.Authorization;
using VirtualLeadersGuide.Web.ColdStart;
using VirtualLeadersGuide.Web.Components;
using VirtualLeadersGuide.Web.Components.Account;
using VirtualLeadersGuide.Web.Directors;
using VirtualLeadersGuide.Web.Events;
using VirtualLeadersGuide.Web.Facilities;
using VirtualLeadersGuide.Web.Identity;
using VirtualLeadersGuide.Web.InfoPages;
using VirtualLeadersGuide.Web.Markdown;
using VirtualLeadersGuide.Web.PublicGuide;
using VirtualLeadersGuide.Web.RoundRobins;
using VirtualLeadersGuide.Web.Time;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddRadzenComponents();

builder.Services.AddTransient<InternalApiKeyHandler>();
builder.Services.AddHttpClient("Api", client => client.BaseAddress = new Uri("https+http://api"))
    .AddHttpMessageHandler<InternalApiKeyHandler>();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies(options =>
        options.ApplicationCookie?.Configure(cookie => cookie.AccessDeniedPath = "/Account/NoAccess"));

// Browsers scope cookies by host, not port, so copies of the app on localhost need distinct names.
// AppHost sets the suffix only for local runs from a git worktree.
if (builder.Configuration["Cookies:NameSuffix"] is { Length: > 0 } cookieSuffix)
{
    builder.Services.ConfigureApplicationCookie(options =>
        options.Cookie.Name = $".AspNetCore.{IdentityConstants.ApplicationScheme}{cookieSuffix}");
    builder.Services.AddAntiforgery(options => options.Cookie.Name = $".AspNetCore.Antiforgery{cookieSuffix}");
}

builder.Services.AddIdentityCore<ApplicationUser>(options => options.SignIn.RequireConfirmedAccount = false)
    .AddUserStore<ApiUserStore>()
    .AddSignInManager()
    .AddDefaultTokenProviders()
    .AddTokenProvider<InviteTokenProvider>("Invite")
    .AddClaimsPrincipalFactory<ApplicationUserClaimsPrincipalFactory>();

builder.AddConfiguredEmailSender();

builder.Services.AddScoped<ApiRoleGrantClient>();

builder.Services.Configure<AdminAllowlistOptions>(
    builder.Configuration.GetSection(AdminAllowlistOptions.SectionName));
builder.Services.AddScoped<AdminAllowlistSynchronizer>();

builder.Services.AddScoped<InternalJwtProvider>();
builder.Services.AddScoped<InternalApiClient>();
builder.Services.AddScoped<ApiEventClient>();
builder.Services.AddScoped<BrowserTimeZoneAccessor>();
builder.Services.AddScoped<ApiDirectorClient>();
builder.Services.AddScoped<DirectorInviteService>();
builder.Services.AddScoped<ApiInfoPageClient>();
builder.Services.AddScoped<ApiActivityClient>();
builder.Services.AddScoped<VirtualLeadersGuide.Web.Groups.ApiGroupClient>();
builder.Services.AddScoped<ApiPlacementClient>();
builder.Services.AddScoped<ApiInfoPagePlacementClient>();
builder.Services.AddScoped<ApiRoundRobinClient>();
builder.Services.AddScoped<ApiRoundRobinStationClient>();
builder.Services.AddScoped<ApiRoundRobinBreakClient>();
builder.Services.AddScoped<ApiRoundRobinGroupClient>();
builder.Services.AddScoped<ApiRoundRobinGridClient>();
builder.Services.AddScoped<ApiFacilityClient>();
builder.Services.AddScoped<ApiFacilityTypeClient>();
builder.Services.AddSingleton<MarkdownRenderer>();

builder.Services.AddScoped<PublicEventClient>();
builder.Services.AddScoped<PasscodeUnlockCookie>();

AddWebDataProtection(builder);

var app = builder.Build();

ConfigureHttpPipeline(app);

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapAdditionalIdentityEndpoints();

app.MapReadiness();

app.MapDefaultEndpoints();

app.Run();

/// <remarks>
/// See <c>docs/runbooks/p2-2-blob-dataprotection-keys.md</c> and ADR-0021 for why this is needed and why
/// connection-string, not managed identity.
/// </remarks>
void AddWebDataProtection(WebApplicationBuilder webBuilder)
{
    webBuilder.AddAzureBlobServiceClient("blobs");
    webBuilder.Services.AddDataProtection()
        .SetApplicationName("VirtualLeadersGuide")
        .PersistKeysToAzureBlobStorage(services =>
            services.GetRequiredService<BlobServiceClient>()
                .GetBlobContainerClient("dataprotection-keys")
                .GetBlobClient("keys.xml"));
}

/// <remarks>
/// No explicit <c>UseAuthentication()</c>/<c>UseAuthorization()</c> calls: the minimal hosting model inserts
/// both automatically once authentication/authorization services are registered - verified against the
/// installed .NET 10 SDK's own <c>dotnet new blazor -au Individual</c> scaffold, which doesn't call them
/// explicitly either.
/// </remarks>
void ConfigureHttpPipeline(WebApplication webApp)
{
    if (!webApp.Environment.IsDevelopment())
    {
        webApp.UseExceptionHandler("/Error", createScopeForErrors: true);
        webApp.UseHsts();
    }

    webApp.UseMiddleware<ColdStartRedirectMiddleware>();
    webApp.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
    webApp.UseHttpsRedirection();
    webApp.UseAntiforgery();
}

public partial class Program;
