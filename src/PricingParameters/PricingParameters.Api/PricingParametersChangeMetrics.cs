using System.Diagnostics.Metrics;

namespace PricingParameters.Api;

public sealed partial class PricingParametersChangeMetrics
{
    public const string MeterName = "PricingParameters.Changes";

    private readonly Counter<long> traderChanges;
    private readonly ILogger<PricingParametersChangeMetrics> logger;

    public PricingParametersChangeMetrics(IMeterFactory meterFactory, ILogger<PricingParametersChangeMetrics> logger)
    {
        this.logger = logger;
        traderChanges = meterFactory.Create(MeterName).CreateCounter<long>("pricing_parameters.trader_changes", "{change}", "Pricing parameters changed by a trader, by kind: small or large");
    }

    public void RecordTraderChange(string underlyingSymbol, string changedBy, bool isLarge, string? reason)
    {
        traderChanges.Add(1, new KeyValuePair<string, object?>("underlying", underlyingSymbol), new KeyValuePair<string, object?>("kind", isLarge ? "large" : "small"));
        if (isLarge)
        {
            LogLargeChange(underlyingSymbol, changedBy, reason ?? string.Empty);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pricing parameters of {UnderlyingSymbol} moved beyond the reason threshold by {ChangedBy}: {Reason}")]
    private partial void LogLargeChange(string underlyingSymbol, string changedBy, string reason);
}
