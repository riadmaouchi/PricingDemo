using System.Security.Claims;
using Gateway.Authentication;
using Gateway.DeskPreferences;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Gateway.Tests;

public sealed class FavouriteChainTests
{
    private sealed class FavouriteChainBookForTests : IFavouriteChainBook
    {
        public Dictionary<string, FavouriteChain[]> Saved { get; } = [];

        public Task<FavouriteChain[]> ReadAsync(string trader) => Task.FromResult(Saved.GetValueOrDefault(trader, []));

        public Task SaveAsync(string trader, FavouriteChain[] chains)
        {
            Saved[trader] = chains;
            return Task.CompletedTask;
        }
    }

    private static DefaultHttpContext SignedInAs(string? subject) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(subject is null ? [] : [new Claim("sub", subject)], "cookie")) };

    [Fact]
    public async Task A_trader_reads_back_the_favourites_saved_under_their_own_identity()
    {
        var book = new FavouriteChainBookForTests();
        FavouriteChain[] favourites = [new("BTC", "2026-12-25"), new("ETH", "2027-03-26")];

        (await FavouriteChainEndpoints.SaveAsync(SignedInAs("trader-1"), book, favourites)).ShouldBeOfType<NoContent>();
        var read = await FavouriteChainEndpoints.ReadAsync(SignedInAs("trader-1"), book);
        var someoneElse = await FavouriteChainEndpoints.ReadAsync(SignedInAs("trader-2"), book);

        read.ShouldBeOfType<Ok<FavouriteChain[]>>().Value.ShouldBe(favourites);
        someoneElse.ShouldBeOfType<Ok<FavouriteChain[]>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_session_without_a_subject_neither_reads_nor_saves_favourites()
    {
        var book = new FavouriteChainBookForTests();

        (await FavouriteChainEndpoints.ReadAsync(SignedInAs(null), book)).ShouldBeOfType<UnauthorizedHttpResult>();
        (await FavouriteChainEndpoints.SaveAsync(SignedInAs(null), book, [])).ShouldBeOfType<UnauthorizedHttpResult>();
        book.Saved.ShouldBeEmpty();
    }

    [Fact]
    public async Task Malformed_favourites_are_refused_and_nothing_is_saved()
    {
        var book = new FavouriteChainBookForTests();

        (await FavouriteChainEndpoints.SaveAsync(SignedInAs("trader-1"), book, [new("btc", "2026-12-25")])).ShouldBeOfType<BadRequest<string>>();
        book.Saved.ShouldBeEmpty();
    }

    [Fact]
    public void Favourites_are_at_most_twelve_distinct_chains_of_an_upper_case_symbol_and_an_iso_expiry()
    {
        FavouriteChains.AreValid([]).ShouldBeTrue();
        FavouriteChains.AreValid([new("BTC", "2026-12-25"), new("HYPE", "2027-01-29")]).ShouldBeTrue();
        FavouriteChains.AreValid([.. Enumerable.Range(1, 12).Select(day => new FavouriteChain("BTC", $"2026-12-{day:00}"))]).ShouldBeTrue();
        FavouriteChains.AreValid([.. Enumerable.Range(1, 13).Select(day => new FavouriteChain("BTC", $"2026-12-{day:00}"))]).ShouldBeFalse();
        FavouriteChains.AreValid(null).ShouldBeFalse();
        FavouriteChains.AreValid([new("BTC", "2026-12-25"), new("BTC", "2026-12-25")]).ShouldBeFalse();
        FavouriteChains.AreValid([new("BTC", "25/12/2026")]).ShouldBeFalse();
        FavouriteChains.AreValid([new("", "2026-12-25")]).ShouldBeFalse();
        FavouriteChains.AreValid([new("BTC-USD", "2026-12-25")]).ShouldBeFalse();
        FavouriteChains.AreValid([new("ABCDEFGHIJKLM", "2026-12-25")]).ShouldBeFalse();
        FavouriteChains.AreValid([null]).ShouldBeFalse();
        FavouriteChains.AreValid([new(null, "2026-12-25")]).ShouldBeFalse();
        FavouriteChains.AreValid([new("BTC", null)]).ShouldBeFalse();
        FavouriteChains.KeyOf("trader-1").ShouldBe("desk:favourite-chains:trader-1");
    }

    [Theory]
    [InlineData("/api/instruments/underlyings", true)]
    [InlineData("/hubs/option-chains", true)]
    [InlineData("/bff/favourite-chains", true)]
    [InlineData("/bff/pricing-sheets", true)]
    [InlineData("/bff/desk-layout", true)]
    [InlineData("/bff/chain-layout", true)]
    [InlineData("/bff/workspaces", true)]
    [InlineData("/bff/handover-notes", true)]
    [InlineData("/bff/web-vitals", true)]
    [InlineData("/bff/screen-delays", true)]
    [InlineData("/bff/clock", true)]
    [InlineData("/bff/login", false)]
    [InlineData("/", false)]
    public void Calls_made_by_the_desk_are_answered_instead_of_redirected_to_sign_in(string path, bool isCalledByTheDesk) =>
        BackendForFrontendAuthentication.IsCalledByTheDesk(path).ShouldBe(isCalledByTheDesk);

    [Theory]
    [InlineData("/api/positions/", 401, true)]
    [InlineData("/bff/favourite-chains", 401, true)]
    [InlineData("/bff/web-vitals", 401, true)]
    [InlineData("/", 200, false)]
    public async Task A_desk_call_without_a_session_is_answered_401_instead_of_being_sent_to_sign_in(string path, int status, bool isHandled)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var redirect = new Microsoft.AspNetCore.Authentication.OpenIdConnect.RedirectContext(
            context,
            new Microsoft.AspNetCore.Authentication.AuthenticationScheme("OpenIdConnect", null, typeof(Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectHandler)),
            new Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions(),
            new Microsoft.AspNetCore.Authentication.AuthenticationProperties());

        await BackendForFrontendAuthentication.AnswerDeskCallsInsteadOfSigningIn(redirect);

        context.Response.StatusCode.ShouldBe(status);
        redirect.Handled.ShouldBe(isHandled);
        context.Response.ContentType.ShouldBe(isHandled ? RefusedCalls.MediaType : null);
    }
}
