using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;

namespace Gateway.DeskPreferences;

public sealed record ChainLayoutPreference(
    string[]? ShownColumnSets,
    bool? IsSmileShown,
    bool? IsInspectorShown,
    Dictionary<string, int>? ColumnWidths,
    int? SignalThresholdInTicks);

public interface IChainLayoutBook
{
    Task<ChainLayoutPreference?> ReadAsync(string user);

    Task SaveAsync(string user, ChainLayoutPreference layout);
}

public static class ChainLayouts
{
    public const int MostColumnSets = 20;
    public const int MostColumnWidths = 100;
    public const int MostCharactersPerName = 40;
    public const int NarrowestColumn = 40;
    public const int WidestColumn = 400;

    public static bool IsValid(ChainLayoutPreference? layout) =>
        layout is { ShownColumnSets: { } sets, ColumnWidths: { } widths }
        && sets.Length <= MostColumnSets
        && sets.All(IsName)
        && widths.Count <= MostColumnWidths
        && widths.All(width => IsName(width.Key) && width.Value is >= NarrowestColumn and <= WidestColumn)
        && layout.SignalThresholdInTicks is null or (>= 0 and <= 100);

    private static bool IsName(string? name) => !string.IsNullOrEmpty(name) && name.Length <= MostCharactersPerName;

    public static string KeyOf(string user) => $"desk:chain-layout:{user}";
}

public sealed class ValkeyChainLayoutBook(IConnectionMultiplexer connection) : IChainLayoutBook
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<ChainLayoutPreference?> ReadAsync(string user)
    {
        var stored = await connection.GetDatabase().StringGetAsync(ChainLayouts.KeyOf(user));
        return stored.HasValue ? JsonSerializer.Deserialize<ChainLayoutPreference>(stored.ToString(), Wire) : null;
    }

    public Task SaveAsync(string user, ChainLayoutPreference layout) =>
        connection.GetDatabase().StringSetAsync(ChainLayouts.KeyOf(user), JsonSerializer.Serialize(layout, Wire));
}

public static class ChainLayoutEndpoints
{
    public const string Path = "/bff/chain-layout";

    public static IEndpointRouteBuilder MapChainLayoutEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, ReadAsync).RequireAuthorization();
        endpoints.MapPut(Path, SaveAsync).RequireAuthorization();
        return endpoints;
    }

    public static async Task<IResult> ReadAsync(HttpContext context, [FromServices] IChainLayoutBook book) =>
        UserOf(context) is { } user ? TypedResults.Ok(await book.ReadAsync(user)) : TypedResults.Unauthorized();

    public static async Task<IResult> SaveAsync(HttpContext context, [FromServices] IChainLayoutBook book, [FromBody] ChainLayoutPreference? layout)
    {
        if (UserOf(context) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!ChainLayouts.IsValid(layout))
        {
            return TypedResults.BadRequest($"At most {ChainLayouts.MostColumnSets} column sets and {ChainLayouts.MostColumnWidths} column widths between {ChainLayouts.NarrowestColumn} and {ChainLayouts.WidestColumn} pixels, names of at most {ChainLayouts.MostCharactersPerName} characters.");
        }

        await book.SaveAsync(user, layout!);
        return TypedResults.NoContent();
    }

    private static string? UserOf(HttpContext context) => context.User.FindFirst("sub")?.Value is { Length: > 0 } subject ? subject : null;
}
