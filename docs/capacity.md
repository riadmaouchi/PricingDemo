# Capacity model

How many instruments the platform takes, projected from what one platform measured. Recompute after any change that moves a footprint:

```bash
node eng/capacityModelCommand.ts docs/capacity-measurement.json --feeder-pairs 4 --listings-per-instrument 1
```

## Measured (2026-12-01, workstation, live crypto venues)

| Input | Value | Source |
|---|---|---|
| Listed options, not expired | 4,910 | `instruments.option_contracts` |
| Venue listings relayed | 10,498 (Deribit 4,798, Bybit 2,572, Binance 1,596, OKX 1,532) | `instruments.venue_listings` |
| Feeder, per replica (Native AOT, one pair relays everything) | 0.318 core, 149.5 MiB | `crictl stats`, 12 samples |
| Pricing silo (one replica) | 0.148 core, 210 MiB | `crictl stats`, 12 samples |

Assumed, not measured: a fixed footprint of 60 MiB per feeder and 100 MiB per silo independent of instruments, a cost linear in listings (feeder) and instruments (silo), and venue update rates like today's crypto options.

## Projection, 4 feeder pairs, one listing per instrument

| Instruments | Per feeder (8 replicas) | Pricing silos |
|---|---|---|
| 10,000 | 0.08 core, 0.08 GiB | 0.3 core, 0.3 GiB |
| 100,000 | 0.76 core, 0.27 GiB | 3 cores, 2.3 GiB |
| 1,200,000 | 9.1 cores, 2.6 GiB | 36 cores, 26 GiB (10 silos of 4 cores) |

1.2 million equity options fit on 4 feeder pairs of about 10 cores and 3 GiB each, and about 10 silos of 4 cores, at crypto update rates. Feed sharing adds about 48,000 key reads per second to Valkey at that size (`docs/benchmarks.md`).

## What could break the projection

- Update rate: listed equity options requote far more often than crypto options at the open and on news; cost follows messages, not instruments. Measure messages per second per listing on the target feed before sizing.
- Linearity: not yet checked with a stepped synthetic ramp (1k → 100k instruments on one pair); the benchmarks give per-stage unit costs (`OptionChainRevaluationBenchmarks` up to 2,000 strikes, parsing, conflation, serialization) that support it per chain.
- The desk: trader boards follow chains a trader opens, not the whole universe; they are sized by traders (`mise run desk:load`), not by instruments.
