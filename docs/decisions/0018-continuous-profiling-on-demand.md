# 0018 — Continuous profiling with Pyroscope, on demand

**Context.** Capacity planning (1 million instruments) needs to know where CPU and allocations go under load, function by function. Traces and metrics say how long and how much, not which code. A profiler must not cost anything when nobody looks, must not change the service images, and must work on .NET 11 (the Pyroscope .NET profiler documents .NET 8 to 10).

**Decision.**
- `mise run platform:profiling on|off` (`components.profiling`, off by default) installs Pyroscope 2.4.3 in `monitoring` (single binary, read-only root filesystem, `/tmp` as an `emptyDir`) and attaches the Pyroscope .NET profiler 1.6.1 to every JIT service: an init container copies it from the `dotnet-profiler` image (`deploy/profiling`, download checked with `sha256sum -c`, debug symbols stripped: 185 MB → 15.8 MB) into an `emptyDir`, and the CLR loads it through `CORECLR_*` variables. CPU, allocations, lock contention, exceptions and GC are sent every 10 s, labelled by service.
- The Native AOT feeder has no CLR to attach to and the desk is nginx: neither is profiled.
- Grafana gets a Pyroscope datasource when profiling is on; the Pyroscope UI is reachable by port-forward.

**Measured** (workstation, pods freshly restarted, 5 min of warm-up, 2 min of sampling, same code, 2026-12-03):

| Service | Off | On | Cost |
|---|---|---|---|
| gateway | 123 MiB · 0.006 core | 145 MiB · 0.006 core | +22 MiB |
| instruments-api | 123 MiB · 0.009 | 138 MiB · 0.014 | +15 MiB · +0.005 |
| positions-api | 96 MiB · 0.005 | 119 MiB · 0.007 | +23 MiB · +0.002 |
| pricing-parameters-api | 109 MiB · 0.006 | 128 MiB · 0.009 | +18 MiB · +0.003 |
| pricing-silo | 184 MiB · 0.123 | 217 MiB · 0.145 | +33 MiB · +0.022 (+18 %) |
| Pyroscope server | — | 68 MiB · 0.03 | |

**Consequences.** About 180 MiB and a few hundredths of a core for the whole workstation while profiling is on, nothing when it is off. The first profiles already point at work worth measuring: thread pool spinning, decimal parsing and message copies in the silo. .NET 11 works with the 1.6.1 profiler; an upgrade of either is checked live before it ships.
