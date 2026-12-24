using System.Security.Claims;
using Gateway.DeskPreferences;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Gateway.Tests;

public sealed class DeskLayoutTests
{
    private sealed class DeskLayoutBookForTests : IDeskLayoutBook
    {
        public Dictionary<string, DeskLayout> Saved { get; } = [];

        public Task<DeskLayout?> ReadAsync(string trader) => Task.FromResult(Saved.GetValueOrDefault(trader));

        public Task SaveAsync(string trader, DeskLayout layout)
        {
            Saved[trader] = layout;
            return Task.CompletedTask;
        }
    }

    private static DefaultHttpContext SignedInAs(string? subject) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(subject is null ? [] : [new Claim("sub", subject)], "cookie")) };

    [Fact]
    public async Task A_trader_reads_back_the_layout_saved_under_their_own_identity_and_the_default_before()
    {
        var book = new DeskLayoutBookForTests();
        var layout = new DeskLayout("sheets", 35);

        (await DeskLayoutEndpoints.ReadAsync(SignedInAs("trader-1"), book)).ShouldBeOfType<Ok<DeskLayout>>().Value.ShouldBe(DeskLayouts.Default);
        (await DeskLayoutEndpoints.SaveAsync(SignedInAs("trader-1"), book, layout)).ShouldBeOfType<NoContent>();

        (await DeskLayoutEndpoints.ReadAsync(SignedInAs("trader-1"), book)).ShouldBeOfType<Ok<DeskLayout>>().Value.ShouldBe(layout);
        (await DeskLayoutEndpoints.ReadAsync(SignedInAs("trader-2"), book)).ShouldBeOfType<Ok<DeskLayout>>().Value.ShouldBe(DeskLayouts.Default);
    }

    [Fact]
    public async Task A_session_without_a_subject_neither_reads_nor_saves_a_layout_and_a_malformed_one_is_refused()
    {
        var book = new DeskLayoutBookForTests();

        (await DeskLayoutEndpoints.ReadAsync(SignedInAs(null), book)).ShouldBeOfType<UnauthorizedHttpResult>();
        (await DeskLayoutEndpoints.SaveAsync(SignedInAs(null), book, new DeskLayout("sheets", 35))).ShouldBeOfType<UnauthorizedHttpResult>();
        (await DeskLayoutEndpoints.SaveAsync(SignedInAs("trader-1"), book, new DeskLayout("chart", 35))).ShouldBeOfType<BadRequest<string>>();
        book.Saved.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("none", 20, true)]
    [InlineData("positions", 70, true)]
    [InlineData("assistant", 35, true)]
    [InlineData("quoteRequests", 19, false)]
    [InlineData("sheets", 71, false)]
    [InlineData("chart", 40, false)]
    [InlineData(null, 40, false)]
    public void A_layout_names_a_known_side_panel_with_a_bounded_width(string? sidePanel, int percent, bool isValid)
    {
        DeskLayouts.IsValid(new DeskLayout(sidePanel, percent)).ShouldBe(isValid);
        DeskLayouts.IsValid(new DeskLayout("sheets", null)).ShouldBeFalse();
        DeskLayouts.IsValid(null).ShouldBeFalse();
    }
}
