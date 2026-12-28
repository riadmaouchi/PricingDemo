using System.Globalization;
using System.Net;
using Instruments.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.ClientApi;

public sealed class CallerTokenForwarding(IHttpContextAccessor caller) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (caller.HttpContext?.Request.Headers.Authorization.ToString() is { Length: > 0 } authorization)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return base.SendAsync(request, cancellationToken);
    }
}

public sealed class ListedOptions(HttpClient instruments)
{
    public Task<IReadOnlyList<DateOnly>?> ExpiriesOfAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        ReadAsync<DateOnly>($"/v1/underlyings/{Uri.EscapeDataString(underlyingSymbol)}/expiries", cancellationToken);

    public async Task<IReadOnlyList<TradableOption>?> ChainOfAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken)
    {
        var day = expiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var contracts = await ReadAsync<OptionContractDescription>($"/v1/option-chains/{Uri.EscapeDataString(underlyingSymbol)}/{day}", cancellationToken);
        return contracts is null ? null : [.. contracts.Select(TradableOptionOf)];
    }

    private static TradableOption TradableOptionOf(OptionContractDescription contract) =>
        new(contract.OptionId, contract.UnderlyingSymbol, contract.ExpiryDate, contract.Strike, contract.Right == OptionRightDescription.Call ? OptionRight.Call : OptionRight.Put);

    private async Task<IReadOnlyList<TItem>?> ReadAsync<TItem>(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await instruments.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);
            return response.StatusCode == HttpStatusCode.OK
                ? await response.Content.ReadFromJsonAsync<IReadOnlyList<TItem>>(cancellationToken)
                : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }
}

public static class ListedOptionEndpoints
{
    public static void MapListedOptionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var options = endpoints.MapGroup("").WithTags("Listed options");
        options.MapGet("/underlyings/{underlyingSymbol}/expiries", ListExpiriesAsync)
            .WithName("listExpiries")
            .WithSummary("List the expiry dates the desk quotes for an underlying.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        options.MapGet("/option-chains/{underlyingSymbol}/{expiryDate}", ListChainAsync)
            .WithName("listOptionChain")
            .WithSummary("List the options of an underlying for one expiry date.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<Results<Ok<IReadOnlyList<DateOnly>>, ProblemHttpResult>> ListExpiriesAsync(
        string underlyingSymbol,
        [FromServices] ListedOptions listedOptions,
        CancellationToken cancellationToken) =>
        await listedOptions.ExpiriesOfAsync(underlyingSymbol, cancellationToken) is { } expiries ? TypedResults.Ok(expiries) : Unavailable();

    private static async Task<Results<Ok<IReadOnlyList<TradableOption>>, ProblemHttpResult>> ListChainAsync(
        string underlyingSymbol,
        DateOnly expiryDate,
        [FromServices] ListedOptions listedOptions,
        CancellationToken cancellationToken) =>
        await listedOptions.ChainOfAsync(underlyingSymbol, expiryDate, cancellationToken) is { } chain ? TypedResults.Ok(chain) : Unavailable();

    private static ProblemHttpResult Unavailable() =>
        TypedResults.Problem("The list of options cannot be read right now.", statusCode: StatusCodes.Status503ServiceUnavailable);
}
