using System.Text;
using Messaging.RabbitMq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace Messaging.Tests;

public sealed class RabbitMqMessageTransportTests : IAsyncDisposable
{
    private static readonly Topic Trades = new("quoting.trades-executed", DeliveryGuarantee.Durable);
    private static readonly Topic Spots = new("market-data.spot-quotes", DeliveryGuarantee.LatestValueOnly);

    private readonly SimulatedBroker broker = new();
    private readonly RabbitMqMessageTransport transport;

    public RabbitMqMessageTransportTests() =>
        transport = new RabbitMqMessageTransport(broker.Connections, Options.Create(new RabbitMqTransportOptions()));

    public ValueTask DisposeAsync() => transport.DisposeAsync();

    private static OutgoingMessage Message(Topic topic, string payload) =>
        new(topic, "BTC", payload, Encoding.UTF8.GetBytes(payload), new Dictionary<string, string>());

    [Fact]
    public async Task A_durable_message_waits_for_its_confirmation_and_a_price_does_not()
    {
        await transport.SendAsync(Message(Trades, "trade-1"), TestContext.Current.CancellationToken);
        await transport.SendAsync(Message(Spots, "spot-1"), TestContext.Current.CancellationToken);

        broker.Published.Select(published => (published.Exchange, published.Payload, published.Confirmed))
            .ShouldBe([(Trades.Name, "trade-1", true), (Spots.Name, "spot-1", false)]);
        broker.Queues.ShouldBe([RabbitMqTopology.HistoryOf(Trades)]);
    }

    [Fact]
    public async Task Publications_reuse_their_channel_and_the_topic_is_declared_once()
    {
        await transport.SendAsync(Message(Spots, "spot-1"), TestContext.Current.CancellationToken);
        var opened = broker.OpenedChannels;

        await transport.SendAsync(Message(Spots, "spot-2"), TestContext.Current.CancellationToken);

        broker.OpenedChannels.ShouldBe(opened);
        broker.Published.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_lost_connection_is_replaced_at_the_next_publication()
    {
        await transport.SendAsync(Message(Spots, "spot-1"), TestContext.Current.CancellationToken);
        broker.LoseTheConnection();

        await transport.SendAsync(Message(Spots, "spot-2"), TestContext.Current.CancellationToken);

        broker.OpenedConnections.ShouldBe(2);
        broker.Published.Select(published => published.Payload).ShouldBe(["spot-1", "spot-2"]);
    }

    [Fact]
    public async Task A_refused_publication_reaches_its_caller_and_the_next_one_takes_a_new_channel()
    {
        await transport.EnsureTopicExistsAsync(Spots, TestContext.Current.CancellationToken);
        broker.RefuseNextPublication = true;

        await Should.ThrowAsync<InvalidOperationException>(async () => await transport.SendAsync(Message(Spots, "refused"), TestContext.Current.CancellationToken));
        await transport.SendAsync(Message(Spots, "spot-1"), TestContext.Current.CancellationToken);

        broker.Published.ShouldHaveSingleItem().Payload.ShouldBe("spot-1");
    }

    [Fact]
    public async Task A_trade_the_broker_refuses_while_a_subscriber_leaves_is_sent_again_until_it_is_confirmed()
    {
        await transport.EnsureTopicExistsAsync(Trades, TestContext.Current.CancellationToken);
        var openedBefore = broker.OpenedChannels;
        broker.RefusedByTheBroker = 2;

        await transport.SendAsync(Message(Trades, "trade-1"), TestContext.Current.CancellationToken);

        broker.Published.ShouldHaveSingleItem().ShouldBe(new Publication(Trades.Name, "trade-1", Confirmed: true));
        broker.RefusedByTheBroker.ShouldBe(0);
        (broker.OpenedChannels - openedBefore).ShouldBe(3);
    }

    [Fact]
    public async Task A_trade_the_broker_keeps_refusing_reaches_its_caller_after_three_attempts()
    {
        broker.RefusedByTheBroker = 4;

        await Should.ThrowAsync<PublishException>(async () => await transport.SendAsync(Message(Trades, "trade-1"), TestContext.Current.CancellationToken));

        broker.Published.ShouldBeEmpty();
        broker.RefusedByTheBroker.ShouldBe(1);
    }

    [Fact]
    public async Task A_new_group_copies_the_history_up_to_its_own_mark_before_it_is_said_to_have_caught_up()
    {
        var positions = new Subscription(Trades, "positions", ConsumptionMode.Competing);
        broker.Keep(RabbitMqTopology.HistoryOf(Trades), Message(Trades, "trade-1"));
        broker.KeepTheMarkOfAnotherReading(RabbitMqTopology.HistoryOf(Trades));
        broker.Keep(RabbitMqTopology.HistoryOf(Trades), Message(Trades, "trade-2"));

        var received = await FirstOfAsync(positions, 2);

        received.Select(incoming => (incoming.Key, Encoding.UTF8.GetString(incoming.Payload.Span))).ShouldBe([("BTC", "trade-1"), ("BTC", "trade-2")]);
        broker.Queues.ShouldContain(RabbitMqTopology.CaughtUpMarkerOf(positions));
    }

    [Fact]
    public async Task A_group_that_has_caught_up_never_reads_the_history_again()
    {
        var positions = new Subscription(Trades, "positions", ConsumptionMode.Competing);
        broker.Keep(RabbitMqTopology.HistoryOf(Trades), Message(Trades, "trade-1"));
        await FirstOfAsync(positions, 1);
        var publications = broker.Published.Count;

        broker.Keep(RabbitMqTopology.QueueOf(positions), Message(Trades, "trade-2"));
        await FirstOfAsync(positions, 1);

        broker.Published.Count.ShouldBe(publications);
    }

    [Theory]
    [InlineData(DeliveryGuarantee.Durable, true)]
    [InlineData(DeliveryGuarantee.LatestValueOnly, false)]
    public async Task A_rejected_trade_comes_back_and_a_rejected_price_does_not(DeliveryGuarantee guarantee, bool comesBack)
    {
        var topic = new Topic("contract.topic", guarantee);
        broker.KeepInOwnQueues(Message(topic, "first"), Message(topic, "second"));

        var received = await FirstOfAsync(new Subscription(topic, "engine", ConsumptionMode.Broadcast), 2);
        await received[0].AcknowledgeAsync(TestContext.Current.CancellationToken);
        await received[1].RejectForRedeliveryAsync(TestContext.Current.CancellationToken);

        broker.Acknowledged.ShouldContain(1UL);
        broker.Rejected.ShouldBe([(2UL, comesBack)]);
    }

    [Fact]
    public async Task A_shared_price_queue_is_declared_for_its_group()
    {
        var engine = new Subscription(Spots, "pricing-engine", ConsumptionMode.Competing);
        broker.Keep(RabbitMqTopology.QueueOf(engine), Message(Spots, "spot-1"));

        await FirstOfAsync(engine, 1);

        broker.Queues.ShouldBe([RabbitMqTopology.QueueOf(engine)]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_subscription_the_broker_stops_serving_ends_with_an_error_so_the_consumer_subscribes_again(bool closesTheChannel)
    {
        broker.KeepInOwnQueues();
        var reading = FirstOfAsync(new Subscription(Spots, "engine", ConsumptionMode.Broadcast), 1);
        var consumer = await broker.Consumer.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await (closesTheChannel
            ? consumer.HandleChannelShutdownAsync(this, new ShutdownEventArgs(ShutdownInitiator.Peer, Constants.ConnectionForced, "maintenance"))
            : consumer.HandleBasicCancelAsync("consumer", TestContext.Current.CancellationToken));

        await Should.ThrowAsync<RabbitMqDeliveryInterruptedException>(() => reading);
    }

    [Fact]
    public void The_host_connects_where_its_connection_string_says_and_leaves_reconnection_to_the_transport()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["ConnectionStrings:messaging"] = "amqp://desk:secret@rabbit:5673";
        builder.Configuration["Messaging:RabbitMq:Heartbeat"] = "00:00:07";
        builder.AddRabbitMqMessageTransport("messaging");
        using var host = builder.Build();

        var connections = host.Services.GetRequiredService<IConnectionFactory>().ShouldBeOfType<ConnectionFactory>();

        (connections.HostName, connections.Port, connections.UserName, connections.AutomaticRecoveryEnabled, connections.RequestedHeartbeat)
            .ShouldBe(("rabbit", 5673, "desk", false, TimeSpan.FromSeconds(7)));
        host.Services.GetRequiredService<IMessageTransport>().ShouldBeOfType<RabbitMqMessageTransport>();
    }

    private async Task<List<IncomingMessage>> FirstOfAsync(Subscription subscription, int count)
    {
        var received = new List<IncomingMessage>();
        await foreach (var incoming in transport.ReceiveAsync(subscription, TestContext.Current.CancellationToken))
        {
            received.Add(incoming);
            if (received.Count == count)
            {
                break;
            }
        }

        return received;
    }

    private sealed record Publication(string Exchange, string Payload, bool Confirmed);

    private sealed class SimulatedBroker
    {
        private const string OwnQueue = "amq.gen-own";

        private readonly Dictionary<string, List<(IReadOnlyBasicProperties Properties, ReadOnlyMemory<byte> Payload)>> kept = [];
        private readonly HashSet<string> declared = [];
        private readonly TaskCompletionSource<IAsyncBasicConsumer> consumer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private IConnection? connection;

        public SimulatedBroker()
        {
            Connections = Substitute.For<IConnectionFactory>();
            Connections.CreateConnectionAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(OpenConnection()));
        }

        public IConnectionFactory Connections { get; }

        public int OpenedConnections { get; private set; }

        public int OpenedChannels { get; private set; }

        public bool RefuseNextPublication { get; set; }

        public int RefusedByTheBroker { get; set; }

        public List<Publication> Published { get; } = [];

        public List<ulong> Acknowledged { get; } = [];

        public List<(ulong Tag, bool ComesBack)> Rejected { get; } = [];

        public IReadOnlyCollection<string> Queues => declared;

        public Task<IAsyncBasicConsumer> Consumer => consumer.Task;

        public void Keep(string queue, OutgoingMessage message) => KeptIn(queue).Add((RabbitMqMessageProperties.Of(message), message.Payload));

        public void KeepTheMarkOfAnotherReading(string queue) => KeptIn(queue).Add((RabbitMqMessageProperties.EndOfHistory("another"), ReadOnlyMemory<byte>.Empty));

        public void KeepInOwnQueues(params OutgoingMessage[] messages) => Array.ForEach(messages, message => Keep(OwnQueue, message));

        public void LoseTheConnection() => connection!.IsOpen.Returns(false);

        private List<(IReadOnlyBasicProperties Properties, ReadOnlyMemory<byte> Payload)> KeptIn(string queue)
        {
            if (!kept.TryGetValue(queue, out var messages))
            {
                kept[queue] = messages = [];
            }

            return messages;
        }

        private IConnection OpenConnection()
        {
            OpenedConnections++;
            var opened = Substitute.For<IConnection>();
            opened.IsOpen.Returns(true);
            opened.CreateChannelAsync(Arg.Any<CreateChannelOptions?>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult(OpenChannel(opened, call.Arg<CreateChannelOptions?>()!.PublisherConfirmationsEnabled)));
            connection = opened;
            return opened;
        }

        private IChannel OpenChannel(IConnection owner, bool confirms)
        {
            OpenedChannels++;
            var channel = Substitute.For<IChannel>();
            channel.IsOpen.Returns(_ => owner.IsOpen);
            channel.QueueDeclareAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<IDictionary<string, object?>?>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult(new QueueDeclareOk(Declare(call.ArgAt<string>(0)), 0, 0)));
            channel.QueueDeclarePassiveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => declared.Contains(call.ArgAt<string>(0))
                    ? Task.FromResult(new QueueDeclareOk(call.ArgAt<string>(0), 0, 0))
                    : Task.FromException<QueueDeclareOk>(new OperationInterruptedException(new ShutdownEventArgs(ShutdownInitiator.Peer, Constants.NotFound, "no queue"))));
            channel.When(async open => await open.BasicPublishAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<BasicProperties>(), Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<CancellationToken>()))
                .Do(call => Publish(call.ArgAt<string>(0), call.ArgAt<string>(1), call.Arg<BasicProperties>(), call.Arg<ReadOnlyMemory<byte>>(), confirms));
            channel.When(async open => await open.BasicAckAsync(Arg.Any<ulong>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()))
                .Do(call => Acknowledged.Add(call.Arg<ulong>()));
            channel.When(async open => await open.BasicNackAsync(Arg.Any<ulong>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()))
                .Do(call => Rejected.Add((call.Arg<ulong>(), call.ArgAt<bool>(2))));
            channel.BasicConsumeAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<IDictionary<string, object?>?>(), Arg.Any<IAsyncBasicConsumer>(), Arg.Any<CancellationToken>())
                .Returns(call => DeliverAsync(call.ArgAt<string>(0), call.Arg<IAsyncBasicConsumer>()));
            return channel;
        }

        private string Declare(string queue)
        {
            if (queue.Length == 0)
            {
                return OwnQueue;
            }

            declared.Add(queue);
            return queue;
        }

        private void Publish(string exchange, string queue, BasicProperties properties, ReadOnlyMemory<byte> payload, bool confirms)
        {
            if (RefuseNextPublication)
            {
                RefuseNextPublication = false;
                throw new InvalidOperationException("refused");
            }

            if (RefusedByTheBroker > 0)
            {
                RefusedByTheBroker--;
                throw new PublishException(1, isReturn: false);
            }

            Published.Add(new Publication(exchange, Encoding.UTF8.GetString(payload.Span), confirms));
            if (exchange.Length == 0)
            {
                KeptIn(queue).Add((properties, payload));
            }
        }

        private async Task<string> DeliverAsync(string queue, IAsyncBasicConsumer reader)
        {
            var tag = 0UL;
            foreach (var (properties, payload) in KeptIn(queue).ToArray())
            {
                await reader.HandleBasicDeliverAsync("consumer", ++tag, false, string.Empty, queue, properties, payload);
            }

            consumer.TrySetResult(reader);
            return "consumer";
        }
    }
}
