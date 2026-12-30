using System.Text.Json;
using Gateway.Authentication;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;

namespace Gateway.DeskPreferences;

public sealed record PricingSheetLine(string? Id, string? UnderlyingSymbol, string? ExpiryDate, string? Strike, string? Right, string? Quantity, string? Side, string? Volatility = null);

public sealed record SavedPricingSheet(string? Name, PricingSheetLine?[]? Rows);

public interface IPricingSheetBook
{
    Task<SavedPricingSheet[]> ReadAsync(string trader);

    Task SaveAsync(string trader, SavedPricingSheet[] sheets);
}

public static class SavedPricingSheets
{
    public const int MostSheets = 20;
    public const int MostRowsPerSheet = 500;
    public const int MostCharactersPerCell = 40;

    public static bool AreValid(SavedPricingSheet?[]? sheets) =>
        sheets is { Length: <= MostSheets }
        && sheets.All(sheet => sheet is { Rows.Length: <= MostRowsPerSheet }
            && IsShort(sheet.Name)
            && sheet.Rows.All(IsValidLine));

    private static bool IsValidLine(PricingSheetLine? line) =>
        line is not null
        && !string.IsNullOrEmpty(line.Id)
        && IsShort(line.Id) && IsShort(line.UnderlyingSymbol) && IsShort(line.ExpiryDate) && IsShort(line.Strike) && IsShort(line.Quantity) && IsShort(line.Volatility)
        && line.Right is "Call" or "Put"
        && line.Side is "Buy" or "Sell";

    private static bool IsShort(string? text) => text is null || text.Length <= MostCharactersPerCell;

    public static string KeyOf(string trader) => $"desk:pricing-sheets:{trader}";
}

public sealed class ValkeyPricingSheetBook(IConnectionMultiplexer connection) : IPricingSheetBook
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<SavedPricingSheet[]> ReadAsync(string trader)
    {
        var stored = await connection.GetDatabase().StringGetAsync(SavedPricingSheets.KeyOf(trader));
        return stored.HasValue ? JsonSerializer.Deserialize<SavedPricingSheet[]>(stored.ToString(), Wire) ?? [] : [];
    }

    public Task SaveAsync(string trader, SavedPricingSheet[] sheets) =>
        connection.GetDatabase().StringSetAsync(SavedPricingSheets.KeyOf(trader), JsonSerializer.Serialize(sheets, Wire));
}

public static class PricingSheetEndpoints
{
    public const string Path = "/bff/pricing-sheets";

    public static IEndpointRouteBuilder MapPricingSheetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, ReadAsync).RequireAuthorization(DeskRoles.TraderPolicy);
        endpoints.MapPut(Path, SaveAsync).RequireAuthorization(DeskRoles.TraderPolicy);
        return endpoints;
    }

    public static async Task<IResult> ReadAsync(HttpContext context, [FromServices] IPricingSheetBook book) =>
        TraderOf(context) is { } trader ? TypedResults.Ok(await book.ReadAsync(trader)) : TypedResults.Unauthorized();

    public static async Task<IResult> SaveAsync(HttpContext context, [FromServices] IPricingSheetBook book, [FromBody] SavedPricingSheet?[]? sheets)
    {
        if (TraderOf(context) is not { } trader)
        {
            return TypedResults.Unauthorized();
        }

        if (!SavedPricingSheets.AreValid(sheets))
        {
            return TypedResults.BadRequest($"At most {SavedPricingSheets.MostSheets} sheets of {SavedPricingSheets.MostRowsPerSheet} rows, each row with an id, a right Call or Put, a side Buy or Sell and cells of at most {SavedPricingSheets.MostCharactersPerCell} characters.");
        }

        await book.SaveAsync(trader, [.. sheets!.OfType<SavedPricingSheet>()]);
        return TypedResults.NoContent();
    }

    private static string? TraderOf(HttpContext context) => context.User.FindFirst("sub")?.Value is { Length: > 0 } subject ? subject : null;
}
