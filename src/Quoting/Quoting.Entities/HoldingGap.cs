namespace Quoting.Entities;

public sealed record BookedOption(Guid OptionId, string UnderlyingSymbol, DateOnly ExpiryDate, decimal Units);

public sealed record DeskHolding(string UnderlyingSymbol, DateOnly ExpiryDate, IReadOnlyList<HeldUnits>? Units);

public sealed record HoldingGap(string UnderlyingSymbol, DateOnly ExpiryDate, Guid OptionId, decimal BookedUnits, decimal HeldUnits)
{
    public static IReadOnlyList<HoldingGap> Between(IEnumerable<BookedOption> book, IReadOnlyCollection<DeskHolding> desk, OptionExpiry expiresAt, DateTimeOffset now)
    {
        var unknown = desk.Where(chain => chain.Units is null).Select(chain => (chain.UnderlyingSymbol, chain.ExpiryDate)).ToHashSet();
        var booked = book
            .Where(option => !unknown.Contains((option.UnderlyingSymbol, option.ExpiryDate)))
            .Select(option => new HoldingGap(option.UnderlyingSymbol, option.ExpiryDate, option.OptionId, option.Units, 0m));
        var held = desk
            .Where(chain => chain.ExpiryDate != DeskHedge.HeldWithoutExpiry)
            .SelectMany(chain => (chain.Units ?? []).Select(unit => new HoldingGap(chain.UnderlyingSymbol, chain.ExpiryDate, unit.InstrumentId, 0m, unit.Units)));
        return
        [
            .. booked.Concat(held)
                .Where(option => now < expiresAt(option.UnderlyingSymbol, option.ExpiryDate))
                .GroupBy(option => (option.UnderlyingSymbol, option.ExpiryDate, option.OptionId))
                .Select(option => new HoldingGap(option.Key.UnderlyingSymbol, option.Key.ExpiryDate, option.Key.OptionId, option.Sum(side => side.BookedUnits), option.Sum(side => side.HeldUnits)))
                .Where(option => option.MissingUnits != 0m),
        ];
    }

    public decimal MissingUnits => BookedUnits - HeldUnits;

    public bool WasAlreadyIn(IEnumerable<HoldingGap> earlier) =>
        earlier.Any(gap => gap.OptionId == OptionId && gap.MissingUnits == MissingUnits);
}
