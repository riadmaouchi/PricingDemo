using System.Security.Claims;
using Gateway.DeskPreferences;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Gateway.Tests;

public sealed class PricingSheetTests
{
    private sealed class PricingSheetBookForTests : IPricingSheetBook
    {
        public Dictionary<string, SavedPricingSheet[]> Saved { get; } = [];

        public Task<SavedPricingSheet[]> ReadAsync(string trader) => Task.FromResult(Saved.GetValueOrDefault(trader, []));

        public Task SaveAsync(string trader, SavedPricingSheet[] sheets)
        {
            Saved[trader] = sheets;
            return Task.CompletedTask;
        }
    }

    private static DefaultHttpContext SignedInAs(string? subject) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(subject is null ? [] : [new Claim("sub", subject)], "cookie")) };

    private static PricingSheetLine Line(string id = "r1", string right = "Call", string side = "Buy", string strike = "60000") =>
        new(id, "BTC", "2026-12-25", strike, right, "2", side);

    [Fact]
    public async Task A_trader_reads_back_the_sheets_saved_under_their_own_identity()
    {
        var book = new PricingSheetBookForTests();
        SavedPricingSheet[] sheets = [new("Christmas spread", [Line(), Line("r2", "Put", "Sell")])];

        (await PricingSheetEndpoints.SaveAsync(SignedInAs("trader-1"), book, sheets)).ShouldBeOfType<NoContent>();

        (await PricingSheetEndpoints.ReadAsync(SignedInAs("trader-1"), book)).ShouldBeOfType<Ok<SavedPricingSheet[]>>().Value.ShouldBe(sheets);
        (await PricingSheetEndpoints.ReadAsync(SignedInAs("trader-2"), book)).ShouldBeOfType<Ok<SavedPricingSheet[]>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_session_without_a_subject_neither_reads_nor_saves_sheets()
    {
        var book = new PricingSheetBookForTests();

        (await PricingSheetEndpoints.ReadAsync(SignedInAs(null), book)).ShouldBeOfType<UnauthorizedHttpResult>();
        (await PricingSheetEndpoints.SaveAsync(SignedInAs(null), book, [])).ShouldBeOfType<UnauthorizedHttpResult>();
        book.Saved.ShouldBeEmpty();
    }

    [Fact]
    public async Task Malformed_sheets_are_refused_and_nothing_is_saved()
    {
        var book = new PricingSheetBookForTests();

        (await PricingSheetEndpoints.SaveAsync(SignedInAs("trader-1"), book, [new("sheet", [Line(side: "Short")])])).ShouldBeOfType<BadRequest<string>>();
        book.Saved.ShouldBeEmpty();
    }

    [Fact]
    public void Sheets_are_bounded_in_number_rows_and_cell_length_with_known_rights_and_sides()
    {
        SavedPricingSheets.AreValid([]).ShouldBeTrue();
        SavedPricingSheets.AreValid([new(null, [Line(strike: "")])]).ShouldBeTrue();
        SavedPricingSheets.AreValid([.. Enumerable.Range(0, SavedPricingSheets.MostSheets).Select(sheet => new SavedPricingSheet($"s{sheet}", []))]).ShouldBeTrue();
        SavedPricingSheets.AreValid([.. Enumerable.Range(0, SavedPricingSheets.MostSheets + 1).Select(sheet => new SavedPricingSheet($"s{sheet}", []))]).ShouldBeFalse();
        SavedPricingSheets.AreValid([new("big", [.. Enumerable.Range(0, SavedPricingSheets.MostRowsPerSheet).Select(row => Line($"r{row}"))])]).ShouldBeTrue();
        SavedPricingSheets.AreValid([new("big", [.. Enumerable.Range(0, SavedPricingSheets.MostRowsPerSheet + 1).Select(row => Line($"r{row}"))])]).ShouldBeFalse();
        SavedPricingSheets.AreValid(null).ShouldBeFalse();
        SavedPricingSheets.AreValid([null]).ShouldBeFalse();
        SavedPricingSheets.AreValid([new("rows missing", null)]).ShouldBeFalse();
        SavedPricingSheets.AreValid([new("sheet", [null])]).ShouldBeFalse();
        SavedPricingSheets.AreValid([new("sheet", [Line(id: "")])]).ShouldBeFalse();
        SavedPricingSheets.AreValid([new("sheet", [Line(right: "Straddle")])]).ShouldBeFalse();
        SavedPricingSheets.AreValid([new("sheet", [Line(side: "Short")])]).ShouldBeFalse();
        SavedPricingSheets.AreValid([new("sheet", [Line(strike: new string('9', SavedPricingSheets.MostCharactersPerCell))])]).ShouldBeTrue();
        SavedPricingSheets.AreValid([new("sheet", [Line(strike: new string('9', SavedPricingSheets.MostCharactersPerCell + 1))])]).ShouldBeFalse();
        SavedPricingSheets.AreValid([new(new string('n', SavedPricingSheets.MostCharactersPerCell + 1), [])]).ShouldBeFalse();
        SavedPricingSheets.KeyOf("trader-1").ShouldBe("desk:pricing-sheets:trader-1");
    }
}
