# 0014 — Event Hubs is a transport, reached through its Kafka endpoint

**Context.** The market data broker may be Azure Event Hubs instead of NATS, for example in the datacenter next to the venues (decision 0013). Event Hubs speaks AMQP and Kafka; the platform already speaks Kafka to Redpanda. The emulator offers only the Kafka producer and consumer APIs: no topic creation, at most 10 event hubs and 32 partitions, no compaction, a minimum retention of one hour.

**Decision.**
- `Messaging:Transport=EventHubs` uses the Kafka client shared with Redpanda (`Messaging.KafkaProtocol`), authenticated with SASL PLAIN: user `$ConnectionString`, the namespace connection string as password, TLS on port 9093 (plain text on 9092 for the emulator).
- Event hubs are declared by the infrastructure; the transport never creates a topic. Kafka consumer groups are created on demand by Event Hubs, so broadcast groups per instance need no declaration.
- `LatestValueOnly` topics are event hubs with a short retention; consumers already read them from the latest offset.
- The contract `MessageTransportContract` runs against the emulator (Testcontainers, Azurite); Aspire runs the platform on the emulator with `--Messaging:Transport=EventHubs`, its event hubs listed from the published topics of the contracts.
- Acknowledging a Kafka message stores its offset; the client commits stored offsets every second and on close. One synchronous commit per message capped the emulator at about 2 messages per second.

**Consequences.** One Kafka client serves two brokers. Every new topic needs an event hub in the infrastructure; a Standard namespace holds 10 of them, so the 64 partition topics of the edge (decision 0013) need a Premium or Dedicated namespace or fewer partitions. After a restart a competing consumer may see again up to one second of messages it had acknowledged, which idempotent handlers already absorb. The emulator advertises the Kafka endpoint written in the password, so a published port is written there.
