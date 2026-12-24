using System.Text.Json;
using Gateway.Authentication;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;

namespace Gateway.DeskPreferences;

public sealed record DeskLayout(string? SidePanel, int? SidePanelPercent);

public interface IDeskLayoutBook
{
    Task<DeskLayout?> ReadAsync(string trader);

    Task SaveAsync(string trader, DeskLayout layout);
}

public static class DeskLayouts
{
    public static readonly string[] SidePanels = ["none", "sheets", "quoteRequests", "positions", "assistant"];
    public static readonly DeskLayout Default = new("none", 35);
    public const int NarrowestSidePanelPercent = 20;
    public const int WidestSidePanelPercent = 70;

    public static bool IsValid(DeskLayout? layout) =>
        layout is { SidePanel: { } sidePanel, SidePanelPercent: { } percent }
        && SidePanels.Contains(sidePanel)
        && percent is >= NarrowestSidePanelPercent and <= WidestSidePanelPercent;

    public static string KeyOf(string trader) => $"desk:layout:{trader}";
}

public sealed class ValkeyDeskLayoutBook(IConnectionMultiplexer connection) : IDeskLayoutBook
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<DeskLayout?> ReadAsync(string trader)
    {
        var stored = await connection.GetDatabase().StringGetAsync(DeskLayouts.KeyOf(trader));
        return stored.HasValue ? JsonSerializer.Deserialize<DeskLayout>(stored.ToString(), Wire) : null;
    }

    public Task SaveAsync(string trader, DeskLayout layout) =>
        connection.GetDatabase().StringSetAsync(DeskLayouts.KeyOf(trader), JsonSerializer.Serialize(layout, Wire));
}

public static class DeskLayoutEndpoints
{
    public const string Path = "/bff/desk-layout";

    public static IEndpointRouteBuilder MapDeskLayoutEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, ReadAsync).RequireAuthorization(DeskRoles.TraderPolicy);
        endpoints.MapPut(Path, SaveAsync).RequireAuthorization(DeskRoles.TraderPolicy);
        return endpoints;
    }

    public static async Task<IResult> ReadAsync(HttpContext context, [FromServices] IDeskLayoutBook book) =>
        TraderOf(context) is { } trader ? TypedResults.Ok(await book.ReadAsync(trader) ?? DeskLayouts.Default) : TypedResults.Unauthorized();

    public static async Task<IResult> SaveAsync(HttpContext context, [FromServices] IDeskLayoutBook book, [FromBody] DeskLayout? layout)
    {
        if (TraderOf(context) is not { } trader)
        {
            return TypedResults.Unauthorized();
        }

        if (!DeskLayouts.IsValid(layout))
        {
            return TypedResults.BadRequest($"A side panel among {string.Join(", ", DeskLayouts.SidePanels)} and a width between {DeskLayouts.NarrowestSidePanelPercent} and {DeskLayouts.WidestSidePanelPercent} percent.");
        }

        await book.SaveAsync(trader, layout!);
        return TypedResults.NoContent();
    }

    private static string? TraderOf(HttpContext context) => context.User.FindFirst("sub")?.Value is { Length: > 0 } subject ? subject : null;
}
