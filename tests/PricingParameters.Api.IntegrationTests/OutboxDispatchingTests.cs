using System.Runtime.CompilerServices;
using DatabaseMigrations;
using Messaging;
using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using PricingParameters.Adapters.Persistence;

namespace PricingParameters.Api.IntegrationTests;

public sealed class OutboxDispatchingTests(PricingParametersApiFactory factory) : IClassFixture<PricingParametersApiFactory>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider clock = new(Now);

    private sealed class BrokerForTests : IMessageTransport
    {
        public HashSet<string> RefusedKeys { get; } = [];

        public List<string> TakenKeys { get; } = [];

        public ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
        {
            if (RefusedKeys.Contains(message.Key))
            {
                throw new InvalidOperationException("message too large");
            }

            TakenKeys.Add(message.Key);
            return ValueTask.CompletedTask;
        }

        public async IAsyncEnumerable<IncomingMessage> ReceiveAsync(Subscription subscription, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private async Task<ServiceProvider> MigratedDatabaseAsync()
    {
        var databaseName = $"outbox_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(factory.DatabaseConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand($"CREATE DATABASE {databaseName}", connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var connectionString = new NpgsqlConnectionStringBuilder(factory.DatabaseConnectionString) { Database = databaseName }.ConnectionString;
        var services = new ServiceCollection()
            .AddDbContext<PricingParametersDbContext>(options => options.UseNpgsql(connectionString, PricingParametersDatabaseSchema.ConfigureNpgsql))
            .BuildServiceProvider();
        await services.MigrateDatabaseAsync<PricingParametersDbContext>();
        return services;
    }

    private OutboxDispatcher<PricingParametersDbContext> DispatcherOf(ServiceProvider services, IMessageTransport broker, int batchSize = 100) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), broker, clock, Options.Create(new OutboxDispatcherOptions { BatchSize = batchSize }), NullLogger<OutboxDispatcher<PricingParametersDbContext>>.Instance);

    private static async Task EnqueueAsync(ServiceProvider services, params (string Key, DateTimeOffset OccurredAt)[] messages)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PricingParametersDbContext>();
        dbContext.Set<OutboxMessage>().AddRange(messages.Select(message => new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            TopicName = "pricing-parameters.underlying-parameters-changed",
            Guarantee = DeliveryGuarantee.Durable,
            MessageKey = message.Key,
            Payload = [1],
            Headers = [],
            OccurredAt = message.OccurredAt,
        }));
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<IReadOnlyList<string>> KeptKeysAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PricingParametersDbContext>().Set<OutboxMessage>()
            .OrderBy(message => message.OccurredAt)
            .Select(message => message.MessageKey)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_message_the_broker_refuses_never_holds_back_the_ones_behind_it_and_leaves_once_accepted()
    {
        await using var services = await MigratedDatabaseAsync();
        await EnqueueAsync(services, ("BTC", Now.AddSeconds(-3)), ("ETH", Now.AddSeconds(-2)), ("SOL", Now.AddSeconds(-1)));
        var broker = new BrokerForTests { RefusedKeys = { "BTC" } };
        var dispatcher = DispatcherOf(services, broker, batchSize: 1);

        (await dispatcher.DispatchPendingBatchAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        (await dispatcher.DispatchPendingBatchAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        (await dispatcher.DispatchPendingBatchAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        broker.RefusedKeys.Clear();
        (await dispatcher.DispatchPendingBatchAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        clock.Advance(TimeSpan.FromSeconds(1));
        (await dispatcher.DispatchPendingBatchAsync(TestContext.Current.CancellationToken)).ShouldBe(1);

        broker.TakenKeys.ShouldBe(["ETH", "SOL", "BTC"]);
        (await dispatcher.DispatchPendingBatchAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task Messages_sent_more_than_a_week_ago_are_purged_and_those_still_waiting_never_are()
    {
        await using var services = await MigratedDatabaseAsync();
        await EnqueueAsync(services, ("SENT", Now.AddSeconds(-2)), ("WAITING", Now.AddSeconds(-1)));
        var dispatcher = DispatcherOf(services, new BrokerForTests { RefusedKeys = { "WAITING" } });
        await dispatcher.DispatchPendingBatchAsync(TestContext.Current.CancellationToken);

        clock.Advance(TimeSpan.FromDays(7));
        (await dispatcher.PurgeDispatchedAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        clock.Advance(TimeSpan.FromSeconds(1));
        (await dispatcher.PurgeDispatchedAsync(TestContext.Current.CancellationToken)).ShouldBe(1);

        (await KeptKeysAsync(services)).ShouldBe(["WAITING"]);
    }
}
