using System.Net;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Web.Components.Shared;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>bUnit coverage of <see cref="EventPageGate"/> (P7-6, #150), the access gate behind the Screens and Round Robin pages.</remarks>
public class EventPageGateShould : BunitContext
{
    private static object EventResource(Guid id) => new
    {
        type = "events", id = id.ToString(),
        attributes = new { name = "Fall Camporee", slug = "fall-camporee", passcode = "TigerLantern", status = "Draft", startsAt = (DateTimeOffset?)null, endsAt = (DateTimeOffset?)null }
    };

    private IRenderedComponent<EventPageGate> RenderGate(HttpMessageHandler eventHandler, string? role)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateEventClient(eventHandler));
        RadzenTestServices.RegisterRadzenComponentsHost(Services);
        Bunit.TestDoubles.BunitAuthorizationContext auth = this.AddAuthorization();
        auth.SetAuthorized("user-1");
        if (role is not null)
        {
            auth.SetRoles(role);
        }

        return Render<EventPageGate>(parameters => parameters
            .Add(c => c.EventId, Guid.NewGuid())
            .Add(c => c.ChildContent, gate => builder => builder.AddContent(0, $"inside:{gate.Event.Name}:admin={gate.IsAdmin}")));
    }

    [Fact]
    public void RenderItsContentWithTheEventAndTheRole_WhenTheEventIsReadable()
    {
        Guid id = Guid.NewGuid();

        IRenderedComponent<EventPageGate> cut = RenderGate(
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(id) }), "Admin");

        Assert.Contains("inside:Fall Camporee:admin=True", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ReportANonAdminViewer_WhenADirectorOpensTheEvent()
    {
        IRenderedComponent<EventPageGate> cut = RenderGate(
            StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.OK, new { data = EventResource(Guid.NewGuid()) }), "Director");

        Assert.Contains("admin=False", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void SendAViewerWithNoRoleToNoAccess_AndRenderNothing()
    {
        IRenderedComponent<EventPageGate> cut = RenderGate(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound), role: null);

        Assert.EndsWith("Account/NoAccess", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.DoesNotContain("inside:", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheDeniedPanelInPlaceOfItsContent_WhenTheEventIsOutsideTheViewersAccess()
    {
        IRenderedComponent<EventPageGate> cut = RenderGate(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden), "Director");

        Assert.Contains("You don't have access to this Event", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("inside:", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowTheUnavailablePanelInPlaceOfItsContent_WhenTheEventStoreThrows()
    {
        IRenderedComponent<EventPageGate> cut = RenderGate(
            StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("down")), "Admin");

        Assert.Contains("Something went wrong loading this Event", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("inside:", cut.Markup, StringComparison.Ordinal);
    }
}
