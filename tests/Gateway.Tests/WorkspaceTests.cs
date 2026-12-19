using System.Security.Claims;
using Gateway.DeskPreferences;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Gateway.Tests;

public sealed class WorkspaceTests
{
    private sealed class WorkspaceBookForTests : IWorkspaceBook
    {
        public Dictionary<string, UserWorkspaces> Saved { get; } = [];

        public Task<UserWorkspaces?> ReadAsync(string user) => Task.FromResult(Saved.GetValueOrDefault(user));

        public Task SaveAsync(string user, UserWorkspaces workspaces)
        {
            Saved[user] = workspaces;
            return Task.CompletedTask;
        }
    }

    private static DefaultHttpContext SignedInAs(string? subject) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(subject is null ? [] : [new Claim("sub", subject)], "cookie")) };

    private static WorkspaceWidget Widget(string id = "chain-1", string kind = "chain", int x = 0, int y = 0, int width = 8, int height = 12) => new(id, kind, x, y, width, height);

    private static Workspace Workspace(string id = "morning", string name = "Morning", params WorkspaceWidget[] widgets) =>
        new(id, name, widgets.Length == 0 ? [Widget(), Widget("smile-1", "smile", 8, 0, 4, 6)] : widgets);

    private static UserWorkspaces Workspaces(string active = "morning", params Workspace[] workspaces) =>
        new(active, workspaces.Length == 0 ? [Workspace()] : workspaces);

    [Fact]
    public async Task A_user_reads_back_their_own_workspaces_and_nothing_before_saving()
    {
        var book = new WorkspaceBookForTests();
        var saved = Workspaces("expiry", Workspace(), Workspace("expiry", "Expiry"));

        (await WorkspaceEndpoints.ReadAsync(SignedInAs("client-1"), book)).ShouldBeOfType<Ok<UserWorkspaces>>().Value.ShouldBeNull();
        (await WorkspaceEndpoints.SaveAsync(SignedInAs("client-1"), book, saved)).ShouldBeOfType<NoContent>();

        (await WorkspaceEndpoints.ReadAsync(SignedInAs("client-1"), book)).ShouldBeOfType<Ok<UserWorkspaces>>().Value.ShouldBe(saved);
        (await WorkspaceEndpoints.ReadAsync(SignedInAs("trader-1"), book)).ShouldBeOfType<Ok<UserWorkspaces>>().Value.ShouldBeNull();
    }

    [Fact]
    public async Task A_session_without_a_subject_neither_reads_nor_saves_and_a_malformed_document_is_refused_with_its_bounds()
    {
        var book = new WorkspaceBookForTests();

        (await WorkspaceEndpoints.ReadAsync(SignedInAs(null), book)).ShouldBeOfType<UnauthorizedHttpResult>();
        (await WorkspaceEndpoints.SaveAsync(SignedInAs(null), book, Workspaces())).ShouldBeOfType<UnauthorizedHttpResult>();
        var refusal = (await WorkspaceEndpoints.SaveAsync(SignedInAs("trader-1"), book, Workspaces("elsewhere"))).ShouldBeOfType<BadRequest<string>>();
        refusal.Value.ShouldBe("From 1 to 10 workspaces with distinct identifiers, one of them active, each named in at most 40 characters, with at most 12 widgets among chain, smile, sheets, quoteRequests, positions, markets, ownTrades placed on a grid of 12 columns.");
        book.Saved.ShouldBeEmpty();
        Gateway.DeskPreferences.Workspaces.KeyOf("ada").ShouldBe("desk:workspaces:ada");
    }

    [Fact]
    public void Workspaces_are_bounded_in_number_and_identified_once_with_one_of_them_active()
    {
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces()).ShouldBeTrue();
        Gateway.DeskPreferences.Workspaces.IsValid(null).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(new UserWorkspaces("morning", [])).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(new UserWorkspaces(null, [Workspace()])).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(new UserWorkspaces("morning", null)).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", Workspace(), Workspace())).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("w0", [.. Enumerable.Range(0, 10).Select(index => Workspace($"w{index}", $"W{index}"))])).ShouldBeTrue();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("w0", [.. Enumerable.Range(0, 11).Select(index => Workspace($"w{index}", $"W{index}"))])).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(new UserWorkspaces("morning", [Workspace(), null])).ShouldBeFalse();
    }

    [Theory]
    [InlineData("morning", "Morning", true)]
    [InlineData("expiry_2026-12", "  Expiry  ", true)]
    [InlineData("", "Morning", false)]
    [InlineData("has space", "Morning", false)]
    [InlineData("morning", "", false)]
    [InlineData("morning", "   ", false)]
    [InlineData("0123456789012345678901234567890123456789", "Morning", true)]
    [InlineData("01234567890123456789012345678901234567890", "Morning", false)]
    [InlineData("morning", "0123456789012345678901234567890123456789", true)]
    [InlineData("morning", "01234567890123456789012345678901234567890", false)]
    public void A_workspace_has_a_short_identifier_and_a_name(string id, string name, bool isValid) =>
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces(id, Workspace(id, name))).ShouldBe(isValid);

    [Fact]
    public void A_workspace_holds_at_most_12_widgets_identified_once()
    {
        Workspace Holding(int count) => Workspace("morning", "Morning", [.. Enumerable.Range(0, count).Select(index => Widget($"widget-{index}"))]);

        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", Holding(12))).ShouldBeTrue();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", Holding(13))).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", Workspace("morning", "Morning", Widget(), Widget()))).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", new Workspace("morning", "Morning", null))).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", new Workspace("morning", "Morning", [null]))).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", new Workspace("morning", "Morning", []))).ShouldBeTrue();
    }

    [Theory]
    [InlineData("chain", 0, 0, 12, 1, true)]
    [InlineData("ownTrades", 11, 200, 1, 40, true)]
    [InlineData("pricing-sheet", 0, 0, 4, 4, false)]
    [InlineData("chain", 0, 0, 0, 4, false)]
    [InlineData("chain", 0, 0, 13, 4, false)]
    [InlineData("chain", 1, 0, 12, 4, false)]
    [InlineData("chain", -1, 0, 4, 4, false)]
    [InlineData("chain", 0, -1, 4, 4, false)]
    [InlineData("chain", 0, 201, 4, 4, false)]
    [InlineData("chain", 0, 0, 4, 0, false)]
    [InlineData("chain", 0, 0, 4, 41, false)]
    public void A_widget_is_a_known_view_placed_inside_the_grid_of_12_columns(string kind, int x, int y, int width, int height, bool isValid) =>
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", Workspace("morning", "Morning", Widget("w", kind, x, y, width, height)))).ShouldBe(isValid);

    [Fact]
    public void A_widget_without_an_identifier_or_a_kind_is_refused()
    {
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", Workspace("morning", "Morning", new WorkspaceWidget(null, "chain", 0, 0, 4, 4)))).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", Workspace("morning", "Morning", new WorkspaceWidget("w", null, 0, 0, 4, 4)))).ShouldBeFalse();
        Gateway.DeskPreferences.Workspaces.IsValid(Workspaces("morning", Workspace("morning", "Morning", Widget("bad id")))).ShouldBeFalse();
    }
}
