namespace Instruments.UseCases;

public interface IInstrumentsUnitOfWork
{
    Task CommitAsync(CancellationToken cancellationToken);
}
