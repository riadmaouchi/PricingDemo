using Microsoft.Extensions.Time.Testing;
using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

internal sealed class OptionStressForTests : IOptionStress
{
    public Dictionary<Guid, StressedOption> Values { get; } = [];

    public List<(Expiry Expiry, int Options)> Asked { get; } = [];

    public Task<IReadOnlyDictionary<Guid, StressedOption>> ValueAsync(Expiry expiry, IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken)
    {
        Asked.Add((expiry, optionIds.Count));
        return Task.FromResult<IReadOnlyDictionary<Guid, StressedOption>>(Values.Where(value => optionIds.Contains(value.Key)).ToDictionary());
    }
}

internal sealed class MarginCallsForTests : IMarginCalls
{
    public List<string> ToMeasure { get; } = [];

    public Dictionary<string, MarginCall> Open { get; } = [];

    public List<(string? AccountId, bool OpenOnly, int Count)> Read { get; } = [];

    public Task<IReadOnlyList<string>> ListAccountsToMeasureAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>(ToMeasure);

    public Task<bool> CallAsync(MarginCall call, CancellationToken cancellationToken)
    {
        var isNew = !Open.TryGetValue(call.AccountId, out var open);
        Open[call.AccountId] = isNew ? call : open! with { TokensMissing = call.TokensMissing };
        return Task.FromResult(isNew);
    }

    public Task<bool> MeetAsync(string accountId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(Open.Remove(accountId));

    public Task<IReadOnlyList<MarginCall>> ListAsync(string? accountId, bool openOnly, int count, CancellationToken cancellationToken)
    {
        Read.Add((accountId, openOnly, count));
        return Task.FromResult<IReadOnlyList<MarginCall>>([.. Open.Values]);
    }
}

internal sealed class MarginsForTests
{
    public static readonly DateTimeOffset SundayNight = new(2026, 12, 27, 3, 0, 0, TimeSpan.Zero);

    public MarginsForTests() => Settlements.Holdings.Clear();

    public TokenLedgerForTests Ledger { get; } = new();

    public TradeSettlementsForTests Settlements { get; } = new();

    public ExpiredHoldingsForTests ExpiredHoldings { get; } = new();

    public OptionStressForTests Stress { get; } = new();

    public MarginCallsForTests Calls { get; } = new();

    public ReferencePegForTests Peg { get; } = new();

    public FakeTimeProvider Time { get; } = new(SundayNight);

    public MeasureMargins Measure => new(Ledger, Settlements, ExpiredHoldings, Stress, new OptionTermsForTests(), Peg, Time);

    public ReadAccountStatement Statement => new(new BrowseTokenLedger(Ledger), new BrowseSettlements(Settlements), new BrowseMarginCalls(Calls), Measure, new ReadSettlementOpening(Peg));

    public DeliveredOption Holds(string client, decimal quantity, decimal? worth = null, string underlying = "BTC", DateOnly? expiry = null)
    {
        var option = new DeliveredOption(Guid.NewGuid(), underlying, expiry ?? new DateOnly(2027, 1, 29), 62_000m, "Call");
        Settlements.Holdings.Add(new OptionHolding(client, option, quantity));
        if (worth is { } value)
        {
            Stress.Values[option.OptionId] = StressedOption.Fixed(value);
        }

        return option;
    }
}
