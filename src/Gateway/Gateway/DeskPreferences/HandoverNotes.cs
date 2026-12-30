using System.Text.Json;
using Gateway.Authentication;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;

namespace Gateway.DeskPreferences;

public sealed record HandoverLine(string? Kind, string? Subject, string? Detail);

public sealed record HandoverDraft(string? Id, string? Text, HandoverLine?[]? Lines);

public sealed record HandoverNote(string Id, string WrittenBy, DateTimeOffset WrittenAt, string Text, HandoverLine[] Lines);

public interface IHandoverBook
{
    Task<HandoverNote[]> ReadLatestAsync();

    Task KeepAsync(HandoverNote note);
}

public static class HandoverNotes
{
    public static readonly string[] Kinds = ["Position", "Request", "ClientOrder", "HedgeOrder"];
    public const string Key = "desk:handover-notes";
    public const int MostNotesKept = 30;
    public const int MostCharactersInText = 2_000;
    public const int MostLines = 50;
    public const int MostCharactersPerLine = 200;

    public static HandoverNote? NoteOf(HandoverDraft? draft, string writtenBy, DateTimeOffset writtenAt)
    {
        var text = draft?.Text?.Trim() ?? "";
        HandoverLine?[] lines = draft?.Lines ?? [];
        var saysSomething = text.Length > 0 || lines.Length > 0;
        return Guid.TryParse(draft?.Id, out var id) && saysSomething && text.Length <= MostCharactersInText && lines.Length <= MostLines && lines.All(IsValid)
            ? new HandoverNote(id.ToString(), writtenBy, writtenAt, text, [.. lines.OfType<HandoverLine>()])
            : null;
    }

    private static bool IsValid(HandoverLine? line) =>
        line is { Subject.Length: > 0 and <= MostCharactersPerLine, Detail.Length: <= MostCharactersPerLine } && Kinds.Contains(line.Kind);
}

public sealed class ValkeyHandoverBook(IConnectionMultiplexer connection) : IHandoverBook
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<HandoverNote[]> ReadLatestAsync()
    {
        var kept = await connection.GetDatabase().ListRangeAsync(HandoverNotes.Key);
        return [.. kept.Select(note => JsonSerializer.Deserialize<HandoverNote>(note.ToString(), Wire)).OfType<HandoverNote>().Reverse().DistinctBy(note => note.Id).Reverse()];
    }

    public async Task KeepAsync(HandoverNote note)
    {
        var database = connection.GetDatabase();
        await database.ListLeftPushAsync(HandoverNotes.Key, JsonSerializer.Serialize(note, Wire));
        await database.ListTrimAsync(HandoverNotes.Key, 0, HandoverNotes.MostNotesKept - 1);
    }
}

public static class HandoverNoteEndpoints
{
    public const string Path = "/bff/handover-notes";
    private static readonly string[] SigningClaims = ["preferred_username", "sub"];

    public static IEndpointRouteBuilder MapHandoverNoteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, ReadAsync).RequireAuthorization(DeskRoles.TraderPolicy);
        endpoints.MapPost(Path, WriteAsync).RequireAuthorization(DeskRoles.TraderPolicy);
        return endpoints;
    }

    public static async Task<IResult> ReadAsync([FromServices] IHandoverBook book) => TypedResults.Ok(await book.ReadLatestAsync());

    public static async Task<IResult> WriteAsync(HttpContext context, [FromServices] IHandoverBook book, [FromServices] TimeProvider timeProvider, [FromBody] HandoverDraft? draft)
    {
        if (TraderOf(context) is not { } trader)
        {
            return TypedResults.Unauthorized();
        }

        if (HandoverNotes.NoteOf(draft, trader, timeProvider.GetUtcNow()) is not { } note)
        {
            return TypedResults.BadRequest($"A note has an identifier, a text of at most {HandoverNotes.MostCharactersInText} characters or up to {HandoverNotes.MostLines} lines, each of a kind among {string.Join(", ", HandoverNotes.Kinds)} and of at most {HandoverNotes.MostCharactersPerLine} characters.");
        }

        await book.KeepAsync(note);
        return TypedResults.Ok(note);
    }

    private static string? TraderOf(HttpContext context) =>
        SigningClaims.Select(claim => context.User.FindFirst(claim)?.Value).FirstOrDefault(name => !string.IsNullOrEmpty(name));
}
