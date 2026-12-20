using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;

namespace Gateway.DeskPreferences;

public sealed record SeenGuide(string? Guide);

public interface ISeenGuideBook
{
    Task<string[]> ReadAsync(string user);

    Task MarkSeenAsync(string user, string guide);
}

public static class SeenGuides
{
    public const string ClientFirstVisit = "client-first-visit";

    public static readonly string[] Known = [ClientFirstVisit];

    public static bool IsKnown(string? guide) => guide is not null && Known.Contains(guide, StringComparer.Ordinal);

    public static string KeyOf(string user) => $"desk:seen-guides:{user}";
}

public sealed class ValkeySeenGuideBook(IConnectionMultiplexer connection) : ISeenGuideBook
{
    public async Task<string[]> ReadAsync(string user) =>
        [.. (await connection.GetDatabase().SetMembersAsync(SeenGuides.KeyOf(user))).Select(guide => guide.ToString()).Order(StringComparer.Ordinal)];

    public Task MarkSeenAsync(string user, string guide) => connection.GetDatabase().SetAddAsync(SeenGuides.KeyOf(user), guide);
}

public static class SeenGuideEndpoints
{
    public const string Path = "/bff/seen-guides";

    public static IEndpointRouteBuilder MapSeenGuideEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, ReadAsync).RequireAuthorization();
        endpoints.MapPut(Path, MarkSeenAsync).RequireAuthorization();
        return endpoints;
    }

    public static async Task<IResult> ReadAsync(HttpContext context, [FromServices] ISeenGuideBook book) =>
        UserOf(context) is { } user ? TypedResults.Ok(await book.ReadAsync(user)) : TypedResults.Unauthorized();

    public static async Task<IResult> MarkSeenAsync(HttpContext context, [FromServices] ISeenGuideBook book, [FromBody] SeenGuide? seen)
    {
        if (UserOf(context) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!SeenGuides.IsKnown(seen?.Guide))
        {
            return TypedResults.BadRequest($"Known guides: {string.Join(", ", SeenGuides.Known)}.");
        }

        await book.MarkSeenAsync(user, seen!.Guide!);
        return TypedResults.NoContent();
    }

    private static string? UserOf(HttpContext context) => context.User.FindFirst("sub")?.Value is { Length: > 0 } subject ? subject : null;
}
