using Positions.Entities;

namespace Positions.Api;

public sealed record UnderlyingResultResponse(string UnderlyingSymbol, decimal? Result, int OptionsMeasured, int OptionsNotMeasured)
{
    public static UnderlyingResultResponse Of(UnderlyingResult result) =>
        new(result.UnderlyingSymbol, result.Result, result.OptionsMeasured, result.OptionsNotMeasured);
}
