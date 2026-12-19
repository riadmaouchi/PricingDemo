namespace MarketData.Entities;

public sealed class StandardNormalShockGenerator(SeededUniformSequence uniforms)
{
    private double? pendingShock;

    public double NextShock()
    {
        if (pendingShock is { } shock)
        {
            pendingShock = null;
            return shock;
        }

        var uniformRadius = 1.0 - uniforms.Next();
        var uniformAngle = uniforms.Next();
        var radius = Math.Sqrt(-2.0 * Math.Log(uniformRadius));
        var angle = 2.0 * Math.PI * uniformAngle;
        pendingShock = radius * Math.Sin(angle);
        return radius * Math.Cos(angle);
    }
}
