using Quoting.Entities;

namespace Quoting.UseCases;

public interface IPositionsOfTheBook
{
    Task<IReadOnlyList<BookedOption>> ListOpenAsync(CancellationToken cancellationToken);
}
