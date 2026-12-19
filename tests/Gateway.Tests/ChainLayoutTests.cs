using System.Security.Claims;
using Gateway.DeskPreferences;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Gateway.Tests;

public sealed class ChainLayoutTests
{
    private sealed class ChainLayoutBookForTests : IChainLayoutBook
    {
        public Dictionary<string, ChainLayoutPreference> Saved { get; } = [];

        public Task<ChainLayoutPreference?> ReadAsync(string user) => Task.FromResult(Saved.GetValueOrDefault(user));

        public Task SaveAsync(string user, ChainLayoutPreference layout)
        {
            Saved[user] = layout;
            return Task.CompletedTask;
        }
    }

    private static DefaultHttpContext SignedInAs(string? subject) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(subject is null ? [] : [new Claim("sub", subject)], "cookie")) };

    private static ChainLayoutPreference Layout(string[]? sets = null, Dictionary<string, int>? widths = null, int? threshold = 2) =>
        new(sets ?? ["signals", "delta"], true, false, widths ?? new Dictionary<string, int> { ["call-Delta"] = 90 }, threshold);

    [Fact]
    public async Task A_user_reads_back_the_chain_layout_saved_under_their_own_identity_and_nothing_before()
    {
        var book = new ChainLayoutBookForTests();
        var layout = Layout();

        (await ChainLayoutEndpoints.ReadAsync(SignedInAs("client-1"), book)).ShouldBeOfType<Ok<ChainLayoutPreference>>().Value.ShouldBeNull();
        (await ChainLayoutEndpoints.SaveAsync(SignedInAs("client-1"), book, layout)).ShouldBeOfType<NoContent>();

        (await ChainLayoutEndpoints.ReadAsync(SignedInAs("client-1"), book)).ShouldBeOfType<Ok<ChainLayoutPreference>>().Value.ShouldBe(layout);
        (await ChainLayoutEndpoints.ReadAsync(SignedInAs("trader-1"), book)).ShouldBeOfType<Ok<ChainLayoutPreference>>().Value.ShouldBeNull();
    }

    [Fact]
    public async Task A_session_without_a_subject_neither_reads_nor_saves_and_a_malformed_layout_is_refused()
    {
        var book = new ChainLayoutBookForTests();

        (await ChainLayoutEndpoints.ReadAsync(SignedInAs(null), book)).ShouldBeOfType<UnauthorizedHttpResult>();
        (await ChainLayoutEndpoints.SaveAsync(SignedInAs(null), book, Layout())).ShouldBeOfType<UnauthorizedHttpResult>();
        (await ChainLayoutEndpoints.SaveAsync(SignedInAs("trader-1"), book, Layout(widths: new() { ["call-Delta"] = 10 }))).ShouldBeOfType<BadRequest<string>>();
        book.Saved.ShouldBeEmpty();
    }

    [Fact]
    public void A_layout_is_bounded_in_sets_widths_names_and_threshold()
    {
        ChainLayouts.IsValid(Layout()).ShouldBeTrue();
        ChainLayouts.IsValid(Layout(threshold: null)).ShouldBeTrue();
        ChainLayouts.IsValid(Layout(threshold: 101)).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(threshold: -1)).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(sets: [.. Enumerable.Range(0, ChainLayouts.MostColumnSets + 1).Select(index => $"set{index}")])).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(sets: [new string('x', ChainLayouts.MostCharactersPerName + 1)])).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(sets: [""])).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(widths: new() { ["call-Delta"] = ChainLayouts.WidestColumn + 1 })).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(widths: Enumerable.Range(0, ChainLayouts.MostColumnWidths + 1).ToDictionary(index => $"c{index}", _ => 90))).ShouldBeFalse();
        ChainLayouts.IsValid(new ChainLayoutPreference(null, true, true, [], 2)).ShouldBeFalse();
        ChainLayouts.IsValid(null).ShouldBeFalse();
        ChainLayouts.KeyOf("ada").ShouldBe("desk:chain-layout:ada");
    }

    [Fact]
    public void Every_set_and_every_width_must_hold_and_the_bounds_themselves_are_allowed()
    {
        ChainLayouts.IsValid(Layout(sets: ["signals", ""])).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(sets: [new string('x', ChainLayouts.MostCharactersPerName)])).ShouldBeTrue();
        ChainLayouts.IsValid(Layout(widths: new() { ["call-Delta"] = 90, ["put-Delta"] = ChainLayouts.WidestColumn + 1 })).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(widths: new() { ["call-Delta"] = 90, [""] = 90 })).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(widths: new() { ["call-Delta"] = ChainLayouts.NarrowestColumn, ["put-Delta"] = ChainLayouts.WidestColumn })).ShouldBeTrue();
        ChainLayouts.IsValid(Layout(widths: new() { ["call-Delta"] = ChainLayouts.NarrowestColumn - 1 })).ShouldBeFalse();
        ChainLayouts.IsValid(Layout(threshold: 0)).ShouldBeTrue();
        ChainLayouts.IsValid(Layout(threshold: 100)).ShouldBeTrue();
        ChainLayouts.IsValid(Layout(sets: [.. Enumerable.Range(0, ChainLayouts.MostColumnSets).Select(index => $"set{index}")])).ShouldBeTrue();
        ChainLayouts.IsValid(Layout(widths: Enumerable.Range(0, ChainLayouts.MostColumnWidths).ToDictionary(index => $"c{index}", _ => 90))).ShouldBeTrue();
    }

    [Fact]
    public async Task A_refused_layout_is_told_its_bounds()
    {
        var refusal = (await ChainLayoutEndpoints.SaveAsync(SignedInAs("trader-1"), new ChainLayoutBookForTests(), Layout(threshold: 101))).ShouldBeOfType<BadRequest<string>>();

        refusal.Value.ShouldBe($"At most {ChainLayouts.MostColumnSets} column sets and {ChainLayouts.MostColumnWidths} column widths between {ChainLayouts.NarrowestColumn} and {ChainLayouts.WidestColumn} pixels, names of at most {ChainLayouts.MostCharactersPerName} characters.");
    }
}
