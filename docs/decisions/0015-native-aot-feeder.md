# 0015 — The market data feeder is compiled with Native AOT

**Context.** Feeders are the most replicated process when instrument counts grow (decision 0012: pairs, 1.2M options on 4 pairs). Orleans and EF Core rule out Native AOT for the silo and the APIs; the feeder uses neither.

**Decision.**
- `MarketData.Feeder` publishes with `PublishAot` on `runtime-deps` chiseled; every library it loads declares `IsAotCompatible`, so a trimming or AOT warning in our code fails the build.
- Reflection is replaced where the feeder runs it: configuration binding by the binding generator (every service), venue requests by `Utf8JsonWriter`, Deribit responses by generated JSON contexts, market data MessagePack by generated formatters (`MarketDataMessagePack`, the list formatter declared with `MessagePackKnownFormatter`), durable events by JSON contexts per contracts project registered with `AddMessageContracts`, Lua scripts by `KEYS`/`ARGV`.
- Third-party warnings that remain (Flagd in-process evaluator, the hybrid cache reflection fallback, NJsonSchema, Newtonsoft) stay visible as warnings in the feeder project only: their code paths are not run (Flagd evaluates over RPC, Duende caches tokens with its own AOT serializer); the live delivery proves it.
- Native AOT cannot cross operating systems nor, with the AOT SDK image, architectures: the workstation compiles in `sdk:11.0.100-resolute-aot` for its own architecture, Dagger in the same image on `linux/amd64`.

**Consequences.** Feeder memory −16 %, start-up about 35 % faster, image 6 % smaller, no CPU gain (`docs/benchmarks.md`). Wire formats are unchanged (byte-for-byte tests), so JIT and AOT replicas mix during a rollout. A new reflection-based dependency in the feeder breaks the build or must be justified the same way.
