using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using VirtualLeadersGuide.Api;
using VirtualLeadersGuide.Api.Data;
using VirtualLeadersGuide.Identity.Contracts;

namespace VirtualLeadersGuide.Api.Tests;

/// <summary>
/// In-process <see cref="Program"/> host over an in-memory SQLite database (ADR-0014), backing every
/// <c>Api.Tests</c> integration test class.
/// </summary>
public sealed class ApiWebApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary>The <c>X-Internal-Key</c> value this factory configures <c>Api</c> to expect.</summary>
    public const string InternalApiKey = "test-internal-api-key";

    /// <summary>The internal-JWT signing key this factory configures <c>Api</c> to validate against.</summary>
    public const string InternalJwtKey = "test-internal-jwt-signing-key-at-least-32-bytes-long";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    /// <remarks>
    /// <see cref="Event.Passcode"/>'s converter needs a real <see cref="IDataProtectionProvider"/> to be
    /// registered (<c>VirtualLeadersGuideDbContext.BuildPasscodeConverter</c> fails closed otherwise) -
    /// redirected to this local temp directory so nothing ever reaches real Blob Storage.
    /// </remarks>
    private readonly string _dataProtectionKeysDirectory =
        Path.Combine(Path.GetTempPath(), "vlg-api-tests-keys-" + Guid.NewGuid());

    /// <remarks>
    /// <c>Program.cs</c>'s top-level statements call <c>AddAzureBlobServiceClient("blobs")</c>
    /// unconditionally, before <see cref="ConfigureWebHost"/>'s <c>ConfigureAppConfiguration</c> hook gets a
    /// chance to apply (the same ordering constraint <c>SignInShould</c>/<c>DashboardShould</c> hit in
    /// <c>Web.Tests</c>) - an environment variable is read by <c>WebApplication.CreateBuilder</c>'s own
    /// default configuration sources from the very first line, sidestepping that ordering question entirely.
    /// Set once here in a static constructor rather than per-instance: unlike <c>Web.Tests</c>' per-test
    /// set/reset (which swaps in different fakes per scenario), this value never changes across
    /// <c>Api.Tests</c>, so there's nothing to race and no assembly-level parallelization opt-out needed.
    /// The value itself is never dialed - Data Protection persistence is redirected to
    /// <see cref="_dataProtectionKeysDirectory"/> before anything touches it.
    /// </remarks>
    static ApiWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__blobs",
            "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;" +
            "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;" +
            "BlobEndpoint=http://127.0.0.1:10000/devstoreaccount1;");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Removing EF Core's pooled <see cref="VirtualLeadersGuideDbContext"/> registration
    /// (<c>AddSqlServerDbContext</c>'s <c>AddDbContextPool</c>) isn't just <c>RemoveAll&lt;T&gt;</c>: pooling
    /// also registers <c>DbContextOptions&lt;T&gt;</c> as singleton plus internal pool-lease services closed
    /// over the DbContext type that would otherwise be left behind expecting a pooled registration -
    /// every descriptor closed over the DbContext type has to go before re-adding a plain (non-pooled)
    /// <c>AddDbContext</c> for SQLite (ADR-0014). Also replaces <c>Program.cs</c>'s blob-backed Data
    /// Protection registration with a file-system one rooted at
    /// <see cref="_dataProtectionKeysDirectory"/>, same shape as <c>SignInShould</c>/<c>DashboardShould</c>
    /// in <c>Web.Tests</c>.
    /// </remarks>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration(config =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InternalApi:Key"] = InternalApiKey,
                [InternalJwtDefaults.SigningKeyConfigurationKey] = InternalJwtKey
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<VirtualLeadersGuideDbContext>();

            foreach (ServiceDescriptor descriptor in services
                .Where(descriptor => descriptor.ServiceType.IsGenericType
                    && descriptor.ServiceType.GetGenericArguments().Contains(typeof(VirtualLeadersGuideDbContext)))
                .ToList())
            {
                services.Remove(descriptor);
            }

            _connection.Open();

            services.AddDbContext<VirtualLeadersGuideDbContext>(options =>
                options.UseSqlite(_connection));

            services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(_dataProtectionKeysDirectory));
        });
    }

    /// <summary>Creates the SQLite schema fresh, for tests that need to read/write real rows.</summary>
    public async Task InitializeDatabaseAsync()
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        await dbContext.Database.EnsureCreatedAsync();
    }

    /// <summary>
    /// Creates and persists a new <see cref="Event"/> via <see cref="Event.Create"/> - for tests (P2-6, #15)
    /// that need a real row satisfying <c>UserRoles.EventId</c>'s foreign key, rather than just an in-memory
    /// object.
    /// </summary>
    /// <param name="name">
    /// The Event's Name. Omit to get a fresh Guid-suffixed default (and the Slug <see cref="Event.Create"/>
    /// derives from it), so repeated calls within one test don't collide on the Name/Slug unique indexes.
    /// </param>
    /// <param name="startsAt">
    /// An optional <see cref="Event.StartsAt"/> to persist alongside the Event - for tests that need an
    /// already-set start to PATCH an end against, without a separate round trip through the Api itself.
    /// </param>
    /// <param name="endsAt">
    /// An optional <see cref="Event.EndsAt"/> to persist alongside the Event - for tests (P2-20, #115) that
    /// need an already-elapsed or not-yet-elapsed end without a separate round trip through the Api itself.
    /// </param>
    /// <param name="status">
    /// The <see cref="Event.Status"/> to persist - defaults to <see cref="EventStatus.Draft"/>, matching
    /// <see cref="Event.Status"/>'s own default.
    /// </param>
    /// <param name="slug">
    /// An explicit Slug, overriding the one <see cref="Event.Create"/> would otherwise derive from
    /// <paramref name="name"/> - for tests (P2-20, #115) proving Name reuse is allowed for a terminal Event
    /// without also colliding on Slug, which (unlike Name) stays permanently, unconditionally unique and would
    /// otherwise collide too, since two Events sharing a Name derive the identical default Slug.
    /// </param>
    /// <param name="passcode">
    /// An explicit Passcode, overriding the one <see cref="Event.Create"/> would otherwise generate - for
    /// tests (P4-2, #72) that need to know the plaintext value to submit against the public passcode-check
    /// endpoint, rather than a random one they'd have no way to read back.
    /// </param>
    /// <returns>The newly persisted <see cref="Event"/>.</returns>
    public async Task<Event> CreateEventAsync(
        string? name = null, DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null,
        EventStatus status = EventStatus.Draft, string? slug = null, string? passcode = null)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Event @event = Event.Create(name ?? $"Event {Guid.NewGuid()}", slug);
        @event.StartsAt = startsAt;
        @event.EndsAt = endsAt;
        @event.Status = status;
        if (passcode is not null)
        {
            @event.Passcode = passcode;
        }

        dbContext.Events.Add(@event);
        await dbContext.SaveChangesAsync();
        return @event;
    }

    /// <summary>
    /// Creates and persists a new <see cref="ApplicationUser"/> - for tests (P2-8, #17) that need a real row
    /// satisfying <c>UserRoles.UserId</c>'s foreign key, rather than just an id string.
    /// </summary>
    /// <param name="email">
    /// The user's email/username. Omit to get a fresh Guid-suffixed default, so repeated calls within one
    /// test don't collide.
    /// </param>
    /// <returns>The newly persisted <see cref="ApplicationUser"/>.</returns>
    public async Task<ApplicationUser> CreateUserAsync(string? email = null)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        string normalizedEmail = email ?? $"{Guid.NewGuid()}@example.com";
        var user = new ApplicationUser
        {
            UserName = normalizedEmail,
            NormalizedUserName = normalizedEmail.ToUpperInvariant(),
            Email = normalizedEmail,
            NormalizedEmail = normalizedEmail.ToUpperInvariant()
        };

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();
        return user;
    }

    /// <summary>
    /// Creates and persists a new <see cref="UserRole"/> grant - for tests (P2-8, #17) that need a real row
    /// to read, list, or delete over <c>/api/roleGrants</c>, rather than just a claim.
    /// </summary>
    /// <param name="userId">The grantee's <see cref="ApplicationUser.Id"/> - see <see cref="CreateUserAsync"/>.</param>
    /// <param name="roleId">The <c>Role.Id</c> to grant (<see cref="RoleIds"/>).</param>
    /// <param name="eventId">
    /// The Event to scope the grant to, or <see langword="null"/> for a platform-wide grant - see
    /// <see cref="CreateEventAsync"/> for a real row satisfying the foreign key when scoping.
    /// </param>
    /// <returns>The newly persisted <see cref="UserRole"/>.</returns>
    public async Task<UserRole> CreateGrantAsync(string userId, int roleId, Guid? eventId = null)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        var grant = new UserRole { Id = Guid.NewGuid(), UserId = userId, RoleId = roleId, EventId = eventId };

        dbContext.DomainUserRoles.Add(grant);
        await dbContext.SaveChangesAsync();
        return grant;
    }

    /// <summary>
    /// Creates and persists a new <see cref="InfoPage"/> via <see cref="InfoPage.Create"/> - for tests
    /// (P5-16, #21) that need a real row to read, patch, or delete over <c>/api/infoPages</c>.
    /// </summary>
    /// <param name="eventId">The Event to scope the InfoPage to - see <see cref="CreateEventAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="title">The InfoPage's Title. Omit to get a fresh Guid-suffixed default.</param>
    /// <param name="markdownContent">The InfoPage's markdown content. Omit for a fixed non-empty default.</param>
    /// <returns>The newly persisted <see cref="InfoPage"/>.</returns>
    public async Task<InfoPage> CreateInfoPageAsync(
        Guid eventId, string? title = null, string markdownContent = "# Content")
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        InfoPage infoPage = InfoPage.Create(eventId, title ?? $"InfoPage {Guid.NewGuid()}", markdownContent);

        dbContext.InfoPages.Add(infoPage);
        await dbContext.SaveChangesAsync();
        return infoPage;
    }

    /// <summary>
    /// Creates and persists a new <see cref="Activity"/> via <see cref="Activity.Create"/> - for tests
    /// (P5-6, #87) exercising <c>/api/activities</c> against a real row.
    /// </summary>
    /// <param name="eventId">The Event to scope the Activity to - see <see cref="CreateEventAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="name">The Activity's Name. Omit to get a fresh Guid-suffixed default.</param>
    /// <param name="description">The Activity's description. Omit for a fixed non-empty default.</param>
    /// <returns>The newly persisted <see cref="Activity"/>.</returns>
    public async Task<Activity> CreateActivityAsync(
        Guid eventId, string? name = null, string description = "Paddle strokes and the buddy system.")
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Activity activity = Activity.Create(eventId, name ?? $"Activity {Guid.NewGuid()}", description);

        dbContext.Activities.Add(activity);
        await dbContext.SaveChangesAsync();
        return activity;
    }

    /// <summary>Creates and persists a new <see cref="Group"/> via <see cref="Group.Create"/>.</summary>
    /// <param name="eventId">The Event to scope the Group to - see <see cref="CreateEventAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="name">The Group's Name.</param>
    /// <param name="sortOrder">The Group's position among its Event's Groups.</param>
    /// <returns>The newly persisted <see cref="Group"/>.</returns>
    public async Task<Group> CreateGroupAsync(Guid eventId, string name = "Den 1", int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Group group = Group.Create(eventId, name, sortOrder);

        dbContext.Groups.Add(group);
        await dbContext.SaveChangesAsync();
        return group;
    }

    /// <summary>
    /// Creates and persists a new <see cref="FacilityType"/> via <see cref="FacilityType.Create"/> - for
    /// tests (P8-2, #166) exercising <c>/api/facilityTypes</c> or <c>/api/facilities</c> against a real row.
    /// </summary>
    /// <param name="name">The Facility Type's Name. Omit to get a fresh Guid-suffixed default.</param>
    /// <returns>The newly persisted <see cref="FacilityType"/>.</returns>
    public async Task<FacilityType> CreateFacilityTypeAsync(string? name = null)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        FacilityType facilityType = FacilityType.Create(name ?? $"Facility Type {Guid.NewGuid()}");

        dbContext.FacilityTypes.Add(facilityType);
        await dbContext.SaveChangesAsync();
        return facilityType;
    }

    /// <summary>
    /// Creates and persists a new <see cref="Facility"/> via <see cref="Facility.Create"/> - for tests
    /// (P8-2, #166) exercising <c>/api/facilities</c> against a real row.
    /// </summary>
    /// <param name="facilityTypeId">The Facility Type to tag the Facility with - see <see cref="CreateFacilityTypeAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="name">The Facility's Name. Omit to get a fresh Guid-suffixed default.</param>
    /// <returns>The newly persisted <see cref="Facility"/>.</returns>
    public async Task<Facility> CreateFacilityAsync(Guid facilityTypeId, string? name = null)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Facility facility = Facility.Create(name ?? $"Facility {Guid.NewGuid()}", facilityTypeId);

        dbContext.Facilities.Add(facility);
        await dbContext.SaveChangesAsync();
        return facility;
    }

    /// <summary>
    /// Creates and persists a new <see cref="Tab"/> via <see cref="Tab.Create"/> - for tests (P5-11, #96)
    /// that need a real row satisfying an <see cref="ActivityPlacement.TabId"/> foreign key.
    /// </summary>
    /// <param name="eventId">The Event to scope the Tab to - see <see cref="CreateEventAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="name">The Tab's Name. Omit to get a fresh Guid-suffixed default.</param>
    /// <param name="sortOrder">The Tab's initial position.</param>
    /// <returns>The newly persisted <see cref="Tab"/>.</returns>
    public async Task<Tab> CreateTabAsync(Guid eventId, string? name = null, int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Tab tab = Tab.Create(eventId, name ?? $"Tab {Guid.NewGuid()}", sortOrder);

        dbContext.Tabs.Add(tab);
        await dbContext.SaveChangesAsync();
        return tab;
    }

    /// <summary>
    /// Creates and persists a new <see cref="SubTab"/> via <see cref="SubTab.Create"/> - for tests (P5-11, #96).
    /// </summary>
    /// <param name="eventId">The Event to scope the Sub Tab to.</param>
    /// <param name="tabId">The Tab to scope the Sub Tab to - see <see cref="CreateTabAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="name">The Sub Tab's Name. Omit to get a fresh Guid-suffixed default.</param>
    /// <param name="sortOrder">The Sub Tab's initial position.</param>
    /// <returns>The newly persisted <see cref="SubTab"/>.</returns>
    public async Task<SubTab> CreateSubTabAsync(Guid eventId, Guid tabId, string? name = null, int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        SubTab subTab = SubTab.Create(eventId, tabId, name ?? $"Sub Tab {Guid.NewGuid()}", sortOrder);

        dbContext.SubTabs.Add(subTab);
        await dbContext.SaveChangesAsync();
        return subTab;
    }

    /// <summary>
    /// Creates and persists a new <see cref="Section"/> scoped to a bare Tab via
    /// <see cref="Section.CreateUnderTab"/> - for tests (P5-11, #96).
    /// </summary>
    /// <param name="eventId">The Event to scope the Section to.</param>
    /// <param name="parentTabId">The Tab to scope the Section to - see <see cref="CreateTabAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="name">The Section's Name. Omit to get a fresh Guid-suffixed default.</param>
    /// <param name="sortOrder">The Section's initial position.</param>
    /// <returns>The newly persisted <see cref="Section"/>.</returns>
    public async Task<Section> CreateSectionUnderTabAsync(Guid eventId, Guid parentTabId, string? name = null, int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Section section = Section.CreateUnderTab(eventId, parentTabId, name ?? $"Section {Guid.NewGuid()}", sortOrder);

        dbContext.Sections.Add(section);
        await dbContext.SaveChangesAsync();
        return section;
    }

    /// <summary>
    /// Creates and persists a new <see cref="Section"/> scoped to a Sub Tab via
    /// <see cref="Section.CreateUnderSubTab"/> - for tests (P5-11, #96).
    /// </summary>
    /// <param name="eventId">The Event to scope the Section to.</param>
    /// <param name="parentSubTabId">The Sub Tab to scope the Section to - see <see cref="CreateSubTabAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="name">The Section's Name. Omit to get a fresh Guid-suffixed default.</param>
    /// <param name="sortOrder">The Section's initial position.</param>
    /// <returns>The newly persisted <see cref="Section"/>.</returns>
    public async Task<Section> CreateSectionUnderSubTabAsync(Guid eventId, Guid parentSubTabId, string? name = null, int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Section section = Section.CreateUnderSubTab(eventId, parentSubTabId, name ?? $"Section {Guid.NewGuid()}", sortOrder);

        dbContext.Sections.Add(section);
        await dbContext.SaveChangesAsync();
        return section;
    }

    /// <summary>
    /// Creates and persists a new <see cref="SubSection"/> via <see cref="SubSection.Create"/> - for tests
    /// (P5-11, #96).
    /// </summary>
    /// <param name="eventId">The Event to scope the Sub Section to.</param>
    /// <param name="sectionId">The Section to scope the Sub Section to - see <see cref="CreateSectionUnderTabAsync"/>/<see cref="CreateSectionUnderSubTabAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="name">The Sub Section's Name. Omit to get a fresh Guid-suffixed default.</param>
    /// <param name="sortOrder">The Sub Section's initial position.</param>
    /// <returns>The newly persisted <see cref="SubSection"/>.</returns>
    public async Task<SubSection> CreateSubSectionAsync(Guid eventId, Guid sectionId, string? name = null, int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        SubSection subSection = SubSection.Create(eventId, sectionId, name ?? $"Sub Section {Guid.NewGuid()}", sortOrder);

        dbContext.SubSections.Add(subSection);
        await dbContext.SaveChangesAsync();
        return subSection;
    }

    /// <summary>
    /// Creates and persists a new <see cref="ActivityPlacement"/> from an already-resolved Tier path via
    /// <see cref="ActivityPlacement.Create"/> - for tests (P5-11, #96) that need an existing Placement row to
    /// test against (duplicate detection, read scoping, update/delete), bypassing
    /// <see cref="ActivityPlacementResourceDefinition"/>'s own resolve-or-create logic entirely.
    /// </summary>
    /// <param name="eventId">The Event to scope the Placement to.</param>
    /// <param name="activityId">The Activity this Placement is for - see <see cref="CreateActivityAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="tabId">The resolved Tab - see <see cref="CreateTabAsync"/> for a real row satisfying the foreign key.</param>
    /// <param name="subTabId">The resolved Sub Tab, if this Placement sets one.</param>
    /// <param name="sectionId">The resolved Section, if this Placement sets one.</param>
    /// <param name="subSectionId">The resolved Sub Section, if this Placement sets one.</param>
    /// <param name="sortOrder">The Placement's initial position among others sharing its exact Tier path.</param>
    /// <returns>The newly persisted <see cref="ActivityPlacement"/>.</returns>
    public async Task<ActivityPlacement> CreateActivityPlacementAsync(
        Guid eventId, Guid activityId, Guid tabId, Guid? subTabId = null, Guid? sectionId = null, Guid? subSectionId = null, int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        ActivityPlacement placement = ActivityPlacement.Create(eventId, activityId, tabId, subTabId, sectionId, subSectionId, sortOrder);

        dbContext.ActivityPlacements.Add(placement);
        await dbContext.SaveChangesAsync();
        return placement;
    }

    /// <summary>
    /// Creates and persists a new <see cref="InfoPagePlacement"/> from an already-resolved path (P5-24, #208),
    /// bypassing <see cref="InfoPagePlacementResourceDefinition"/> entirely.
    /// </summary>
    /// <param name="eventId">The Event to scope the Placement to.</param>
    /// <param name="infoPageId">The InfoPage being placed - see <see cref="CreateInfoPageAsync"/>.</param>
    /// <param name="tabId">The resolved Tab.</param>
    /// <param name="subTabId">The resolved Sub Tab, if any.</param>
    /// <returns>The newly persisted Placement.</returns>
    public async Task<InfoPagePlacement> CreateInfoPagePlacementAsync(
        Guid eventId, Guid infoPageId, Guid tabId, Guid? subTabId = null)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        InfoPagePlacement placement = InfoPagePlacement.Create(eventId, infoPageId, tabId, subTabId);

        dbContext.InfoPagePlacements.Add(placement);
        await dbContext.SaveChangesAsync();
        return placement;
    }

    /// <summary>
    /// Creates and persists a new <see cref="RoundRobin"/> on an already-resolved screen (P7-6, #150), bypassing
    /// <see cref="RoundRobinResourceDefinition"/> entirely - so it can be seeded onto an Event with no dates, or
    /// with values the resource would refuse.
    /// </summary>
    /// <param name="eventId">The Event to scope the Round Robin to.</param>
    /// <param name="tabId">The owning Tab.</param>
    /// <param name="subTabId">The owning Sub Tab, if any.</param>
    /// <param name="startsAt">Session 1's start. Omit for a fixed morning in 2026.</param>
    /// <param name="sessionMinutes">Each Session's length.</param>
    /// <param name="changeoverMinutes">The gap between Sessions.</param>
    /// <param name="sessionCount">How many Sessions.</param>
    /// <param name="name">The heading, or <see langword="null"/>.</param>
    /// <returns>The newly persisted Round Robin.</returns>
    public async Task<RoundRobin> CreateRoundRobinAsync(
        Guid eventId, Guid tabId, Guid? subTabId = null, DateTimeOffset? startsAt = null, int sessionMinutes = 40,
        int changeoverMinutes = 5, int sessionCount = 4, string? name = null)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        RoundRobin roundRobin = RoundRobin.Create(
            eventId, tabId, subTabId, startsAt ?? new DateTimeOffset(2026, 6, 13, 9, 0, 0, TimeSpan.Zero),
            sessionMinutes, changeoverMinutes, sessionCount, name);

        dbContext.RoundRobins.Add(roundRobin);
        await dbContext.SaveChangesAsync();
        return roundRobin;
    }

    /// <summary>
    /// Creates and persists a new <see cref="RoundRobinStation"/> (P7-9, #153), bypassing
    /// <see cref="RoundRobinStationResourceDefinition"/> entirely - so it can be seeded with any <paramref name="sortOrder"/>.
    /// </summary>
    /// <param name="eventId">The Event to scope the Station to.</param>
    /// <param name="roundRobinId">The Round Robin it takes part in - see <see cref="CreateRoundRobinAsync"/>.</param>
    /// <param name="sectionId">The Section that is the Station - see <see cref="CreateSectionUnderTabAsync"/>.</param>
    /// <param name="sortOrder">Its position among the Round Robin's Stations.</param>
    /// <returns>The newly persisted Station.</returns>
    public async Task<RoundRobinStation> CreateRoundRobinStationAsync(
        Guid eventId, Guid roundRobinId, Guid sectionId, int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        RoundRobinStation station = RoundRobinStation.Create(eventId, roundRobinId, sectionId, sortOrder);

        dbContext.RoundRobinStations.Add(station);
        await dbContext.SaveChangesAsync();
        return station;
    }

    /// <summary>
    /// Creates and persists a new <see cref="RoundRobinBreak"/> (P7-18, #247), bypassing
    /// <see cref="RoundRobinBreakResourceDefinition"/> entirely - so it can be seeded with values the resource would refuse.
    /// </summary>
    /// <param name="eventId">The Event to scope the Break to.</param>
    /// <param name="roundRobinId">The Round Robin it belongs to - see <see cref="CreateRoundRobinAsync"/>.</param>
    /// <param name="afterSession">The Session it follows.</param>
    /// <param name="minutes">How long it lasts.</param>
    /// <param name="label">Its name, or <see langword="null"/>.</param>
    /// <returns>The newly persisted Break.</returns>
    public async Task<RoundRobinBreak> CreateRoundRobinBreakAsync(
        Guid eventId, Guid roundRobinId, int afterSession, int minutes = 30, string? label = null)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        RoundRobinBreak roundRobinBreak = RoundRobinBreak.Create(eventId, roundRobinId, afterSession, minutes, label);

        dbContext.RoundRobinBreaks.Add(roundRobinBreak);
        await dbContext.SaveChangesAsync();
        return roundRobinBreak;
    }

    /// <summary>
    /// Creates and persists a <see cref="RoundRobinGroup"/> directly - for tests (P7-10, #154) that need a Group
    /// already taking part in a Round Robin, or that probe the schema without going through the resource.
    /// </summary>
    /// <param name="eventId">The Event the Round Robin belongs to.</param>
    /// <param name="roundRobinId">The Round Robin.</param>
    /// <param name="groupId">The Group taking part.</param>
    /// <param name="sortOrder">Its position among the Round Robin's Groups.</param>
    /// <returns>The newly persisted row.</returns>
    public async Task<RoundRobinGroup> CreateRoundRobinGroupAsync(
        Guid eventId, Guid roundRobinId, Guid groupId, int sortOrder = 0)
    {
        using IServiceScope scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        RoundRobinGroup row = RoundRobinGroup.Create(eventId, roundRobinId, groupId, sortOrder);

        dbContext.RoundRobinGroups.Add(row);
        await dbContext.SaveChangesAsync();
        return row;
    }

    /// <summary>
    /// A pre-formatted platform-wide <c>Admin</c> role claim (see <see cref="RoleClaimValue.Format"/>), ready
    /// to pass to <see cref="CreateUserClient"/> - for tests (P2-7, #16) exercising Admin-only access to
    /// <c>/api/events</c> without hand-building a <see cref="RoleGrantDto"/>.
    /// </summary>
    public static string AdminRoleClaim() =>
        RoleClaimValue.Format(new RoleGrantDto { Id = Guid.NewGuid(), RoleId = RoleIds.Admin, RoleName = RoleNames.Admin });

    /// <summary>
    /// A pre-formatted <c>Director</c> role claim scoped to <paramref name="eventId"/> (see
    /// <see cref="RoleClaimValue.Format"/>), ready to pass to <see cref="CreateUserClient"/> - for tests
    /// (P2-7, #16) exercising Director access scoped to one Event, without a real <c>UserRoles</c> row (Api
    /// authorizes from JWT claims alone, per ADR-0007's amendment).
    /// </summary>
    public static string DirectorRoleClaim(Guid eventId) => RoleClaimValue.Format(new RoleGrantDto
    {
        Id = Guid.NewGuid(), RoleId = RoleIds.Director, RoleName = RoleNames.Director, EventId = eventId
    });

    /// <summary>
    /// An <see cref="HttpClient"/> carrying only <c>X-Internal-Key</c> - what a genuine <c>/internal/*</c>
    /// caller sends (ADR-0022/0024), and what the JSON:API resource surface used to accept alone before this
    /// ticket. Use <see cref="CreateUserClient"/> for <c>/api/*</c> calls now that they additionally require
    /// a valid internal JWT.
    /// </summary>
    public HttpClient CreateAuthenticatedClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(InternalApiKeyDefaults.HeaderName, InternalApiKey);
        return client;
    }

    /// <summary>
    /// An <see cref="HttpClient"/> carrying both <c>X-Internal-Key</c> and a freshly-signed internal JWT
    /// (P2-5, #14) - what a real <c>Web</c> request to <c>/api/*</c> sends. Matches production shape: Web's
    /// <c>InternalApiKeyHandler</c> and <c>InternalApiClient</c> stack the same way.
    /// </summary>
    /// <param name="userId">The <c>sub</c>/<see cref="ClaimTypes.NameIdentifier"/> claim value. Defaults to a
    /// fresh <see cref="Guid"/> when omitted - most tests only care about the token being valid, not whose it is.</param>
    /// <param name="roleClaims">
    /// Zero or more pre-formatted <see cref="ClaimTypes.Role"/> claim values (see <see cref="RoleClaimValue.Format"/>)
    /// to include. Omit entirely to mint a token with no role claims - a deliberately valid case (see
    /// <c>InternalJwtAuthorizationShould</c>), since this policy proves identity only, not role possession.
    /// </param>
    public HttpClient CreateUserClient(string? userId = null, params string[] roleClaims)
    {
        HttpClient client = CreateAuthenticatedClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", MintToken(userId, roleClaims));
        return client;
    }

    /// <summary>
    /// Mints a signed internal JWT using the same shape <c>Api</c> validates against
    /// (<see cref="InternalJwtDefaults"/>), for tests exercising invalid tokens (wrong key, wrong
    /// issuer/audience, expired) that <see cref="CreateUserClient"/> can't produce.
    /// </summary>
    public static string MintToken(
        string? userId = null,
        IEnumerable<string>? roleClaims = null,
        string? signingKey = null,
        string? issuer = null,
        string? audience = null,
        DateTime? expires = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId ?? Guid.NewGuid().ToString()) };
        if (roleClaims is not null)
        {
            claims.AddRange(roleClaims.Select(claim => new Claim(ClaimTypes.Role, claim)));
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer ?? InternalJwtDefaults.Issuer,
            Audience = audience ?? InternalJwtDefaults.Audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = DateTime.UtcNow.AddMinutes(-1),
            Expires = expires ?? DateTime.UtcNow.Add(InternalJwtDefaults.Lifetime),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey ?? InternalJwtKey)),
                SecurityAlgorithms.HmacSha256)
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _connection.Dispose();

            if (Directory.Exists(_dataProtectionKeysDirectory))
            {
                Directory.Delete(_dataProtectionKeysDirectory, recursive: true);
            }
        }

        base.Dispose(disposing);
    }
}
