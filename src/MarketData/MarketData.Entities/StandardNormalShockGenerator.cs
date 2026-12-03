namespace MarketData.Entities;

public sealed class StandardNormalShockGenerator(Random random)
{
    private double? pendingShock;

    public double NextShock()
    {
        if (pendingShock is { } shock)
        {
            pendingShock = null;
            return shock;
        }

        var uniformRadius = 1.0 - random.NextDouble();
        var uniformAngle = random.NextDouble();
        var radius = Math.Sqrt(-2.0 * Math.Log(uniformRadius));
        var angle = 2.0 * Math.PI * uniformAngle;
        pendingShock = radius * Math.Sin(angle);
        return radius * Math.Cos(angle);
    }
}
