# 0097 — RabbitMQ is one more transport

**Status.** Accepted on 29 December 2026.

**Context.** The platform sends its messages through NATS, Redpanda, Dapr or Event Hubs. RabbitMQ was kept for the day a deployment would need it. The owner asked for it now, so that a company that already runs RabbitMQ can host the platform. Every transport passes the same contract, and two of its rules do not come for free with RabbitMQ: a message published before a group first subscribes must still reach it, and a message may be rejected without any limit.

**Decision.**

- `Messaging:Transport=RabbitMq` uses the official client over AMQP. A topic is a fanout exchange.
- **A durable topic keeps its history** in a RabbitMQ stream for 7 days. Each consumer group has its own quorum queue. When a group subscribes for the first time, its queue is bound, then filled from the history up to a mark the transport writes itself, and an empty queue records that the group has caught up. If a pod dies in the middle, the next one starts the copy again: messages may come twice, never be missing, and handlers are idempotent.
- The delivery limit of quorum queues (20 by default since RabbitMQ 4) is removed: the consumer owns the retry policy and the dead letters, as with every transport.
- **A price is never kept.** It is sent without confirmation, is not written to disk, and leaves its queue after 5 seconds.
- The client does not reconnect by itself. A lost connection ends the subscription, `MessageConsumerService` subscribes again, and a publisher opens a new connection at its next message. There is one way to recover, the same as for the other transports.
- The chart does not install RabbitMQ: it takes the connection string of an existing one from a `Secret`. KEDA scales consumers on the length of their queue.

**Consequences.**

- Each durable message is written once in the history and once per group.
- Queue settings apply when a queue is created. Changing the retention or the number of replicas of an existing one is done with a RabbitMQ policy or by its administrator.
- The users of the broker need the right to declare exchanges and queues.
- The transport has never carried the whole platform under load.
