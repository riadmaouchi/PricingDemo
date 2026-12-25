using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Positions.Entities.Tests;

public sealed class OptionPositionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 14, 0, 0, TimeSpan.Zero);
    private static readonly PositionedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, OptionRight.Call);

    private static BookedTrade Desk(DeskSide side, decimal quantity, decimal price, int minutesLater = 0) =>
        new(Guid.NewGuid(), ChristmasCall, side, quantity, price, Now.AddMinutes(minutesLater), Origin);

    private static readonly TradeOrigin Origin = new(Guid.NewGuid(), "client-1", 1);

    [Theory]
    [InlineData("Buy", DeskSide.Sell)]
    [InlineData("sell", DeskSide.Buy)]
    public void The_desk_books_the_opposite_of_what_the_client_did(string clientSide, DeskSide deskSide) =>
        BookedTrade.DeskSideOpposite(clientSide).ShouldBe(deskSide);

    [Fact]
    public void A_client_side_that_is_neither_buy_nor_sell_is_refused() =>
        Should.Throw<ArgumentException>(() => BookedTrade.DeskSideOpposite("Straddle"));

    [Fact]
    public void Selling_to_clients_builds_a_short_position_at_the_weighted_average_price()
    {
        var position = new OptionPosition(ChristmasCall);

        position.Book(Desk(DeskSide.Sell, 2m, 3_000m));
        position.Book(Desk(DeskSide.Sell, 1m, 3_300m, minutesLater: 5));

        position.NetQuantity.ShouldBe(-3m);
        position.AverageOpenPrice.ShouldBe(3_100m);
        position.RealizedProfitAndLoss.ShouldBe(0m);
        position.TradeCount.ShouldBe(2);
        position.LastTradedAt.ShouldBe(Now.AddMinutes(5));
        position.Version.ShouldBe(2);
    }

    [Fact]
    public void Buying_back_part_of_a_short_realizes_the_difference_and_keeps_the_average()
    {
        var position = new OptionPosition(ChristmasCall);
        position.Book(Desk(DeskSide.Sell, 3m, 3_100m));

        position.Book(Desk(DeskSide.Buy, 1m, 2_900m));

        position.NetQuantity.ShouldBe(-2m);
        position.AverageOpenPrice.ShouldBe(3_100m);
        position.RealizedProfitAndLoss.ShouldBe(200m);
    }

    [Fact]
    public void The_result_of_a_position_counts_the_units_of_each_contract_but_its_price_and_quantity_do_not()
    {
        var position = new OptionPosition(ChristmasCall with { ContractMultiplier = 100m });
        position.Book(Desk(DeskSide.Sell, 3m, 3_100m));

        position.Book(Desk(DeskSide.Buy, 1m, 2_900m));

        (position.NetQuantity, position.AverageOpenPrice).ShouldBe((-2m, 3_100m));
        position.RealizedProfitAndLoss.ShouldBe(20_000m);
        position.UnrealizedProfitAndLossAt(3_000m).ShouldBe(20_000m);
    }

    [Fact]
    public void Selling_a_long_at_a_loss_realizes_the_loss()
    {
        var position = new OptionPosition(ChristmasCall);
        position.Book(Desk(DeskSide.Buy, 2m, 3_000m));

        position.Book(Desk(DeskSide.Sell, 2m, 2_800m));

        position.IsFlat.ShouldBeTrue();
        position.AverageOpenPrice.ShouldBe(0m);
        position.RealizedProfitAndLoss.ShouldBe(-400m);
    }

    [Fact]
    public void A_trade_larger_than_the_position_closes_it_and_opens_the_other_way_at_the_trade_price()
    {
        var position = new OptionPosition(ChristmasCall);
        position.Book(Desk(DeskSide.Buy, 2m, 3_000m));

        position.Book(Desk(DeskSide.Sell, 5m, 3_200m));

        position.NetQuantity.ShouldBe(-3m);
        position.AverageOpenPrice.ShouldBe(3_200m);
        position.RealizedProfitAndLoss.ShouldBe(400m);
    }

    [Fact]
    public void Unrealized_profit_and_loss_marks_the_open_quantity_to_a_price()
    {
        var position = new OptionPosition(ChristmasCall);
        position.Book(Desk(DeskSide.Sell, 3m, 3_100m));

        position.UnrealizedProfitAndLossAt(3_000m).ShouldBe(300m);
        position.UnrealizedProfitAndLossAt(3_200m).ShouldBe(-300m);
    }

    [Fact]
    public void A_trade_booked_late_does_not_move_the_last_trade_time_back()
    {
        var position = new OptionPosition(ChristmasCall);
        position.Book(Desk(DeskSide.Sell, 1m, 3_000m, minutesLater: 10));

        position.Book(Desk(DeskSide.Sell, 1m, 3_000m, minutesLater: 2));

        position.LastTradedAt.ShouldBe(Now.AddMinutes(10));
    }

    [Fact]
    public void A_trade_on_another_option_or_without_quantity_is_refused()
    {
        var position = new OptionPosition(ChristmasCall);
        var otherOption = ChristmasCall with { OptionId = Guid.NewGuid() };

        Should.Throw<ArgumentException>(() => position.Book(new BookedTrade(Guid.NewGuid(), otherOption, DeskSide.Buy, 1m, 1m, Now, Origin)));
        Should.Throw<ArgumentOutOfRangeException>(() => position.Book(Desk(DeskSide.Buy, 0m, 1m)));
        Should.Throw<ArgumentOutOfRangeException>(() => position.Book(Desk(DeskSide.Buy, 1m, -1m)));
        position.TradeCount.ShouldBe(0);
    }

    [Fact]
    public void A_restored_position_carries_on_from_its_stored_state()
    {
        var position = OptionPosition.Restore(ChristmasCall, -2m, 3_100m, 50m, 4, Now, 7);

        position.Book(Desk(DeskSide.Buy, 2m, 3_000m));

        position.IsFlat.ShouldBeTrue();
        position.RealizedProfitAndLoss.ShouldBe(250m);
        position.TradeCount.ShouldBe(5);
        position.Version.ShouldBe(8);
    }

    [Property]
    public Property Realized_plus_unrealized_equals_cash_flows_marked_at_the_final_price(NonEmptyArray<int> signedQuantities, PositiveInt markPrice)
    {
        var position = new OptionPosition(ChristmasCall);
        var cash = 0m;
        var price = 100m;
        foreach (var signed in signedQuantities.Get.Where(quantity => quantity != 0).Select(quantity => quantity % 50))
        {
            if (signed == 0)
            {
                continue;
            }

            price += signed;
            var side = signed > 0 ? DeskSide.Buy : DeskSide.Sell;
            position.Book(Desk(side, Math.Abs(signed), Math.Max(price, 0m)));
            cash -= signed * Math.Max(price, 0m);
        }

        var mark = markPrice.Get % 1_000;
        var totalProfitAndLoss = position.RealizedProfitAndLoss + position.UnrealizedProfitAndLossAt(mark);
        return (Math.Abs(totalProfitAndLoss - (cash + (position.NetQuantity * mark))) < 0.000001m).ToProperty();
    }
}
