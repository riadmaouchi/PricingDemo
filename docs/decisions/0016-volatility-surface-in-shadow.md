# 0016 — Option chains keep valuing with their smiles; an arbitrage-free surface runs in shadow

**Context.** Each option chain calibrates its own SVI smile (plus a kernel residual correction). Nothing ties expiries together, so two smiles can cross (calendar arbitrage), and an expiry that is not listed has no volatility. Several models were built and measured live, in shadow, on eight BTC expiries (0.5 to 57 days), every 5 s, against the quotes the chains use, over six-minute runs (2026-12-02).

| Model | Outside the bid-ask (vol points, RMS) | Options within the bid-ask | Calendar arbitrages where quoted | Calibration |
|---|---|---|---|---|
| Smiles valuing today (SVI per expiry, fitted on mids) | 0.22 | 60 % | 0 to 26 | — |
| eSSVI (Hendriks–Martini slices, Mingone bounds) | 2.05 | 19 % | 0 | < 1 ms |
| SSVI (three global parameters) | — (3.95 vol points from the mids) | — | 0 | 7 ms |
| SVI under a calendar constraint, repaired to be guaranteed | 16.3 | 42 % | 0 | 18 ms |
| Lognormal mixture (three components, constant weights) | — (6 to 9 vol points from the mids) | — | 0 | 500 ms |

The quotes themselves hold no executable calendar arbitrage (a longer expiry offered below the bid of a shorter one on the same strike): 0 over every sample, while the smiles cross 10 to 26 times. The crossings come from fitting each expiry on its mids alone.

**Decision.**
- Chains keep valuing with their smiles: they are by far the closest to executable prices.
- The eSSVI surface stays in shadow (`VolatilitySurfaceComparison`, `UnderlyingGrain`): arbitrage-free by construction (θ increasing, ψ within the butterfly bounds and the calendar bounds ψ ≥ ψp·max((1+ρp)/(1+ρ), (1−ρp)/(1−ρ)) and ψ ≤ ψp·θ/θp, linear in T between slices), the basis to quote expiries that are not listed.
- The comparison measures, per model, the distance outside the bid-ask, the share of options within it, the error to the mids, the calendar and butterfly arbitrages within ±6 standard deviations of each expiry, and the executable calendar arbitrages of the quotes (log line per minute, `pricing.surface.*` metrics).
- SSVI, the guaranteed constrained SVI and the lognormal mixture are dropped.

**Consequences.** Valuation is unchanged. A model to replace the smiles would have to fit within the bid-ask and keep zero arbitrage; the quotes show such a surface exists, which a calibration under explicit constraints (sequential quadratic programming on the spread) could reach. A smile that crosses its neighbour is reported, not corrected.

**Measured again on 28 December 2026: the shape is the limit, not the calibration.** One public snapshot of the Deribit options quoted on both sides, twelve expiries from 1 to 368 days, out-of-the-money strikes only, valued on the forward Deribit gives for each expiry. Volatility points outside the bid-ask (RMS), and share of options within it:

| Model | Bitcoin, 449 options | Ether, 339 options |
|---|---|---|
| Smiles valuing today | 1.10, 79 % | 0.33, 99 % |
| eSSVI surface | 6.52, 38 % | 3.14, 61 % |
| Each eSSVI slice fitted alone, free of its neighbours | 6.41, 39 % | 2.59, 60 % |
| The same, its at-the-money variance free too | 6.32, 36 % | 2.39, 55 % |

- Removing every constraint between expiries hardly brings the surface closer: three parameters per expiry cannot follow these smiles. A better search or other starting points would not either.
- The figures are higher than on 2 December because every quoted strike is counted here, the far wings included, on another day: they compare the models with each other, not the two days.
- The quotes still hold no executable calendar arbitrage, while the smiles cross 46 times (bitcoin) and 72 times (ether).
- A surface both close to the quotes and free of arbitrage needs another construction: correcting the option prices themselves as little as possible, under linear constraints (prices decreasing and convex in the strike, increasing with the expiry), which takes a linear programming library.
