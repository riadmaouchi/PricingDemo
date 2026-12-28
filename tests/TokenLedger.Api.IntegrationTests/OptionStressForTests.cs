using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class OptionStressForTests : IOptionStress
{
    public decimal? ValueOfEveryOption { get; set; }

    public Task<IReadOnlyDictionary<Guid, StressedOption>> ValueAsync(Expiry expiry, IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, StressedOption>>(
            ValueOfEveryOption is { } value ? optionIds.ToDictionary(optionId => optionId, _ => StressedOption.Fixed(value)) : []);
}
