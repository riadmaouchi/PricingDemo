# 0036 — The listed chain event stays, without a consumer

**Context.** Instruments publishes `instruments.option-chain-listed` through its outbox when a chain is listed for the first time, and nothing consumes it (item D4 of the architecture improvement plan). Two ways out were open: a consumer that activates the chain grain on listing, or removing the topic.

**Decision.**
- No consumer. Chain grains activate when a chain is watched and follow their listing from then on; pricing hears of revisions of the chains it already values through `instruments.option-chain-revised` (`OptionChainRevisedHandler`). Activating a grain for every listed chain would keep thousands of chains in memory that nobody watches.
- The topic stays. It is the record of what Instruments listed and when, and the event through which the integration tests prove the Instruments outbox end to end, including two API pods on one database (`OptionChainEndpointsTests`, `TwoApiPodsTests`). Removing it would leave the outbox without an end-to-end proof for one event hub saved.

**Consequences.** One durable topic without a consumer, documented as such in `architecture.md` (audit, future consumers); it counts against the event hubs of an Event Hubs namespace (10 on Standard). A future consumer (an audit store, a notification) subscribes without any change on the Instruments side.
