using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace Pricing.Grains.Tests;

public sealed class ReminderOutagesForTests(IReminderTable reminders) : IReminderTable
{
    private static readonly ConcurrentDictionary<GrainId, Exception> Refused = new();
    private static readonly ConcurrentDictionary<GrainId, HeldStore> Held = new();

    public static void Refuse(GrainId grainId, Exception? outage = null) => Refused[grainId] = outage ?? new IOException("The reminder store is unreachable.");

    public static HeldStore HoldTheNextOf(GrainId grainId) => Held[grainId] = new HeldStore();

    public static void Decorate(IServiceCollection services)
    {
        var table = services.Last(service => service.ServiceType == typeof(IReminderTable));
        services.Remove(table);
        services.AddSingleton<IReminderTable>(provider => new ReminderOutagesForTests(
            (IReminderTable)(table.ImplementationInstance ?? table.ImplementationFactory?.Invoke(provider) ?? ActivatorUtilities.CreateInstance(provider, table.ImplementationType!))));
    }

    public Task StartAsync(CancellationToken cancellationToken) => reminders.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => reminders.StopAsync(cancellationToken);

    public Task<ReminderTableData> ReadRows(GrainId grainId) => reminders.ReadRows(grainId);

    public Task<ReminderTableData> ReadRows(uint begin, uint end) => reminders.ReadRows(begin, end);

    public Task<ReminderEntry?> ReadRow(GrainId grainId, string reminderName) => reminders.ReadRow(grainId, reminderName);

    public async Task<string?> UpsertRow(ReminderEntry entry)
    {
        if (Held.TryRemove(entry.GrainId, out var held))
        {
            await held.PassAsync();
        }

        return Refused.TryGetValue(entry.GrainId, out var outage) ? throw outage : await reminders.UpsertRow(entry);
    }

    public Task<bool> RemoveRow(GrainId grainId, string reminderName, string eTag) => reminders.RemoveRow(grainId, reminderName, eTag);

    public Task TestOnlyClearTable() => reminders.TestOnlyClearTable();
}
