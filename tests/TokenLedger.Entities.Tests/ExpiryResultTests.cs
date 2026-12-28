namespace TokenLedger.Entities.Tests;

public sealed class ExpiryResultTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 8, 20, 0, TimeSpan.Zero);

    private static readonly DeliveredOption Call = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, "Call");

    private static readonly DeliveredOption Put = Call with { Right = "Put" };

    [Fact]
    public void The_desk_pays_the_client_who_holds_an_option_worth_something()
    {
        var result = ExpiryResult.Of(new OptionHolding("client-1", Call, 2m), 63_500m, 1m);

        (result.Payer, result.Receiver, result.Amount, result.IsWorthless).ShouldBe(("desk", "client-1", 3_000m, false));
    }

    [Fact]
    public void The_client_who_sold_an_option_worth_something_pays_the_desk()
    {
        var result = ExpiryResult.Of(new OptionHolding("client-1", Put, -0.5m), 60_000m, 100m);

        (result.Payer, result.Receiver, result.Amount, result.IsWorthless).ShouldBe(("client-1", "desk", 100_000m, false));
    }

    [Fact]
    public void An_option_out_of_the_money_ends_worthless()
    {
        ExpiryResult.Of(new OptionHolding("client-1", Call, 1m), 61_999m, 1m).IsWorthless.ShouldBeTrue();
        ExpiryResult.Of(new OptionHolding("client-1", Put, -1m), 62_001m, 1m).IsWorthless.ShouldBeTrue();
        ExpiryResult.Of(new OptionHolding("client-1", Call, 1m), 62_000m, 1m).IsWorthless.ShouldBeTrue();
    }

    [Fact]
    public void The_amount_is_rounded_to_the_decimals_of_the_token()
    {
        var result = ExpiryResult.Of(new OptionHolding("client-1", Call, 0.1m), 62_000.00003333m, 1m);

        result.Amount.ShouldBe(0.000003m);
        TokenMovement.IsAmount(result.Amount).ShouldBeTrue();
    }

    [Fact]
    public void The_payment_is_a_transfer_that_names_the_option()
    {
        var result = ExpiryResult.Of(new OptionHolding("client-1", Call, 2m), 63_500m, 1m);

        var payment = result.PaymentAt(Now);

        (payment.Kind, payment.FromAccount, payment.ToAccount, payment.Amount).ShouldBe((MovementKind.Transfer, "desk", "client-1", 3_000m));
        payment.Origin.ShouldBe(new MovementOrigin("settlement", Now, $"result {Call.OptionId}"));
        result.PaymentAt(Now).MovementId.ShouldNotBe(payment.MovementId);
    }
}
