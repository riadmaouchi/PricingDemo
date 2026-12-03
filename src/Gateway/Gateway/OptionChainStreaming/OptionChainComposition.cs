namespace Gateway.OptionChainStreaming;

public sealed record OptionChainComposition(string[] OptionIds, bool[] IsCall, double[] Strikes)
{
    public int OptionCount => OptionIds.Length;
}
