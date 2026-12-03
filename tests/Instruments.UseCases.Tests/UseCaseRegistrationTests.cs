using Microsoft.Extensions.DependencyInjection;

namespace Instruments.UseCases.Tests;

public sealed class UseCaseRegistrationTests
{
    [Theory]
    [InlineData(typeof(ListOptionChain))]
    [InlineData(typeof(BrowseOptionContracts))]
    [InlineData(typeof(ReconcileOptionChains))]
    [InlineData(typeof(PurgeExpiredOptionChains))]
    public void Every_use_case_is_registered_once_per_request(Type useCase)
    {
        var services = new ServiceCollection().AddInstrumentsUseCases();

        services.ShouldContain(descriptor => descriptor.ServiceType == useCase && descriptor.Lifetime == ServiceLifetime.Scoped);
    }
}
