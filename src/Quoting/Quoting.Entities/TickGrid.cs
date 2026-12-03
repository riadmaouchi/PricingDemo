namespace Quoting.Entities;

public static class TickGrid
{
    public static decimal Down(decimal price, decimal tickSize) => Math.Floor(price / tickSize) * tickSize;

    public static decimal Up(decimal price, decimal tickSize) => Math.Ceiling(price / tickSize) * tickSize;

    public static decimal Nearest(decimal price, decimal tickSize) => Math.Round(price / tickSize, MidpointRounding.AwayFromZero) * tickSize;
}
