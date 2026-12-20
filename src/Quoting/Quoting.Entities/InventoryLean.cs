namespace Quoting.Entities;

public readonly record struct DeskInventory(decimal DollarDelta, decimal DollarDeltaLimit, double OptionDelta);

public static class InventoryLean
{
    public const int MaximumTicks = 20;

    public static int TicksFor(int maximumTicks, DeskInventory? inventory)
    {
        if (maximumTicks <= 0
            || inventory is not { } desk
            || desk.DollarDeltaLimit <= 0
            || !double.IsFinite(desk.OptionDelta)
            || desk.OptionDelta == 0)
        {
            return 0;
        }

        var shareOfTheLimit = Math.Clamp(desk.DollarDelta / desk.DollarDeltaLimit, -1m, 1m);
        return -(int)Math.Round(maximumTicks * shareOfTheLimit * Math.Sign(desk.OptionDelta), MidpointRounding.AwayFromZero);
    }
}
