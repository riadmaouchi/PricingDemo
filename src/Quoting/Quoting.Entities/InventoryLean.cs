namespace Quoting.Entities;

public readonly record struct DeskInventory(
    decimal DollarDelta,
    decimal DollarDeltaLimit,
    double OptionDelta,
    decimal NetVega = 0m,
    decimal NetVegaLimit = 0m,
    double OptionVega = double.NaN);

public static class InventoryLean
{
    public const int MaximumTicks = 20;

    public static int TicksFor(int maximumTicks, DeskInventory? inventory) =>
        inventory is { } desk ? LeanTicks(maximumTicks, desk.DollarDelta, desk.DollarDeltaLimit, desk.OptionDelta) : 0;

    public static int VegaTicksFor(int maximumTicks, DeskInventory? inventory) =>
        inventory is { } desk ? LeanTicks(maximumTicks, desk.NetVega, desk.NetVegaLimit, desk.OptionVega) : 0;

    private static int LeanTicks(int maximumTicks, decimal held, decimal limit, double greekOfTheOption)
    {
        if (maximumTicks <= 0 || limit <= 0 || !double.IsFinite(greekOfTheOption) || greekOfTheOption == 0)
        {
            return 0;
        }

        var shareOfTheLimit = Math.Clamp(held / limit, -1m, 1m);
        return -(int)Math.Round(maximumTicks * shareOfTheLimit * Math.Sign(greekOfTheOption), MidpointRounding.AwayFromZero);
    }
}
