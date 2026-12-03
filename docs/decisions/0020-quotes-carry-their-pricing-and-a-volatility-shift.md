# 0020 — Every executable quote carries what it was priced with; a trader shifts the volatility of one request

**Context.** A request for stream kept, for each executable quote, only its prices, the theoretical value, the half spread and the skew. Nobody could tell at which volatility, forward or parameters version a trade had been priced, and a trader could only widen or skew in ticks: the usual gesture of an option trader, quoting one client or one size a few volatility points away from the desk, did not exist.

**Decision.**
- Chain updates publish their volatility and carry sources (`OptionChainTheoreticalValuesUpdate.VolatilitySource`, `CarrySource`). A request turns each leg line into `OptionPricingInputs` with `PricingConditions`: model volatility, vega, forward, spot, parameters version and both sources.
- Every `ExecutableQuote` carries `PricedWith`, one `LegPricingTrace` per leg, and the volatility shift it was priced with; a `Trade` keeps those of the version the client hit, so the journal of the request records exactly what each trade was priced with.
- A trader shifts the volatility of one request (`QuoteStream.ShiftVolatility`, hub `ShiftVolatility`, at most ±20 points): each leg's theoretical value moves by its vega times the shift (first order, never below zero), the shift stays on every later market update and survives restoration, and it is a `VolatilityShifted` decision with its author. The desk parameters and the other requests do not move.
- Only the trader blotter receives the trace and the shift (`QuoteStreamMessages.ToDeskMessage`); the client watch never does.

**Consequences.** The shift is a first-order approximation through vega: precise for a few points, less for large shifts on short-dated or deep out-of-the-money options. The desk shows the trace in the request detail ("Pricé avec") and the shift as a stepper of half points; the stepper keeps the pending target until the server confirms it, so quick clicks accumulate.
