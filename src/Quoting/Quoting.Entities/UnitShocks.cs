namespace Quoting.Entities;

public sealed class UnitShocks
{
    private readonly Dictionary<(string UnderlyingSymbol, Guid InstrumentId), IReadOnlyList<double>> changes = [];

    public void Learn(string underlyingSymbol, Guid instrumentId, IReadOnlyList<double> changesAfterEachMove) =>
        changes[(underlyingSymbol, instrumentId)] = changesAfterEachMove;

    public IReadOnlyList<double>? ChangesOf(string underlyingSymbol, HeldUnits held) =>
        changes.GetValueOrDefault((underlyingSymbol, held.InstrumentId));

    public void KeepOnly(IEnumerable<(string UnderlyingSymbol, Guid InstrumentId)> instruments)
    {
        var kept = instruments.ToHashSet();
        foreach (var forgotten in changes.Keys.Where(instrument => !kept.Contains(instrument)).ToArray())
        {
            changes.Remove(forgotten);
        }
    }
}
