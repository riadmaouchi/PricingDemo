namespace TokenLedger.UseCases;

public enum PegStatus
{
    Unknown,
    Held,
    Strained,
    Lost,
}

public static class TokenHaircut
{
    public static decimal Of(PegStatus peg) => peg switch
    {
        PegStatus.Held => 0.01m,
        PegStatus.Lost => 0.15m,
        _ => 0.05m,
    };
}

public interface IReferencePeg
{
    const string Token = "USDC";

    Task<PegStatus> ReadAsync(CancellationToken cancellationToken);
}

public sealed record SettlementOpening(string ReferenceToken, PegStatus Peg)
{
    public bool IsOpen => Peg != PegStatus.Lost;
}

public sealed class ReadSettlementOpening(IReferencePeg referencePeg)
{
    public async Task<SettlementOpening> ReadAsync(CancellationToken cancellationToken) =>
        new(IReferencePeg.Token, await referencePeg.ReadAsync(cancellationToken));
}
