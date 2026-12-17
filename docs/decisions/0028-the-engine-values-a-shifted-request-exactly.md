# 0028 — The engine values a shifted request exactly

**Context.** A trader shifts the volatility of one request for stream by up to ±20 points (decision 0020). The shift moved each leg by its vega times the shift: right for a few points, wrong for large shifts on short-dated or deep out-of-the-money options (audit 2026-12-03, finding I3), while the desk fair is revalued exactly. The quoting context cannot price an option itself: it depends on Pricing only through its contracts, and copying Black-Scholes into it would duplicate the model.

**Decision.**
- `IOptionChainGrain.ValueWithVolatilityShiftAsync` values options of a chain with Black-Scholes at their desk volatility plus the shift, on the market of the latest revaluation (spot, carry, years to expiry), never below the lowest desk volatility.
- A request whose shift is not zero asks the chain for those values when the trader shifts it and with every chain update of its legs; the values travel with the market inputs of the leg (`PricingConditions.ExactlyShiftedVolatilityPoints`, `ExactlyShiftedTheoreticalValue`), and `OptionPricingInputs.ShiftedBy` takes the engine value when it is for the shift asked, the first order through vega otherwise. A new shift is quoted once, already at the engine value.
- When the engine cannot answer, the request logs it and keeps the first order shift.

**Consequences.** A shifted request costs one more grain call per chain update of its legs; requests without a shift cost nothing more. The pricing trace of a shifted quote carries the engine value. Decision 0020 stands, except for its first order approximation.
