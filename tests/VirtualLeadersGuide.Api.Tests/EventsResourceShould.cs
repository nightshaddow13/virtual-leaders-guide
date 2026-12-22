using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Api.Data;
using VirtualLeadersGuide.Identity.Contracts;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Positive coverage for <c>/api/events</c> (P2-7, #16): <c>EventResourceDefinition</c>'s Admin/Director
/// scoping. Doesn't repeat <c>DomainAuthorizationEntitiesAreNotJsonApiResourcesShould</c>'s negative case for
/// <c>roles</c>/<c>userRoles</c>, or <c>InternalJwtAuthorizationShould</c>'s identity-forwarding policy tests
/// (this class only ever calls <see cref="ApiWebApplicationFactory.CreateUserClient"/>, never an
/// X-Internal-Key-only client). Grants are simulated entirely via pre-formatted role claims
/// (<see cref="ApiWebApplicationFactory.AdminRoleClaim"/>/<see cref="ApiWebApplicationFactory.DirectorRoleClaim"/>)
/// rather than real <c>UserRoles</c> rows - Api authorizes from JWT claims alone (ADR-0007's amendment).
/// </remarks>
/// <remarks>
/// Status coverage (P2-20, #115) leans on a few facts worth stating once rather than per test: every
/// single-resource <c>GET</c>/<c>PATCH</c> (by id) computes the effective <see cref="EventStatus"/> in memory
/// after materialization (<see cref="EventResourceDefinition.OnSerialize"/>,
/// <see cref="EventResourceDefinition.ValidateStatusTransitionAsync"/>,
/// <see cref="EventResourceDefinition.CheckForConflictsAsync"/>'s Name check), never via a SQL-level
/// <see cref="DateTimeOffset"/> inequality - only <em>collection</em>-level filtering needs
/// <c>EventStatusFilterRewriter</c>'s SQLite provider-detection fallback (ADR-0053), so these tests are
/// unaffected by that limitation regardless of provider. A single-resource request also never status-narrows
/// (<see cref="EventResourceDefinition.OnApplyFilter"/>), which is what makes a Past/Cancelled Event
/// "reachable by direct URL" true. Where a Name-reuse test gives its terminal Event an explicit, distinct
/// Slug, it's because two Events sharing a Name otherwise derive the identical default Slug
/// (<see cref="ApiWebApplicationFactory.CreateEventAsync"/>'s remarks) - without it, the new Event's own
/// auto-derived Slug would collide and 409 for an unrelated reason, masking whether the Name-reuse rule
/// under test actually works.
/// </remarks>
/// <remarks>
/// PasscodeVersion coverage (P4-2, #72; ADR-0057): a <c>PATCH</c> that actually changes the decrypted
/// Passcode gets <c>200</c>, not the <c>204</c> an ordinary Save gets - JsonApiDotNetCore's own rule for a
/// write that changes an attribute beyond what the client sent (here, <see cref="Event.PasscodeVersion"/>).
/// <c>EventEditor.razor</c> pre-fills its Passcode field with the Event's current value and resends it on
/// every Save whether or not the Admin changed it, so the bump has to key off the decrypted value actually
/// differing, not off <c>Passcode</c> merely being targeted -
/// <c>LeavePasscodeVersionUnchanged_WhenAPatchResendsTheSamePasscode_ForPatch</c> is the regression test for
/// exactly that; an ordinary Save that never names Passcode at all is the separate, simpler case right after it.
/// </remarks>
/// <remarks>
/// Name filtering (P2.1-8, #205): every fragment matches the stored case on purpose, since EF Core's SQLite
/// provider translates <c>contains</c> case-sensitively - ignoring case is proven in
/// <c>VirtualLeadersGuide.E2E.Tests</c> (ADR-0053). The repeated-<c>filter=</c> test is why <c>ApiEventClient</c> composes
/// one <c>and(...)</c>: JsonApiDotNetCore ORs repeated parameters.
/// </remarks>
public class EventsResourceShould : IAsyncLifetime
{
    private const string JsonApiMediaType = "application/vnd.api+json";

    private ApiWebApplicationFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiWebApplicationFactory();
        await _factory.InitializeDatabaseAsync();
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task SucceedWithCreated_WhenAdminCreatesAnEventWithOnlyAName_ForPost()
    {
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new { type = "events", attributes = new { name = $"Fall Camporee {Guid.NewGuid()}" } }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        JsonElement attributes = await AttributesOfAsync(response);
        Assert.False(string.IsNullOrWhiteSpace(attributes.GetProperty("slug").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(attributes.GetProperty("passcode").GetString()));
    }

    [Fact]
    public async Task SucceedWithOk_WhenAdminReadsAnyEvent_ForGetSingle()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenAdminUpdatesAnyEvent_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { name = $"Renamed {Guid.NewGuid()}" }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task IncrementPasscodeVersion_WhenAPatchActuallyChangesPasscode_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(passcode: "TigerLantern");
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { passcode = "NewPasscode" }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement attributes = await AttributesOfAsync(response);
        Assert.Equal(2, attributes.GetProperty("passcodeVersion").GetInt32());
    }

    [Fact]
    public async Task LeavePasscodeVersionUnchanged_WhenAPatchResendsTheSamePasscode_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(passcode: "TigerLantern");
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { name = $"Renamed {Guid.NewGuid()}", passcode = "TigerLantern" }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        HttpResponseMessage getResponse = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");
        JsonElement attributes = await AttributesOfAsync(getResponse);
        Assert.Equal(1, attributes.GetProperty("passcodeVersion").GetInt32());
    }

    [Fact]
    public async Task LeavePasscodeVersionUnchanged_WhenAPatchDoesNotNamePasscode_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(passcode: "TigerLantern");
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { name = $"Renamed {Guid.NewGuid()}" }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        HttpResponseMessage getResponse = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");
        JsonElement attributes = await AttributesOfAsync(getResponse);
        Assert.Equal(1, attributes.GetProperty("passcodeVersion").GetInt32());
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenAdminDeletesAnyEvent_ForDelete()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <remarks>
    /// Tab/SubTab/Section/SubSection/ActivityPlacement (P5-11, #96) carry no cascading FK to Event at all
    /// (see <see cref="VirtualLeadersGuideDbContext.ConfigureTabs"/>'s remarks for why) - this is the
    /// HTTP-level proof that <see cref="EventResourceDefinition.DeleteTierAndPlacementSubtreeAsync"/>'s
    /// explicit bulk cleanup does the job a DB cascade can't here, covering every level of the tree at once.
    /// </remarks>
    [Fact]
    public async Task DeleteItsWholeTierAndPlacementSubtree_WhenAdminDeletesAnEvent_ForDelete()
    {
        Event @event = await _factory.CreateEventAsync();
        Activity activity = await _factory.CreateActivityAsync(@event.Id);
        Tab tab = await _factory.CreateTabAsync(@event.Id);
        SubTab subTab = await _factory.CreateSubTabAsync(@event.Id, tab.Id);
        Section section = await _factory.CreateSectionUnderSubTabAsync(@event.Id, subTab.Id);
        SubSection subSection = await _factory.CreateSubSectionAsync(@event.Id, section.Id);
        ActivityPlacement placement = await _factory.CreateActivityPlacementAsync(
            @event.Id, activity.Id, tab.Id, subTab.Id, section.Id, subSection.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Assert.False(await db.ActivityPlacements.AsNoTracking().AnyAsync(p => p.Id == placement.Id));
        Assert.False(await db.SubSections.AsNoTracking().AnyAsync(ss => ss.Id == subSection.Id));
        Assert.False(await db.Sections.AsNoTracking().AnyAsync(s => s.Id == section.Id));
        Assert.False(await db.SubTabs.AsNoTracking().AnyAsync(st => st.Id == subTab.Id));
        Assert.False(await db.Tabs.AsNoTracking().AnyAsync(t => t.Id == tab.Id));
    }

    [Fact]
    public async Task DeleteItsRoundRobins_WhenAdminDeletesAnEvent_ForDelete()
    {
        Event @event = await _factory.CreateEventAsync();
        Tab tab = await _factory.CreateTabAsync(@event.Id);
        SubTab subTab = await _factory.CreateSubTabAsync(@event.Id, tab.Id);
        RoundRobin onBareTab = await _factory.CreateRoundRobinAsync(@event.Id, tab.Id);
        RoundRobin onSubTab = await _factory.CreateRoundRobinAsync(@event.Id, tab.Id, subTab.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Assert.False(await db.RoundRobins.AsNoTracking().AnyAsync(r => r.Id == onBareTab.Id || r.Id == onSubTab.Id));
        Assert.False(await db.SubTabs.AsNoTracking().AnyAsync(s => s.Id == subTab.Id));
        Assert.False(await db.Tabs.AsNoTracking().AnyAsync(t => t.Id == tab.Id));
    }

    [Fact]
    public async Task DeleteItsStations_WhenAdminDeletesAnEvent_ForDelete()
    {
        Event @event = await _factory.CreateEventAsync();
        Tab tab = await _factory.CreateTabAsync(@event.Id);
        Section section = await _factory.CreateSectionUnderTabAsync(@event.Id, tab.Id);
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(@event.Id, tab.Id);
        await _factory.CreateRoundRobinStationAsync(@event.Id, roundRobin.Id, section.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Assert.False(await db.RoundRobinStations.AsNoTracking().AnyAsync());
        Assert.False(await db.Sections.AsNoTracking().AnyAsync(s => s.Id == section.Id));
    }

    [Fact]
    public async Task DeleteItsGroupsAndTheirParticipation_WhenAdminDeletesAnEvent_ForDelete()
    {
        Event @event = await _factory.CreateEventAsync();
        Tab tab = await _factory.CreateTabAsync(@event.Id);
        RoundRobin roundRobin = await _factory.CreateRoundRobinAsync(@event.Id, tab.Id);
        Group group = await _factory.CreateGroupAsync(@event.Id);
        await _factory.CreateRoundRobinGroupAsync(@event.Id, roundRobin.Id, group.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Assert.False(await db.RoundRobinGroups.AsNoTracking().AnyAsync());
        Assert.False(await db.Groups.AsNoTracking().AnyAsync(g => g.Id == group.Id));
    }

    [Fact]
    public async Task SucceedWithOk_WhenAnAssignedDirectorReadsTheirEvent_ForGetSingle()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(@event.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnAssignedDirectorUpdatesTheirEvent_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(@event.Id);
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { name = $"Renamed {Guid.NewGuid()}" }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenADirectorAttemptsToCreateAnEvent_ForPost()
    {
        Event existing = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(existing.Id);
        var body = new { data = new { type = "events", attributes = new { name = $"New Event {Guid.NewGuid()}" } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnAssignedDirectorAttemptsToDeleteTheirEvent_ForDelete()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(@event.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorReadsAnotherEvent_ForGetSingle()
    {
        Event other = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/events/{other.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorUpdatesAnotherEvent_ForPatch()
    {
        Event other = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(Guid.NewGuid());
        var body = new
        {
            data = new
            {
                type = "events", id = other.Id.ToString(),
                attributes = new { name = $"Renamed {Guid.NewGuid()}" }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{other.Id}", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnUnassignedDirectorDeletesAnotherEvent_ForDelete()
    {
        Event other = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(Guid.NewGuid());

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{other.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithNotFound_WhenAdminDeletesANonexistentEvent_ForDelete()
    {
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <remarks>
    /// HTTP-level counterpart to <c>EventSchemaShould.CascadeDeleteEventScopedGrants_WhenTheEventIsDeleted_ForSaveChanges</c>,
    /// which only proves the cascade at the DbContext level - this proves it fires through the actual
    /// JsonApiDotNetCore delete pipeline too (P2-17, #112; ADR-0044's Question 14).
    /// </remarks>
    [Fact]
    public async Task CascadeDeleteTheDirectorsGrant_WhenAdminDeletesAnEventWithAnAssignedDirector_ForDelete()
    {
        Event @event = await _factory.CreateEventAsync();
        ApplicationUser director = await _factory.CreateUserAsync();
        UserRole grant = await _factory.CreateGrantAsync(director.Id, RoleIds.Director, @event.Id);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using IServiceScope scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<VirtualLeadersGuideDbContext>();
        Assert.False(await dbContext.DomainUserRoles.AnyAsync(g => g.Id == grant.Id));
    }

    [Fact]
    public async Task ReturnOnlyTheAssignedEvent_WhenADirectorListsEvents_ForGetCollection()
    {
        Event assigned = await _factory.CreateEventAsync();
        await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(assigned.Id);

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, "/api/events");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement[] data = document.RootElement.GetProperty("data").EnumerateArray().ToArray();
        Assert.Single(data);
        Assert.Equal(assigned.Id.ToString(), data[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task ReturnAnEmptyCollection_WhenACallerWithNoRoleClaimsListsEvents_ForGetCollection()
    {
        await _factory.CreateEventAsync();
        using HttpClient client = _factory.CreateUserClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, "/api/events");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(document.RootElement.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task RejectWithForbidden_WhenACallerWithNoRoleClaimsReadsAnEvent_ForGetSingle()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = _factory.CreateUserClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithConflict_WhenCreatingAnEventWhoseNameDerivesToAnAlreadyUsedSlug_ForPost()
    {
        Event existing = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new { data = new { type = "events", attributes = new { name = existing.Name.ToUpperInvariant() } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/name", "/data/attributes/slug");
    }

    [Fact]
    public async Task RejectWithConflict_WhenUpdatingAnEventsNameToOneAlreadyInUse_ForPatch()
    {
        Event existing = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = other.Id.ToString(),
                attributes = new { name = existing.Name.ToUpperInvariant() }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{other.Id}", body);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/name");
    }

    [Fact]
    public async Task RejectWithConflict_WhenUpdatingAnEventsSlugToOneAlreadyInUse_ForPatch()
    {
        Event existing = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = other.Id.ToString(),
                attributes = new { slug = existing.Slug }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{other.Id}", body);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/slug");
    }

    [Fact]
    public async Task RejectWithConflict_WhenUpdatingAnEventToANameAndSlugBothAlreadyInUse_ForPatch()
    {
        Event existing = await _factory.CreateEventAsync();
        Event other = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = other.Id.ToString(),
                attributes = new { name = existing.Name, slug = existing.Slug }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{other.Id}", body);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/name", "/data/attributes/slug");
    }

    [Fact]
    public async Task SucceedWithCreated_WhenAdminCreatesAnEventWithBothDates_ForPost()
    {
        using HttpClient client = AdminClient();
        var startsAt = new DateTimeOffset(2026, 6, 12, 9, 0, 0, TimeSpan.FromHours(-5));
        var endsAt = new DateTimeOffset(2026, 6, 14, 17, 0, 0, TimeSpan.FromHours(-5));
        var body = new
        {
            data = new
            {
                type = "events",
                attributes = new { name = $"Fall Camporee {Guid.NewGuid()}", startsAt, endsAt }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        JsonElement attributes = await AttributesOfAsync(response);
        Assert.Equal(startsAt.ToUniversalTime(), attributes.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(endsAt.ToUniversalTime(), attributes.GetProperty("endsAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenAdminSetsAnEndOnAnEventThatAlreadyHasAStart_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(startsAt: DateTimeOffset.UtcNow);
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { endsAt = DateTimeOffset.UtcNow.AddDays(1) }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenEndEqualsStart_ForPatch()
    {
        var startsAt = DateTimeOffset.UtcNow;
        Event @event = await _factory.CreateEventAsync(startsAt: startsAt);
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { endsAt = startsAt }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/endsAt");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenEndPrecedesStart_ForPatch()
    {
        var startsAt = DateTimeOffset.UtcNow;
        Event @event = await _factory.CreateEventAsync(startsAt: startsAt);
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { endsAt = startsAt.AddDays(-1) }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/endsAt");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenAnEndIsSetOnAnEventWithNoStart_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { endsAt = DateTimeOffset.UtcNow }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/startsAt");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenClearingStartWhileEndRemainsSet_ForPatch()
    {
        var startsAt = DateTimeOffset.UtcNow;
        Event @event = await _factory.CreateEventAsync(startsAt: startsAt);
        using HttpClient adminClient = AdminClient();
        await SendAsync(adminClient, HttpMethod.Patch, $"/api/events/{@event.Id}",
            new { data = new { type = "events", id = @event.Id.ToString(), attributes = new { endsAt = startsAt.AddDays(1) } } });

        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { startsAt = (DateTimeOffset?)null }
            }
        };
        HttpResponseMessage response = await SendAsync(adminClient, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/startsAt");
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenClearingBothDates_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(startsAt: DateTimeOffset.UtcNow);
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { startsAt = (DateTimeOffset?)null, endsAt = (DateTimeOffset?)null }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        HttpResponseMessage getResponse = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");
        JsonElement attributes = await AttributesOfAsync(getResponse);
        Assert.Equal(JsonValueKind.Null, attributes.GetProperty("startsAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, attributes.GetProperty("endsAt").ValueKind);
    }

    [Fact]
    public async Task PersistAsUtc_WhenCreatingAnEventWithANonUtcOffset_ForPost()
    {
        using HttpClient client = AdminClient();
        var startsAt = new DateTimeOffset(2026, 6, 12, 9, 0, 0, TimeSpan.FromHours(9));
        var body = new
        {
            data = new { type = "events", attributes = new { name = $"Fall Camporee {Guid.NewGuid()}", startsAt } }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        JsonElement attributes = await AttributesOfAsync(response);
        DateTimeOffset returned = attributes.GetProperty("startsAt").GetDateTimeOffset();
        Assert.Equal(TimeSpan.Zero, returned.Offset);
        Assert.Equal(startsAt.ToUniversalTime(), returned);
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnAssignedDirectorSetsDates_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(@event.Id);
        var body = new
        {
            data = new
            {
                type = "events", id = @event.Id.ToString(),
                attributes = new { startsAt = DateTimeOffset.UtcNow }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReturnDraft_WhenAdminCreatesAnEventWithNoExplicitStatus_ForPost()
    {
        using HttpClient client = AdminClient();
        var body = new { data = new { type = "events", attributes = new { name = $"Fall Camporee {Guid.NewGuid()}" } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        JsonElement attributes = await AttributesOfAsync(response);
        Assert.Equal("Draft", attributes.GetProperty("status").GetString());
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenAPostBodySetsStatus_ForPost()
    {
        using HttpClient client = AdminClient();
        var body = new
        {
            data = new
            {
                type = "events",
                attributes = new { name = $"Fall Camporee {Guid.NewGuid()}", status = "Live" }
            }
        };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/status");
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenAdminMarksADraftEventLive_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new
        { data = new { type = "events", id = @event.Id.ToString(), attributes = new { status = "Live" } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        HttpResponseMessage getResponse = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");
        Assert.Equal("Live", (await AttributesOfAsync(getResponse)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenAdminCancelsALiveEvent_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(status: EventStatus.Live);
        using HttpClient client = AdminClient();
        var body = new
        { data = new { type = "events", id = @event.Id.ToString(), attributes = new { status = "Cancelled" } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        HttpResponseMessage getResponse = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");
        Assert.Equal("Cancelled", (await AttributesOfAsync(getResponse)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenAdminRePatchesTheSameStatus_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(status: EventStatus.Live);
        using HttpClient client = AdminClient();
        var body = new
        { data = new { type = "events", id = @event.Id.ToString(), attributes = new { status = "Live" } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Theory]
    [InlineData(EventStatus.Draft, "Cancelled")]
    [InlineData(EventStatus.Live, "Draft")]
    [InlineData(EventStatus.Draft, "Past")]
    [InlineData(EventStatus.Live, "Past")]
    [InlineData(EventStatus.Cancelled, "Live")]
    [InlineData(EventStatus.Cancelled, "Draft")]
    public async Task RejectWithUnprocessableEntity_WhenAnIllegalStatusTransitionIsAttempted_ForPatch(
        EventStatus from, string to)
    {
        Event @event = await _factory.CreateEventAsync(status: from);
        using HttpClient client = AdminClient();
        var body = new
        { data = new { type = "events", id = @event.Id.ToString(), attributes = new { status = to } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/status");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenCancellingAnAlreadyElapsedLiveEvent_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(
            startsAt: DateTimeOffset.UtcNow.AddDays(-2), endsAt: DateTimeOffset.UtcNow.AddDays(-1),
            status: EventStatus.Live);
        using HttpClient client = AdminClient();
        var body = new
        { data = new { type = "events", id = @event.Id.ToString(), attributes = new { status = "Cancelled" } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/status");
    }

    [Fact]
    public async Task RejectWithUnprocessableEntity_WhenNamingPastOnAnAlreadyElapsedLiveEvent_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync(
            startsAt: DateTimeOffset.UtcNow.AddDays(-2), endsAt: DateTimeOffset.UtcNow.AddDays(-1),
            status: EventStatus.Live);
        using HttpClient client = AdminClient();
        var body = new
        { data = new { type = "events", id = @event.Id.ToString(), attributes = new { status = "Past" } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        await AssertErrorPointersAsync(response, "/data/attributes/status");
    }

    [Fact]
    public async Task RejectWithForbidden_WhenAnAssignedDirectorChangesStatus_ForPatch()
    {
        Event @event = await _factory.CreateEventAsync();
        using HttpClient client = DirectorClient(@event.Id);
        var body = new
        { data = new { type = "events", id = @event.Id.ToString(), attributes = new { status = "Live" } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{@event.Id}", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReturnPast_WhenALiveEventsEndHasElapsed_ForGetSingle()
    {
        Event @event = await _factory.CreateEventAsync(
            startsAt: DateTimeOffset.UtcNow.AddDays(-2), endsAt: DateTimeOffset.UtcNow.AddDays(-1),
            status: EventStatus.Live);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");

        Assert.Equal("Past", (await AttributesOfAsync(response)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task ReturnDraft_WhenADraftEventsEndHasElapsed_ForGetSingle()
    {
        Event @event = await _factory.CreateEventAsync(
            startsAt: DateTimeOffset.UtcNow.AddDays(-2), endsAt: DateTimeOffset.UtcNow.AddDays(-1));
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");

        Assert.Equal("Draft", (await AttributesOfAsync(response)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task ReturnLive_WhenALiveEventHasNoEnd_ForGetSingle()
    {
        Event @event = await _factory.CreateEventAsync(status: EventStatus.Live);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/events/{@event.Id}");

        Assert.Equal("Live", (await AttributesOfAsync(response)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task ExcludeCancelledEvents_WhenNoStatusFilterIsSupplied_ForGetCollection()
    {
        Event visible = await _factory.CreateEventAsync();
        Event cancelled = await _factory.CreateEventAsync(status: EventStatus.Cancelled);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, "/api/events");

        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] ids = document.RootElement.GetProperty("data").EnumerateArray()
            .Select(e => e.GetProperty("id").GetString()!).ToArray();
        Assert.Contains(visible.Id.ToString(), ids);
        Assert.DoesNotContain(cancelled.Id.ToString(), ids);
    }

    [Fact]
    public async Task IncludeCancelledEvents_WhenFilteringOnCancelled_ForGetCollection()
    {
        Event cancelled = await _factory.CreateEventAsync(status: EventStatus.Cancelled);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, "/api/events?filter=equals(status,'Cancelled')");

        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] ids = document.RootElement.GetProperty("data").EnumerateArray()
            .Select(e => e.GetProperty("id").GetString()!).ToArray();
        Assert.Contains(cancelled.Id.ToString(), ids);
    }

    [Fact]
    public async Task ExcludeCancelledEvents_WhenFilteringOnDraft_ForGetCollection()
    {
        Event draft = await _factory.CreateEventAsync();
        Event cancelled = await _factory.CreateEventAsync(status: EventStatus.Cancelled);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, "/api/events?filter=equals(status,'Draft')");

        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] ids = document.RootElement.GetProperty("data").EnumerateArray()
            .Select(e => e.GetProperty("id").GetString()!).ToArray();
        Assert.Contains(draft.Id.ToString(), ids);
        Assert.DoesNotContain(cancelled.Id.ToString(), ids);
    }

    [Fact]
    public async Task IncludeAnUndatedLiveEvent_WhenFilteringOnLive_ForGetCollection()
    {
        Event live = await _factory.CreateEventAsync(status: EventStatus.Live);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, "/api/events?filter=equals(status,'Live')");

        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] ids = document.RootElement.GetProperty("data").EnumerateArray()
            .Select(e => e.GetProperty("id").GetString()!).ToArray();
        Assert.Contains(live.Id.ToString(), ids);
    }

    [Fact]
    public async Task ReturnOnlyMatchingEvents_WhenFilteringOnNameContains_ForGetCollection()
    {
        Event match = await _factory.CreateEventAsync(name: $"Camporee {Guid.NewGuid()}");
        Event other = await _factory.CreateEventAsync(name: $"Klondike {Guid.NewGuid()}");
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, "/api/events?filter=contains(name,'Camporee')&page[size]=100");

        string[] ids = await IdsOfAsync(response);
        Assert.Contains(match.Id.ToString(), ids);
        Assert.DoesNotContain(other.Id.ToString(), ids);
    }

    [Fact]
    public async Task ReturnOnlyTheAssignedMatch_WhenADirectorFiltersOnNameContains_ForGetCollection()
    {
        string shared = $"Shared {Guid.NewGuid():n}";
        Event assigned = await _factory.CreateEventAsync(name: $"{shared} A");
        await _factory.CreateEventAsync(name: $"{shared} B");
        using HttpClient client = DirectorClient(assigned.Id);

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, $"/api/events?filter=contains(name,'{shared}')");

        Assert.Equal([assigned.Id.ToString()], await IdsOfAsync(response));
    }

    [Fact]
    public async Task HideACancelledMatch_WhenFilteringOnNameContainsWithNoStatusFilter_ForGetCollection()
    {
        string shared = $"Shared {Guid.NewGuid():n}";
        Event draft = await _factory.CreateEventAsync(name: $"{shared} A");
        await _factory.CreateEventAsync(name: $"{shared} B", status: EventStatus.Cancelled);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, $"/api/events?filter=contains(name,'{shared}')");

        Assert.Equal([draft.Id.ToString()], await IdsOfAsync(response));
    }

    [Fact]
    public async Task ApplyBothTerms_WhenAStatusAndANameAreComposedWithAnd_ForGetCollection()
    {
        string shared = $"Shared {Guid.NewGuid():n}";
        await _factory.CreateEventAsync(name: $"{shared} A");
        Event cancelled = await _factory.CreateEventAsync(name: $"{shared} B", status: EventStatus.Cancelled);
        await _factory.CreateEventAsync(status: EventStatus.Cancelled);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, $"/api/events?filter=and(equals(status,'Cancelled'),contains(name,'{shared}'))");

        Assert.Equal([cancelled.Id.ToString()], await IdsOfAsync(response));
    }

    [Fact]
    public async Task MatchEitherTerm_WhenTheFilterParameterIsRepeated_ForGetCollection()
    {
        string shared = $"Shared {Guid.NewGuid():n}";
        Event named = await _factory.CreateEventAsync(name: $"{shared} A");
        Event cancelled = await _factory.CreateEventAsync(status: EventStatus.Cancelled);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(
            client, HttpMethod.Get, $"/api/events?filter=equals(status,'Cancelled')&filter=contains(name,'{shared}')");

        string[] ids = await IdsOfAsync(response);
        Assert.Contains(named.Id.ToString(), ids);
        Assert.Contains(cancelled.Id.ToString(), ids);
    }

    private static async Task<string[]> IdsOfAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("data").EnumerateArray()
            .Select(e => e.GetProperty("id").GetString()!).ToArray();
    }

    [Fact]
    public async Task SucceedWithOk_WhenReadingACancelledEventDirectly_ForGetSingle()
    {
        Event cancelled = await _factory.CreateEventAsync(status: EventStatus.Cancelled);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/events/{cancelled.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SucceedWithCreated_WhenReusingACancelledEventsName_ForPost()
    {
        Event cancelled = await _factory.CreateEventAsync(
            status: EventStatus.Cancelled, slug: $"cancelled-{Guid.NewGuid():n}");
        using HttpClient client = AdminClient();
        var body = new { data = new { type = "events", attributes = new { name = cancelled.Name } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task SucceedWithCreated_WhenReusingAnEffectivelyPastEventsName_ForPost()
    {
        Event elapsed = await _factory.CreateEventAsync(
            startsAt: DateTimeOffset.UtcNow.AddDays(-2), endsAt: DateTimeOffset.UtcNow.AddDays(-1),
            status: EventStatus.Live, slug: $"elapsed-{Guid.NewGuid():n}");
        using HttpClient client = AdminClient();
        var body = new { data = new { type = "events", attributes = new { name = elapsed.Name } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, "/api/events", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenRenamingAnEventToACancelledEventsName_ForPatch()
    {
        Event cancelled = await _factory.CreateEventAsync(
            status: EventStatus.Cancelled, slug: $"cancelled-{Guid.NewGuid():n}");
        Event draft = await _factory.CreateEventAsync();
        using HttpClient client = AdminClient();
        var body = new
        { data = new { type = "events", id = draft.Id.ToString(), attributes = new { name = cancelled.Name } } };

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Patch, $"/api/events/{draft.Id}", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task SucceedWithNoContent_WhenAdminDeletesACancelledEvent_ForDelete()
    {
        Event cancelled = await _factory.CreateEventAsync(status: EventStatus.Cancelled);
        using HttpClient client = AdminClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/events/{cancelled.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private HttpClient AdminClient() =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.AdminRoleClaim()]);

    private HttpClient DirectorClient(Guid eventId) =>
        _factory.CreateUserClient(roleClaims: [ApiWebApplicationFactory.DirectorRoleClaim(eventId)]);

    private static async Task AssertErrorPointersAsync(HttpResponseMessage response, params string[] expectedPointers)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string[] actualPointers = document.RootElement.GetProperty("errors").EnumerateArray()
            .Select(error => error.GetProperty("source").GetProperty("pointer").GetString()!)
            .ToArray();
        Assert.Equal(expectedPointers.Order(), actualPointers.Order());
    }

    private static async Task<JsonElement> AttributesOfAsync(HttpResponseMessage response)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("data").GetProperty("attributes").Clone();
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string requestUri, object? body = null)
    {
        using var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonApiMediaType));

        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonApiMediaType);
        }

        return await client.SendAsync(request);
    }
}
