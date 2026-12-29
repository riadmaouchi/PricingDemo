using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class ReferencePegForTests : IReferencePeg
{
    public PegStatus Status { get; set; } = PegStatus.Held;

    public Task<PegStatus> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Status);
}
