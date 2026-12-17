# 0031 — Unlisted options valued on the surface, for the desk only

**Context.** Decision 0016 calibrates an eSSVI surface in shadow next to the smiles that value listed options, and the MCP tool `surface_volatility_at` reads it for any expiry, "never used to value or quote". Traders still need a price for an expiry or strike no venue lists: a client asks for an end-of-quarter date, or a pricing sheet (decision 0030) holds a strike between two listed ones. Audit 2026-12-03, finding I6.

**Decision.**
- `UnlistedOptionValuation` (Pricing.UseCases) values an unlisted option on the surface.
  - Expiries strictly beyond the first or last listed slice are refused (`BeyondTheListedExpiries`): no extrapolation in time.
  - Nothing is valued while the eSSVI surface keeps fewer than 80 % of the quoted options within their bid-ask spread (`SurfaceOutsideTheSpreads`), the measure decision 0016 already records.
  - The carry is the futures carry of the forward curve (decision 0021), linear in years between quoted expiries and flat beyond them. Without futures, it is the calibrated rate minus the dividend yield.
  - The volatility is read on the surface at the forward of that carry, and Black-Scholes values the option with the calibrated rate and a dividend yield equal to rate minus carry, so put-call parity holds on that forward.
- `UnderlyingGrain.ValueUnlistedOptionAsync` serves it. The value is null with a named refusal when nothing can be valued: `NoSurface`, `NoSpot`, `InvalidTerms` and the two above.
- The desk reads it through the MCP tool `value_unlisted_option` (trader role) and, later, through the pricing sheets of the cockpit.
- It is never a client price: a request for stream still needs a listed option with its venue listing and tick sizes.

**Consequences.**
- The surface stops being shadow only for unlisted terms. Listed options keep their smiles, and nothing changes for them.
- An unlisted price inherits the quality of the surface, so it disappears when the market leaves it (spreads, stale smiles) instead of drifting.
- Quoting an unlisted option to clients needs its own decision: no venue listing, no tick size, no hedge on screen.
