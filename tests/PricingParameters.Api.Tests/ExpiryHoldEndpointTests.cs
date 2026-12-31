using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using PricingParameters.Contracts;
using PricingParameters.Entities;
using PricingParameters.UseCases;

namespace PricingParameters.Api.Tests;

public sealed class ExpiryHoldEndpointTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private readonly ParametersForTests store = new();
    private readonly PricingParametersChangeMetrics metrics;

    public ExpiryHoldEndpointTests()
    {
        store.Add(UnderlyingPricingParameters.Define("BTC", 0.55, 0.04, 0, TestClock.Current.GetUtcNow()).Parameters!);
        metrics = new ServiceCollection().AddMetrics().AddLogging().AddSingleton<PricingParametersChangeMetrics>().BuildServiceProvider().GetRequiredService<PricingParametersChangeMetrics>();
    }

    private static ClaimsPrincipal Trader(params (string Type, string Value)[] claims) => new(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), "cookie"));

    private Task<Results<Ok<UnderlyingPricingParametersDescription>, Conflict, ValidationProblem>> HoldAsync(HoldExpiryPricingParametersRequest request) =>
        UnderlyingPricingParametersEndpoints.HoldExpiryAsync("BTC", Christmas, request, new HoldExpiryPricingParameters(store, store, TestClock.Current), metrics, Trader(("preferred_username", "alice")), TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_trader_holds_one_expiry_and_reads_it_back_in_the_parameters()
    {
        var answer = await HoldAsync(new HoldExpiryPricingParametersRequest(0.6, null, null, 1));

        var description = answer.Result.ShouldBeOfType<Ok<UnderlyingPricingParametersDescription>>().Value!;
        description.ExpiryHolds.ShouldBe([new ExpiryPricingHoldDescription(Christmas, 0.6, null, null)]);
        (description.Version, description.ChangedBy).ShouldBe((2, "alice"));
    }

    [Fact]
    public async Task A_stale_version_is_a_conflict_and_an_invalid_hold_is_a_validation_problem()
    {
        (await HoldAsync(new HoldExpiryPricingParametersRequest(0.6, null, null, 7))).Result.ShouldBeOfType<Conflict>();

        var problem = (await HoldAsync(new HoldExpiryPricingParametersRequest(null, 0.05, null, 1))).Result.ShouldBeOfType<ValidationProblem>();
        problem.ProblemDetails.Errors["parameters"].ShouldBe([nameof(PricingParametersRejection.ExpiryHoldIncomplete)]);
    }

    public static TheoryData<string?[]?> UnnamedUnderlyings => new((string?[]?)null, [null], ["BTC", " "]);

    [Theory]
    [MemberData(nameof(UnnamedUnderlyings))]
    public async Task A_calibration_that_names_no_underlying_is_a_validation_problem(string?[]? underlyings)
    {
        var answer = await UnderlyingPricingParametersEndpoints.CalibrateFromMarketAsync(new CalibrateUnderlyingPricingParametersRequest(underlyings), null!, TestContext.Current.CancellationToken);

        answer.Result.ShouldBeOfType<ValidationProblem>().ProblemDetails.Errors.ShouldContainKey("underlyingSymbols");
    }

    [Fact]
    public void The_author_is_the_trader_name_then_the_client_then_the_subject()
    {
        UnderlyingPricingParametersEndpoints.TraderOf(Trader(("sub", "s-1"), ("azp", "cockpit"), ("preferred_username", "alice"))).Name.ShouldBe("alice");
        UnderlyingPricingParametersEndpoints.TraderOf(Trader(("sub", "s-1"), ("azp", "cockpit"))).Name.ShouldBe("cockpit");
        UnderlyingPricingParametersEndpoints.TraderOf(Trader(("sub", "s-1"))).Name.ShouldBe("s-1");
        UnderlyingPricingParametersEndpoints.TraderOf(Trader()).Origin.ShouldBe(PricingParametersOrigin.Trader);
    }
}
