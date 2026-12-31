using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Grains;

[GenerateSerializer]
[Alias("Quoting.ChildOrderRecord")]
public sealed record ChildOrderRecord(
    [property: Id(0)] Guid ChildId,
    [property: Id(1)] string Venue,
    [property: Id(2)] decimal Units,
    [property: Id(3)] decimal LimitPrice,
    [property: Id(4)] decimal TakerFee,
    [property: Id(5)] DateTimeOffset SentAt,
    [property: Id(6)] string State,
    [property: Id(7)] decimal Filled,
    [property: Id(8)] decimal Price,
    [property: Id(9)] string? Rejection)
{
    public static ChildOrderRecord Of(ChildOrder child) =>
        new(child.ChildId, child.Venue, child.Units, child.LimitPrice, child.TakerFee, child.SentAt, child.State.ToString(), child.Filled, child.Price, child.Rejection);

    public ChildOrder ToEntity() =>
        new(ChildId, Venue, Units, LimitPrice, TakerFee, SentAt) { State = Enum.Parse<ChildOrderState>(State), Filled = Filled, Price = Price, Rejection = Rejection };
}

[GenerateSerializer]
[Alias("Quoting.HedgeRouteRecord")]
public sealed class HedgeRouteRecord
{
    [Id(0)]
    public List<ChildOrderRecord> Children { get; set; } = [];

    [Id(1)]
    public HedgeRouteOutcome? Outcome { get; set; }

    [Id(2)]
    public HedgeVenueShare? BestVenue { get; set; }
}

public sealed partial class HedgeRouteGrain(
    [PersistentState("hedge-route", QuotingStorage.Name)] IPersistentState<HedgeRouteRecord> record,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    DollarOrderBooks orderBooks,
    IVenueOrderEntry orderEntry,
    ILogger<HedgeRouteGrain> logger) : Grain, IHedgeRouteGrain
{
    public async Task<HedgeRouteOutcome> ExecuteAsync(HedgeRouteTerms terms)
    {
        if (record.State.Outcome is { } settled)
        {
            return settled;
        }

        var side = Enum.Parse<HedgeSide>(terms.Side);
        var hedge = new RoutedHedge(side, terms.Units, terms.LimitPrice, record.State.Children.Select(child => child.ToEntity()), record.State.BestVenue is { } best ? QuoteStreamMapping.ToShare(best) : null);
        if (hedge.Children.Count > 0)
        {
            await ReportAsync(hedge, [.. hedge.OpenChildren], child => orderEntry.FindAsync(terms.UnderlyingSymbol, child));
            return await OutcomeAsync(terms.Units, hedge);
        }

        while (hedge.MayRouteAgain)
        {
            if (await SpotPriceAsync(terms.UnderlyingSymbol) is not { } spotPrice)
            {
                break;
            }

            VenueOrderBook[] books = [.. (await orderBooks.ReadAsync(terms.UnderlyingSymbol)).Where(book => book.IsNear(spotPrice))];
            if (books.Length == 0 && hedge.Children.Count == 0)
            {
                return await SettleAsync(new HedgeRouteOutcome(terms.Units, spotPrice, 0m, timeProvider.GetUtcNow(), false));
            }

            var sent = hedge.Route(books, timeProvider.GetUtcNow());
            if (sent.Count == 0)
            {
                break;
            }

            await PersistAsync(hedge);
            await ReportAsync(hedge, sent, child => orderEntry.SendAsync(terms.UnderlyingSymbol, side, child));
        }

        return await OutcomeAsync(terms.Units, hedge);
    }

    public async Task ForgetAsync()
    {
        await record.ClearStateAsync();
        DeactivateOnIdle();
    }

    private async Task ReportAsync(RoutedHedge hedge, IReadOnlyList<ChildOrder> children, Func<ChildOrder, Task<ChildOrderReport?>> askVenue)
    {
        if (children.Count == 0)
        {
            return;
        }

        var reports = await Task.WhenAll(children.Select(child => AnswerOfAsync(child, askVenue)));
        foreach (var (child, report) in children.Zip(reports))
        {
            hedge.Record(child.ChildId, report);
        }

        await PersistAsync(hedge);
    }

    private async Task<ChildOrderReport?> AnswerOfAsync(ChildOrder child, Func<ChildOrder, Task<ChildOrderReport?>> askVenue)
    {
        try
        {
            return await askVenue(child);
        }
        catch (Exception unanswered)
        {
            LogUnanswered(unanswered, child.Venue, this.GetPrimaryKey());
            return null;
        }
    }

    private async Task<HedgeRouteOutcome> OutcomeAsync(decimal unitsAsked, RoutedHedge hedge) =>
        hedge.OpenChildren.Any()
            ? OutcomeOf(unitsAsked, hedge) with { IsAwaited = true }
            : await SettleAsync(OutcomeOf(unitsAsked, hedge));

    private HedgeRouteOutcome OutcomeOf(decimal unitsAsked, RoutedHedge hedge)
    {
        HedgeVenueShare[] shares = [.. hedge.SumPerVenue().Select(QuoteStreamMapping.ToLine)];
        HedgeChildOrderLine[] orders = [.. hedge.Children.Select(QuoteStreamMapping.ToLine)];
        return new HedgeRouteOutcome(
            hedge.Filled,
            decimal.Round(hedge.AveragePrice ?? 0m, 8),
            hedge.Fees,
            timeProvider.GetUtcNow(),
            false,
            shares,
            new HedgeRoutingLine(unitsAsked, LineOf(hedge.BestVenue), hedge.SavedAgainstBestVenue is { } saved ? decimal.Round(saved, 8) : null, orders));
    }

    private async Task<HedgeRouteOutcome> SettleAsync(HedgeRouteOutcome outcome)
    {
        record.State.Outcome = outcome;
        await record.WriteStateAsync();
        return outcome;
    }

    private static HedgeVenueShare? LineOf(VenueShare? share) => share is null ? null : QuoteStreamMapping.ToLine(share);

    private Task PersistAsync(RoutedHedge hedge)
    {
        record.State.Children = [.. hedge.Children.Select(ChildOrderRecord.Of)];
        record.State.BestVenue = LineOf(hedge.BestVenue);
        return record.WriteStateAsync();
    }

    private async Task<decimal?> SpotPriceAsync(string underlyingSymbol) =>
        await GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).DescribeCompositeSpotAsync() is { Price: var price } && double.IsFinite(price) && price > 0
            ? decimal.Round((decimal)price, 8)
            : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Venue} did not answer an order of hedge {HedgeId}: its quantity is held until the venue tells what became of it")]
    private partial void LogUnanswered(Exception exception, string venue, Guid hedgeId);
}
