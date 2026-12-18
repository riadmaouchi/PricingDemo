using Instruments.Adapters.Persistence;
using Instruments.UseCases;
using Messaging.Outbox;

namespace Instruments.Api;

public static class ReferenceDataMaintenanceCommands
{
    public const string ReconcileOptionChainsSwitch = "--reconcile-option-chains";
    public const string PurgeExpiredOptionChainsSwitch = "--purge-expired-option-chains";

    public static bool IsRequested(IReadOnlyCollection<string> commandLineArguments) =>
        commandLineArguments.Contains(ReconcileOptionChainsSwitch) || commandLineArguments.Contains(PurgeExpiredOptionChainsSwitch);

    public static async Task RunRequestedMaintenanceAsync(this WebApplication app, IReadOnlyCollection<string> commandLineArguments)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ReferenceDataMaintenanceCommands));
        if (commandLineArguments.Contains(ReconcileOptionChainsSwitch))
        {
            var summary = await scope.ServiceProvider.GetRequiredService<ReconcileOptionChains>().ExecuteAsync(app.Lifetime.ApplicationStopping);
            logger.LogInformation(
                "Option chains reconciled: {ListedChains} listed, {RevisedChains} revised, {AddedContracts} contracts added, {ListedOnVenues} venue listings added, {RevisedListings} revised, {DelistedListings} delisted, unavailable venues: {UnavailableVenues}",
                summary.ListedChains, summary.RevisedChains, summary.AddedContracts, summary.ListedOnVenues, summary.RevisedListings, summary.DelistedListings,
                summary.UnavailableVenues.Count == 0 ? "none" : string.Join(", ", summary.UnavailableVenues));
        }

        if (commandLineArguments.Contains(PurgeExpiredOptionChainsSwitch))
        {
            var purgedContracts = await scope.ServiceProvider.GetRequiredService<PurgeExpiredOptionChains>()
                .ExecuteAsync(PurgeExpiredOptionChains.DefaultRetention, app.Lifetime.ApplicationStopping);
            logger.LogInformation("Expired option contracts purged: {PurgedContracts}", purgedContracts);
        }

        await app.Services.GetRequiredService<OutboxDispatcher<InstrumentsDbContext>>()
            .DispatchPendingBatchAsync(app.Lifetime.ApplicationStopping);
    }
}
