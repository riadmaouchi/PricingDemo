# 0008 — Podman machine at 12 GB

**Context.** Raised to 14 GB for headroom, the VM was killed twice by macOS (krunkit stopped without a trace) while .NET builds and Stryker JS ran at the same time on the 16 GB Mac.

**Decision.** 12 GB (`PRICING_MACHINE_MEMORY_MB`), monitoring on demand (0003), a capped API server, Stryker JS limited to three workers, and no heavy work on the Mac while images build.

**Consequences.** About 7 GB free in the VM at rest; a 32 GB workstation can go back to 16 GB safely. Memory-hungry desktop applications (an IDE, a browser) still compete with the machine: with them open, macOS swapped the machine memory and the control plane restarted in a loop (2026-11-28).
