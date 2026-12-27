using Pricing.Contracts;
using Quoting.Contracts;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Actions;

public sealed class DeskControls(IGrainFactory grainFactory) : IDeskControls
{
    public const int LongestReasonOfAMarksChange = 200;

    private const string Automatic = "Automatic";
    private const string Pull = "Pull";
    private const string Resume = "Resume";
    private const string Price = "AdjustAutomaticPricing";

    public async Task<ControlledRequest?> DescribeRequestAsync(Guid requestId)
    {
        try
        {
            var view = await Request(requestId).DescribeAsync();
            var allowed = view.TraderActions ?? [];
            return new ControlledRequest(
                view.Decisions.Length,
                view.Mode == Automatic,
                view.HalfSpreadInTicks,
                view.VolatilityShift,
                allowed.Contains(Pull),
                allowed.Contains(Resume),
                allowed.Contains(Price));
        }
        catch (QuoteStreamUnavailableException)
        {
            return null;
        }
    }

    public async Task<HeldMarks?> DescribeMarksAsync(string underlyingSymbol, DateOnly expiryDate)
    {
        if (await grainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(underlyingSymbol, expiryDate)).DescribePricingInputsAsync() is null)
        {
            return null;
        }

        var marks = await MarksOf(underlyingSymbol).DescribeAsync(expiryDate);
        return new HeldMarks(marks.Version, PointsOf(marks.AtTheMoneyShift), PointsOf(marks.SkewShift));
    }

    public async Task<bool> IsDeskHaltedAsync() => (await Desk.DescribeDeskAsync()).IsHalted;

    public async Task<bool> RunAsync(ProposedAction action, string decidedBy)
    {
        try
        {
            if (action.Marks is { } marks)
            {
                return await ChangeMarksAsync(marks, action, decidedBy);
            }

            await RunOnTheGrainsAsync(action, decidedBy);
            return true;
        }
        catch (Exception refused) when (refused is QuoteStreamUnavailableException or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private Task RunOnTheGrainsAsync(ProposedAction action, string decidedBy) => action switch
    {
        { Action: DeskAction.HaltDesk } => Desk.HaltQuotingAsync(action.Why, decidedBy),
        { Action: DeskAction.PullPrice, RequestId: { } request } => Request(request).PullAsync(decidedBy),
        { Action: DeskAction.ResumePrice, RequestId: { } request } => Request(request).ResumeAsync(decidedBy),
        { Action: DeskAction.WidenSpread or DeskAction.NarrowSpread, RequestId: { } request, Value: { } ticks } => SetHalfSpreadAsync(Request(request), (int)ticks, decidedBy),
        { Action: DeskAction.ShiftVolatility, RequestId: { } request, Value: { } points } => Request(request).ShiftVolatilityAsync((double)points, decidedBy),
        _ => throw new InvalidOperationException($"{action.Action} names no request or no value."),
    };

    private async Task<bool> ChangeMarksAsync(ProposedMarks marks, ProposedAction action, string decidedBy)
    {
        var why = action.Why.Length <= LongestReasonOfAMarksChange ? action.Why : action.Why[..LongestReasonOfAMarksChange];
        var change = await MarksOf(marks.UnderlyingSymbol).ChangeAsync(marks.ExpiryDate, (double)marks.AtTheMoneyShift, (double)marks.SkewShift, action.BasedOnVersion, decidedBy, why);
        return change.IsAccepted;
    }

    private static decimal PointsOf(double shift) => Math.Round((decimal)shift, 9);

    private static async Task SetHalfSpreadAsync(IQuoteStreamGrain request, int ticks, string decidedBy) =>
        await request.AdjustAutomaticPricingAsync(ticks, (await request.DescribeAsync()).SkewInTicks, decidedBy);

    private IQuoteStreamGrain Request(Guid requestId) => grainFactory.GetGrain<IQuoteStreamGrain>(requestId);

    private IDeskVolatilityMarksGrain MarksOf(string underlyingSymbol) => grainFactory.GetGrain<IDeskVolatilityMarksGrain>(underlyingSymbol);

    private IQuoteBlotterGrain Desk => grainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
}
