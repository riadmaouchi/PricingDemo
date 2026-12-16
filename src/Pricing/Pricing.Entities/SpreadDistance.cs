namespace Pricing.Entities;

public static class SpreadDistance
{
    public static double Outside(double value, double bid, double ask)
    {
        if (value < bid)
        {
            return bid - value;
        }

        return value > ask ? value - ask : 0;
    }
}
