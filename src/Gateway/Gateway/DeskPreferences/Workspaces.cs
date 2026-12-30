using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;

namespace Gateway.DeskPreferences;

public sealed record WorkspaceWidget(string? Id, string? Kind, int X, int Y, int Width, int Height, string? Group = null);

public sealed record GroupChain(string? Group, string? UnderlyingSymbol, string? ExpiryDate);

public sealed record Workspace(string? Id, string? Name, WorkspaceWidget?[]? Widgets, GroupChain?[]? Chains = null);

public sealed record UserWorkspaces(string? ActiveWorkspaceId, Workspace?[]? Workspaces);

public interface IWorkspaceBook
{
    Task<UserWorkspaces?> ReadAsync(string user);

    Task SaveAsync(string user, UserWorkspaces workspaces);
}

public static class Workspaces
{
    public const int MostWorkspaces = 10;
    public const int MostWidgetsPerWorkspace = 12;
    public const int MostCharactersPerName = 40;
    public const int GridColumns = 12;
    public const int TallestWidget = 40;
    public const int LowestRow = 200;

    public static readonly string[] WidgetKinds =
    [
        "chain", "smile", "sheets", "quoteRequests", "positions", "markets", "ownTrades", "portfolio",
        "openRequests", "ticket", "underlyingPositions", "greeks", "nearExpiries", "result", "hedges", "risk", "alerts",
    ];

    public static readonly string[] WidgetGroups = ["blue", "orange", "violet"];

    public static bool IsValid(UserWorkspaces? workspaces) =>
        workspaces is { Workspaces: { Length: > 0 and <= MostWorkspaces } all, ActiveWorkspaceId: { } active }
        && all.All(IsValid)
        && all.Select(workspace => workspace!.Id).Distinct(StringComparer.Ordinal).Count() == all.Length
        && all.Any(workspace => workspace!.Id == active);

    private static bool IsValid(Workspace? workspace) =>
        workspace is { Id: { } id, Name: { } name, Widgets: { Length: <= MostWidgetsPerWorkspace } widgets }
        && IsIdentifier(id)
        && name.Trim().Length is > 0 and <= MostCharactersPerName
        && widgets.All(IsValid)
        && widgets.Select(widget => widget!.Id).Distinct(StringComparer.Ordinal).Count() == widgets.Length
        && AreValid(workspace.Chains ?? []);

    private static bool AreValid(GroupChain?[] chains) =>
        chains.All(IsValid) && chains.Select(chain => chain!.Group).Distinct(StringComparer.Ordinal).Count() == chains.Length;

    private static bool IsValid(GroupChain? chain) =>
        chain is { Group: { } group, UnderlyingSymbol: { } underlyingSymbol, ExpiryDate: { } expiryDate }
        && WidgetGroups.Contains(group)
        && IsIdentifier(underlyingSymbol)
        && (expiryDate.Length == 0 || DateOnly.TryParseExact(expiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));

    private static bool IsValid(WorkspaceWidget? widget) =>
        widget is { Id: { } id, Kind: { } kind }
        && IsIdentifier(id)
        && WidgetKinds.Contains(kind)
        && (widget.Group is null || WidgetGroups.Contains(widget.Group))
        && widget.Width is >= 1 and <= GridColumns
        && widget.X >= 0 && widget.X + widget.Width <= GridColumns
        && widget.Height is >= 1 and <= TallestWidget
        && widget.Y is >= 0 and <= LowestRow;

    private static bool IsIdentifier(string value) =>
        value.Length is > 0 and <= MostCharactersPerName && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    public static string KeyOf(string user) => $"desk:workspaces:{user}";
}

public sealed class ValkeyWorkspaceBook(IConnectionMultiplexer connection) : IWorkspaceBook
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public async Task<UserWorkspaces?> ReadAsync(string user)
    {
        var stored = await connection.GetDatabase().StringGetAsync(Workspaces.KeyOf(user));
        return stored.HasValue ? JsonSerializer.Deserialize<UserWorkspaces>(stored.ToString(), Wire) : null;
    }

    public Task SaveAsync(string user, UserWorkspaces workspaces) =>
        connection.GetDatabase().StringSetAsync(Workspaces.KeyOf(user), JsonSerializer.Serialize(workspaces, Wire));
}

public static class WorkspaceEndpoints
{
    public const string Path = "/bff/workspaces";

    public static IEndpointRouteBuilder MapWorkspaceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, ReadAsync).RequireAuthorization();
        endpoints.MapPut(Path, SaveAsync).RequireAuthorization();
        return endpoints;
    }

    public static async Task<IResult> ReadAsync(HttpContext context, [FromServices] IWorkspaceBook book) =>
        UserOf(context) is { } user ? TypedResults.Ok(await book.ReadAsync(user)) : TypedResults.Unauthorized();

    public static async Task<IResult> SaveAsync(HttpContext context, [FromServices] IWorkspaceBook book, [FromBody] UserWorkspaces? workspaces)
    {
        if (UserOf(context) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (!Workspaces.IsValid(workspaces))
        {
            return TypedResults.BadRequest($"From 1 to {Workspaces.MostWorkspaces} workspaces with distinct identifiers, one of them active, each named in at most {Workspaces.MostCharactersPerName} characters, with at most {Workspaces.MostWidgetsPerWorkspace} widgets among {string.Join(", ", Workspaces.WidgetKinds)} placed on a grid of {Workspaces.GridColumns} columns.");
        }

        await book.SaveAsync(user, workspaces!);
        return TypedResults.NoContent();
    }

    private static string? UserOf(HttpContext context) => context.User.FindFirst("sub")?.Value is { Length: > 0 } subject ? subject : null;
}
