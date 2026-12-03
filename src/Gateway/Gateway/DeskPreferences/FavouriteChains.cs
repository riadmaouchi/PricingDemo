using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using StackExchange.Redis;

namespace Gateway.DeskPreferences;

public sealed record FavouriteChain(string? UnderlyingSymbol, string? ExpiryDate);

public interface IFavouriteChainBook
{
    Task<FavouriteChain[]> ReadAsync(string trader);

    Task SaveAsync(string trader, FavouriteChain[] chains);
}

public static partial class FavouriteChains
{
    public const int MaximumFavourites = 12;

    public static bool AreValid(FavouriteChain?[]? chains) =>
        chains is { Length: <= MaximumFavourites }
        && chains.All(chain => chain is not null
            && UnderlyingSymbolPattern().IsMatch(chain.UnderlyingSymbol ?? string.Empty)
            && DateOnly.TryParseExact(chain.ExpiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        && chains.Select(chain => (chain!.UnderlyingSymbol, chain.ExpiryDate)).Distinct().Count() == chains.Length;

    public static string KeyOf(string trader) => $"desk:favourite-chains:{trader}";

    [GeneratedRegex("^[A-Z0-9]{1,12}$")]
    private static partial Regex UnderlyingSymbolPattern();
}

public sealed class ValkeyFavouriteChainBook(IConnectionMultiplexer connection) : IFavouriteChainBook
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<FavouriteChain[]> ReadAsync(string trader)
    {
        var stored = await connection.GetDatabase().StringGetAsync(FavouriteChains.KeyOf(trader));
        return stored.HasValue ? JsonSerializer.Deserialize<FavouriteChain[]>(stored.ToString(), Wire) ?? [] : [];
    }

    public Task SaveAsync(string trader, FavouriteChain[] chains) =>
        connection.GetDatabase().StringSetAsync(FavouriteChains.KeyOf(trader), JsonSerializer.Serialize(chains, Wire));
}

public static class FavouriteChainEndpoints
{
    public const string Path = "/bff/favourite-chains";

    public static IEndpointRouteBuilder MapFavouriteChainEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, ReadAsync).RequireAuthorization();
        endpoints.MapPut(Path, SaveAsync).RequireAuthorization();
        return endpoints;
    }

    public static async Task<IResult> ReadAsync(HttpContext context, IFavouriteChainBook book) =>
        TraderOf(context) is { } trader ? TypedResults.Ok(await book.ReadAsync(trader)) : TypedResults.Unauthorized();

    public static async Task<IResult> SaveAsync(HttpContext context, IFavouriteChainBook book, FavouriteChain?[]? chains)
    {
        if (TraderOf(context) is not { } trader)
        {
            return TypedResults.Unauthorized();
        }

        if (!FavouriteChains.AreValid(chains))
        {
            return TypedResults.BadRequest($"At most {FavouriteChains.MaximumFavourites} distinct chains, each an underlying symbol and a yyyy-MM-dd expiry.");
        }

        await book.SaveAsync(trader, [.. chains!.OfType<FavouriteChain>()]);
        return TypedResults.NoContent();
    }

    private static string? TraderOf(HttpContext context) => context.User.FindFirst("sub")?.Value is { Length: > 0 } subject ? subject : null;
}
