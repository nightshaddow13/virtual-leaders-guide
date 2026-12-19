using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using VirtualLeadersGuide.Web.Components.Pages;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Covers the Groups screen, <c>GroupList.razor.cs</c> (P7-2, #146).</remarks>
public class GroupListShould : BunitContext
{
    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public GroupListShould() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Fact]
    public void ShowDenied_WhenTheEventReadIsForbidden_ForOnParametersSetAsync()
    {
        IRenderedComponent<GroupList> cut = RenderPage(
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden),
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound));

        Assert.Contains("You don't have access to this Event", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowUnavailable_WhenTheEventStoreThrows_ForOnParametersSetAsync()
    {
        IRenderedComponent<GroupList> cut = RenderPage(
            StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("simulated Api outage")),
            StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound));

        Assert.Contains("Something went wrong loading this page", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void NotifyAndClearTheField_WhenTheGroupIsCreated_ForAddAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(Created());

        Add(cut, "Den 1");

        NotificationMessage message = Assert.Single(Services.GetRequiredService<NotificationService>().Messages);
        Assert.Equal("Group added", message.Summary);
        Assert.Equal(NotificationSeverity.Success, message.Severity);
        Assert.True(string.IsNullOrEmpty(cut.Find("#Name").GetAttribute("value")));
        Assert.DoesNotContain("Enter a name.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheDuplicateMessageAndKeepTheTypedName_WhenApiRespondsWithConflict_ForAddAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Conflict));

        Add(cut, "Den 4");

        Assert.Equal(
            "“Den 4” is already a Group on this Event. Names are unique per Event, ignoring case.",
            cut.Find("[role=alert]").TextContent);
        Assert.Equal("Den 4", cut.Find("#Name").GetAttribute("value"));
    }

    [Fact]
    public void ClearTheDuplicateMessage_WhenTheNameIsEdited_ForOnNameChanged()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Conflict));
        Add(cut, "Den 4");

        cut.Find("#Name").Input("Den 5");

        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void ShowDenied_WhenApiRespondsWithForbiddenOnCreate_ForAddAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden));

        Add(cut, "Den 1");

        Assert.Contains("You don't have access to this Event", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowAGenericError_WhenTheCreateFailsOtherwise_ForAddAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(StubHttpMessageHandler.RespondingWith(HttpStatusCode.InternalServerError));

        Add(cut, "Den 1");

        Assert.Equal("Something went wrong adding this Group. Try again.", cut.Find("[role=alert]").TextContent);
    }

    [Theory]
    [InlineData("/data/attributes/eventId", "This Event no longer exists. Try again from the dashboard.")]
    [InlineData("/data/attributes/name", "That name can't be used. Group names are at most 50 characters.")]
    [InlineData("/data/attributes/other", "Something went wrong adding this Group. Try again.")]
    public void ShowAMessageForTheRejectedField_WhenApiRespondsWithInvalid_ForAddAsync(string pointer, string expected)
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[] { new { status = "422", title = "Input validation failed.", source = new { pointer } } }
        }));

        Add(cut, "Den 1");

        Assert.Equal(expected, cut.Find("[role=alert]").TextContent);
    }

    [Fact]
    public void ShowTheGenericError_WhenTheInvalidResponseHasNoReadableBody_ForAddAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(StubHttpMessageHandler.RespondingWith(HttpStatusCode.UnprocessableEntity));

        Add(cut, "Den 1");

        Assert.Equal("Something went wrong adding this Group. Try again.", cut.Find("[role=alert]").TextContent);
    }

    [Theory]
    [InlineData("", "Enter a name.")]
    [InlineData("   ", "Enter a name.")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "Name can't be longer than 50 characters.")]
    public void ShowAValidationMessageAndNeverSubmit_WhenTheNameIsInvalid_ForAddAsync(string name, string expected)
    {
        bool requestSent = false;
        IRenderedComponent<GroupList> cut = RenderReadyPage(new StubHttpMessageHandler(_ =>
        {
            requestSent = true;
            return new HttpResponseMessage(HttpStatusCode.Conflict);
        }));

        Add(cut, name);

        Assert.Contains(expected, System.Net.WebUtility.HtmlDecode(cut.Markup), StringComparison.Ordinal);
        Assert.False(requestSent);
    }

    [Fact]
    public void ListTheGroupsInResponseOrder_WhenTheEventHasGroups_ForOnParametersSetAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(Created(), "Den 2", "Den 1", "Webelos Patrol");

        Assert.Equal(["Den 2", "Den 1", "Webelos Patrol"], cut.FindAll("li.grp-row").Select(row => row.TextContent));
        Assert.Empty(cut.FindAll(".grp-empty"));
    }

    [Fact]
    public void ShowTheEmptyState_WhenTheEventHasNoGroups_ForOnParametersSetAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(Created());

        Assert.Contains("No Groups yet", cut.Find(".grp-empty").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("ul.grp-list"));
    }

    [Theory]
    [InlineData(0, "SHARED BY EVERY ROUND ROBIN ON THIS EVENT")]
    [InlineData(1, "1 GROUP · SHARED BY EVERY ROUND ROBIN ON THIS EVENT")]
    [InlineData(3, "3 GROUPS · SHARED BY EVERY ROUND ROBIN ON THIS EVENT")]
    public void CountTheGroupsInTheCaption_ForCaptionText(int count, string expected)
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(
            Created(), [.. Enumerable.Range(1, count).Select(number => $"Den {number}")]);

        Assert.Equal(expected, cut.Find(".grp-caption").TextContent);
    }

    [Fact]
    public void ShowDenied_WhenTheGroupReadIsForbidden_ForOnParametersSetAsync()
    {
        IRenderedComponent<GroupList> cut = RenderPage(EventFound(), StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden));

        Assert.Contains("You don't have access to this Event", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void ShowUnavailable_WhenTheGroupStoreThrows_ForOnParametersSetAsync()
    {
        IRenderedComponent<GroupList> cut = RenderPage(
            EventFound(), StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("simulated Api outage")));

        Assert.Contains("Something went wrong loading this page", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void AppendTheNewGroupAndUpdateTheCaption_WhenTheGroupIsCreated_ForAddAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(Created(), "Den 2");

        Add(cut, "Den 1");

        Assert.Equal(["Den 2", "Den 1"], cut.FindAll("li.grp-row").Select(row => row.TextContent));
        Assert.StartsWith("2 GROUPS", cut.Find(".grp-caption").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void KeepTheList_WhenApiRespondsWithConflict_ForAddAsync()
    {
        IRenderedComponent<GroupList> cut = RenderReadyPage(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Conflict), "Den 4");

        Add(cut, "den 4");

        Assert.Equal(["Den 4"], cut.FindAll("li.grp-row").Select(row => row.TextContent));
    }

    private static void Add(IRenderedComponent<GroupList> cut, string name)
    {
        cut.Find("#Name").Input(name);
        cut.Find("form").Submit();
    }

    /// <remarks>GETs answer with a list of <paramref name="existing"/> Group names; every other request goes to <paramref name="createHandler"/>.</remarks>
    private IRenderedComponent<GroupList> RenderReadyPage(HttpMessageHandler createHandler, params string[] existing) =>
        RenderPage(EventFound(), RoutedGroupHandler(createHandler, existing));

    private static StubHttpMessageHandler EventFound() =>
        StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new
        {
            data = new
            {
                type = "events",
                id = Guid.NewGuid().ToString(),
                attributes = new
                {
                    name = "Fall Camporee",
                    slug = "fall-camporee",
                    passcode = "TigerLantern",
                    status = "Draft",
                    startsAt = (DateTimeOffset?)null,
                    endsAt = (DateTimeOffset?)null
                }
            }
        });

    private static StubHttpMessageHandler RoutedGroupHandler(HttpMessageHandler createHandler, string[] existing)
    {
        var createInvoker = new HttpMessageInvoker(createHandler);
        return new StubHttpMessageHandler(request => request.Method == HttpMethod.Get
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(GroupCollection(existing)) }
            : createInvoker.SendAsync(request, CancellationToken.None).GetAwaiter().GetResult());
    }

    private static object GroupCollection(string[] names) => new
    {
        data = names.Select((name, index) => new
        {
            type = "groups",
            id = Guid.NewGuid().ToString(),
            attributes = new { eventId = Guid.NewGuid(), name, sortOrder = index }
        })
    };

    private IRenderedComponent<GroupList> RenderPage(HttpMessageHandler eventHandler, HttpMessageHandler groupHandler)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateEventClient(eventHandler));
        Services.AddSingleton(ApiClientTestFactory.CreateGroupClient(groupHandler));
        RadzenTestServices.RegisterRadzenComponentsHost(Services);
        Bunit.TestDoubles.BunitAuthorizationContext auth = this.AddAuthorization();
        auth.SetAuthorized("admin-1");
        auth.SetRoles("Admin");

        return Render<GroupList>(parameters => parameters.Add(component => component.EventId, Guid.NewGuid()));
    }

    private static StubHttpMessageHandler Created() => StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.Created, new
    {
        data = new
        {
            type = "groups",
            id = Guid.NewGuid().ToString(),
            attributes = new { eventId = Guid.NewGuid(), name = "Den 1", sortOrder = 0 }
        }
    });
}
