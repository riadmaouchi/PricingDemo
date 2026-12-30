using System.Security.Claims;
using System.Text.Json;
using Gateway.DeskPreferences;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using StackExchange.Redis;

namespace Gateway.Tests;

public sealed class HandoverNoteTests
{
    private const string NoteId = "0b6f2a54-7d0c-4c57-9a52-0f0c1f0a6f11";
    private static readonly DateTimeOffset Evening = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);
    private static readonly HandoverLine Position = new("Position", "BTC 60,000 C", "-120");

    private readonly IHandoverBook book = Substitute.For<IHandoverBook>();
    private readonly IDatabase database = Substitute.For<IDatabase>();

    private static DefaultHttpContext SignedInWith(params Claim[] claims) => new() { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "cookie")) };

    private Task<IResult> Write(HttpContext context, HandoverDraft? draft) =>
        HandoverNoteEndpoints.WriteAsync(context, book, new FakeTimeProvider(Evening), draft);

    [Fact]
    public async Task A_note_is_signed_and_dated_by_the_gateway_never_by_the_browser()
    {
        var written = await Write(SignedInWith(new Claim("sub", "7f"), new Claim("preferred_username", "alice")), new HandoverDraft(NoteId, "  Watch BTC  ", [Position]));

        var note = written.ShouldBeOfType<Ok<HandoverNote>>().Value.ShouldNotBeNull();
        (note.Id, note.WrittenBy, note.WrittenAt, note.Text, note.Lines.ShouldHaveSingleItem()).ShouldBe((NoteId, "alice", Evening, "Watch BTC", Position));
        await book.Received(1).KeepAsync(note);
    }

    [Fact]
    public async Task A_trader_without_a_user_name_signs_with_its_identifier_and_nobody_writes_unsigned()
    {
        (await Write(SignedInWith(new Claim("sub", "7f")), new HandoverDraft(NoteId, "Quiet", null))).ShouldBeOfType<Ok<HandoverNote>>().Value!.WrittenBy.ShouldBe("7f");
        book.ClearReceivedCalls();

        (await Write(SignedInWith(), new HandoverDraft(NoteId, "Quiet", null))).ShouldBeOfType<UnauthorizedHttpResult>();
        await book.DidNotReceiveWithAnyArgs().KeepAsync(null!);
    }

    [Fact]
    public async Task A_note_that_says_nothing_is_refused_and_not_kept()
    {
        (await Write(SignedInWith(new Claim("sub", "7f")), new HandoverDraft(NoteId, " ", []))).ShouldBeOfType<BadRequest<string>>().Value!.ShouldContain("Position, Request, ClientOrder, HedgeOrder");
        await book.DidNotReceiveWithAnyArgs().KeepAsync(null!);
    }

    [Fact]
    public async Task Every_trader_reads_the_same_notes()
    {
        HandoverNote[] notes = [new(NoteId, "alice", Evening, "Quiet", [])];
        book.ReadLatestAsync().Returns(notes);

        (await HandoverNoteEndpoints.ReadAsync(book)).ShouldBeOfType<Ok<HandoverNote[]>>().Value.ShouldBe(notes);
    }

    [Fact]
    public void A_note_is_bounded_in_text_and_lines_with_known_kinds()
    {
        static bool IsKept(string? text, params HandoverLine?[]? lines) => HandoverNotes.NoteOf(new HandoverDraft(NoteId, text, lines), "alice", Evening) is not null;
        static string Long(int length) => new('n', length);

        IsKept("Quiet", null).ShouldBeTrue();
        IsKept(null, Position).ShouldBeTrue();
        IsKept(Long(HandoverNotes.MostCharactersInText)).ShouldBeTrue();
        IsKept(Long(HandoverNotes.MostCharactersInText + 1)).ShouldBeFalse();
        IsKept("", [.. Enumerable.Repeat(Position, HandoverNotes.MostLines)]).ShouldBeTrue();
        IsKept("", [.. Enumerable.Repeat(Position, HandoverNotes.MostLines + 1)]).ShouldBeFalse();
        IsKept("", Position with { Subject = Long(HandoverNotes.MostCharactersPerLine), Detail = Long(HandoverNotes.MostCharactersPerLine) }).ShouldBeTrue();
        IsKept("", Position with { Subject = Long(HandoverNotes.MostCharactersPerLine + 1) }).ShouldBeFalse();
        IsKept("", Position with { Detail = Long(HandoverNotes.MostCharactersPerLine + 1) }).ShouldBeFalse();
        IsKept("", Position with { Subject = "" }).ShouldBeFalse();
        IsKept("", Position with { Subject = null }).ShouldBeFalse();
        IsKept("", Position with { Detail = null }).ShouldBeFalse();
        IsKept("", Position with { Kind = "Rumour" }).ShouldBeFalse();
        IsKept("Quiet", Position, null).ShouldBeFalse();
        HandoverNotes.NoteOf(new HandoverDraft("first", "Quiet", null), "alice", Evening).ShouldBeNull();
        HandoverNotes.NoteOf(null, "alice", Evening).ShouldBeNull();
    }

    [Fact]
    public async Task The_desk_keeps_its_latest_notes_and_reads_one_sent_twice_once()
    {
        var valkey = Substitute.For<IConnectionMultiplexer>();
        valkey.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(database);
        var kept = new ValkeyHandoverBook(valkey);
        static RedisValue Stored(string id, DateTimeOffset at) => JsonSerializer.Serialize(new HandoverNote(id, "alice", at, "Quiet", []), JsonSerializerOptions.Web);
        database.ListRangeAsync("desk:handover-notes", Arg.Any<long>(), Arg.Any<long>(), Arg.Any<CommandFlags>())
            .Returns([Stored("second", Evening.AddHours(1)), Stored("first", Evening.AddSeconds(5)), Stored("first", Evening)]);

        await kept.KeepAsync(new HandoverNote(NoteId, "alice", Evening, "Quiet", [Position]));

        await database.Received(1).ListLeftPushAsync("desk:handover-notes", Arg.Is<RedisValue>(value => value.ToString().Contains("\"writtenBy\":\"alice\"")), Arg.Any<When>(), Arg.Any<CommandFlags>());
        await database.Received(1).ListTrimAsync("desk:handover-notes", 0, 29, Arg.Any<CommandFlags>());
        (await kept.ReadLatestAsync()).Select(note => (note.Id, note.WrittenAt)).ShouldBe([("second", Evening.AddHours(1)), ("first", Evening)]);
    }
}
