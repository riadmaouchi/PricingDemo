using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Gateway.ClientApi;

internal static class ClientCaller
{
    public static string ClientId(this ClaimsPrincipal caller) => caller.FindFirst("sub")!.Value;

    public static string? ClientName(this ClaimsPrincipal caller) => caller.FindFirst("name")?.Value ?? caller.FindFirst("preferred_username")?.Value;

    public static ValidationProblem Invalid(string field, string reason) => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [reason] });

    public static bool IsNamed(this TradableOption? option) => option is { UnderlyingSymbol.Length: > 0 };
}
