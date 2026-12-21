using System.Net;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using VirtualLeadersGuide.Web.Components.Shared;
using VirtualLeadersGuide.Web.Groups;

namespace VirtualLeadersGuide.Web.Tests;

/// <remarks>Covers a Group's row and its inline rename editor, <c>GroupRow.razor.cs</c> (P7-4, #148).</remarks>
public class GroupRowShould : BunitContext
{
    private const string ModulePath = "./Components/Shared/GroupRow.razor.js";

    private static readonly GroupDto Den1 = new()
    {
        Id = Guid.NewGuid(),
        EventId = Guid.NewGuid(),
        Name = "Den 1",
        SortOrder = 3
    };

    private int requested;
    private int ended;
    private int gone;
    private int denied;
    private GroupDto? renamed;

    /// <remarks>See <see cref="DashboardRenderingShould"/>'s constructor remarks.</remarks>
    public GroupRowShould() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Fact]
    public void ShowTheNameAndARenameButton_WhenNotEditing_ForRender()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent), isEditing: false);

        Assert.Equal("Den 1", cut.Find(".grp-name").TextContent);
        Assert.Equal("Rename", cut.Find("button[aria-label='Rename Den 1']").TextContent);
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void RaiseEditRequested_WhenRenameIsClicked_ForRender()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent), isEditing: false);

        cut.Find("button[aria-label='Rename Den 1']").Click();

        Assert.Equal(1, requested);
    }

    [Fact]
    public void ShowTheNameInALabelledField_WhenEditing_ForRender()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent));

        Assert.Equal("Den 1", cut.Find("input").GetAttribute("value"));
        Assert.Equal("Rename Den 1", cut.Find($"label[for='rename-{Den1.Id}']").TextContent);
        Assert.Empty(cut.FindAll(".grp-name"));
    }

    [Fact]
    public void FocusAndSelectTheField_WhenTheEditorOpens_ForOnAfterRenderAsync()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(ModulePath);
        module.SetupVoid("focusAndSelect", _ => true);

        RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent));

        module.VerifyInvoke("focusAndSelect");
    }

    [Fact]
    public void RaiseEditEnded_WhenCancelIsClicked_ForCancelAsync()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent));

        cut.FindAll("button").Single(button => button.TextContent == "Cancel").Click();

        Assert.Equal(1, ended);
        Assert.Null(renamed);
    }

    [Fact]
    public void RaiseEditEnded_WhenEscapeIsPressed_ForOnKeyDown()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent));

        cut.Find("input").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(1, ended);
    }

    [Fact]
    public void RaiseEditEnded_WhenEscapeIsPressedOnTheSaveButton_ForOnKeyDown()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent));

        cut.FindAll("button").Single(button => button.TextContent == "Save").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(1, ended);
    }

    [Fact]
    public async Task IgnoreCancelAndEscape_WhileASaveIsInFlight_ForCancelAsync()
    {
        var release = new TaskCompletionSource<HttpResponseMessage>();
        IRenderedComponent<GroupRow> cut = RenderRow(new HeldHttpMessageHandler(release.Task));
        cut.Find("input").Input("Den 5");

        Task submitted = cut.Find("form").TriggerEventAsync("onsubmit", EventArgs.Empty);
        cut.Find("input").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(0, ended);
        Assert.True(cut.FindAll("button").Single(button => button.TextContent == "Cancel").HasAttribute("disabled"));

        release.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        await submitted;

        Assert.Equal("Den 5", renamed?.Name);
        Assert.Equal(1, ended);
    }

    [Fact]
    public void IgnoreOtherKeys_WhenTyping_ForOnKeyDown()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NoContent));

        cut.Find("input").KeyDown(new KeyboardEventArgs { Key = "a" });

        Assert.Equal(0, ended);
    }

    [Fact]
    public void RaiseRenamedWithTheTrimmedNameAndEndTheEdit_WhenApiAcceptsIt_ForSaveAsync()
    {
        HttpMethod? method = null;
        string? path = null;
        IRenderedComponent<GroupRow> cut = RenderRow(new StubHttpMessageHandler(request =>
        {
            method = request.Method;
            path = request.RequestUri!.AbsolutePath;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }));

        Save(cut, "  Den 5  ");

        Assert.Equal(HttpMethod.Patch, method);
        Assert.Equal($"/api/groups/{Den1.Id}", path);
        Assert.Equal("Den 5", renamed?.Name);
        Assert.Equal(Den1.Id, renamed?.Id);
        Assert.Equal(Den1.EventId, renamed?.EventId);
        Assert.Equal(Den1.SortOrder, renamed?.SortOrder);
        Assert.Equal(1, ended);
    }

    [Fact]
    public void SendTheRename_WhenOnlyTheCaseChanges_ForSaveAsync()
    {
        bool requestSent = false;
        IRenderedComponent<GroupRow> cut = RenderRow(new StubHttpMessageHandler(_ =>
        {
            requestSent = true;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }));

        Save(cut, "DEN 1");

        Assert.True(requestSent);
        Assert.Equal("DEN 1", renamed?.Name);
    }

    [Theory]
    [InlineData("Den 1")]
    [InlineData("  Den 1  ")]
    public void EndTheEditWithoutARequest_WhenTheNameIsUnchanged_ForSaveAsync(string name)
    {
        bool requestSent = false;
        IRenderedComponent<GroupRow> cut = RenderRow(new StubHttpMessageHandler(_ =>
        {
            requestSent = true;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }));

        Save(cut, name);

        Assert.False(requestSent);
        Assert.Equal(1, ended);
        Assert.Null(renamed);
    }

    [Theory]
    [InlineData("", "Enter a name.")]
    [InlineData("   ", "Enter a name.")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "Name can't be longer than 50 characters.")]
    public void ShowAValidationMessageAndNeverSubmit_WhenTheNameIsInvalid_ForSaveAsync(string name, string expected)
    {
        bool requestSent = false;
        IRenderedComponent<GroupRow> cut = RenderRow(new StubHttpMessageHandler(_ =>
        {
            requestSent = true;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }));

        Save(cut, name);

        Assert.Contains(expected, WebUtility.HtmlDecode(cut.Markup), StringComparison.Ordinal);
        Assert.False(requestSent);
        Assert.Equal(0, ended);
    }

    [Fact]
    public void ShowTheDuplicateMessageAndKeepTheTypedName_WhenApiRespondsWithConflict_ForSaveAsync()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Conflict));

        Save(cut, "den 4");

        Assert.Equal(
            "“den 4” is already a Group on this Event. Names are unique per Event, ignoring case.",
            cut.Find("[role=alert]").TextContent);
        Assert.Equal("den 4", cut.Find("input").GetAttribute("value"));
        Assert.Null(renamed);
        Assert.Equal(0, ended);
    }

    [Fact]
    public void ClearTheDuplicateMessage_WhenTheNameIsEdited_ForOnNameChanged()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Conflict));
        Save(cut, "den 4");

        cut.Find("input").Input("den 5");

        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void ShowANameMessage_WhenApiRejectsTheNameAsInvalid_ForSaveAsync()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWithJson(HttpStatusCode.UnprocessableEntity, new
        {
            errors = new[] { new { status = "422", title = "Input validation failed.", source = new { pointer = "/data/attributes/name" } } }
        }));

        Save(cut, "Den 5");

        Assert.Equal(
            "That name can't be used. Group names are at most 50 characters.",
            cut.Find("[role=alert]").TextContent);
        Assert.Null(renamed);
    }

    [Fact]
    public void ShowTheGenericError_WhenTheInvalidResponseHasNoReadableBody_ForSaveAsync()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.UnprocessableEntity));

        Save(cut, "Den 5");

        Assert.Equal("Something went wrong renaming this Group. Try again.", cut.Find("[role=alert]").TextContent);
    }

    [Fact]
    public void ShowTheGenericError_WhenTheGroupStoreThrows_ForSaveAsync()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.ThrowingOn(() => new HttpRequestException("simulated Api outage")));

        Save(cut, "Den 5");

        Assert.Equal("Something went wrong renaming this Group. Try again.", cut.Find("[role=alert]").TextContent);
        Assert.Equal(0, ended);
    }

    [Fact]
    public void RaiseGone_WhenApiRespondsWithNotFound_ForSaveAsync()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.NotFound));

        Save(cut, "Den 5");

        Assert.Equal(1, gone);
        Assert.Null(renamed);
    }

    [Fact]
    public void RaiseDenied_WhenApiRespondsWithForbidden_ForSaveAsync()
    {
        IRenderedComponent<GroupRow> cut = RenderRow(StubHttpMessageHandler.RespondingWith(HttpStatusCode.Forbidden));

        Save(cut, "Den 5");

        Assert.Equal(1, denied);
        Assert.Null(renamed);
    }

    /// <remarks>Answers with <paramref name="response"/> whenever it completes, so a test can act while a request is in flight.</remarks>
    private sealed class HeldHttpMessageHandler(Task<HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            response;
    }

    private static void Save(IRenderedComponent<GroupRow> cut, string name)
    {
        cut.Find("input").Input(name);
        cut.Find("form").Submit();
    }

    private IRenderedComponent<GroupRow> RenderRow(HttpMessageHandler handler, bool isEditing = true)
    {
        Services.AddSingleton(ApiClientTestFactory.CreateGroupClient(handler));

        return Render<GroupRow>(parameters => parameters
            .Add(row => row.Group, Den1)
            .Add(row => row.IsEditing, isEditing)
            .Add(row => row.OnEditRequested, () => requested++)
            .Add(row => row.OnEditEnded, () => ended++)
            .Add(row => row.OnRenamed, (GroupDto group) => renamed = group)
            .Add(row => row.OnGone, () => gone++)
            .Add(row => row.OnDenied, () => denied++));
    }
}
