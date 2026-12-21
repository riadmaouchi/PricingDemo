# 0041 — A refused hit offers the part the desk accepts

**Context.** A client hitting a price for more than the desk limits allow (contracts, premium, notional or vega per trade, net dollar delta per underlying, net vega of the desk) was refused outright, and had to guess a smaller size and ask for a new price. The best platforms fill what they can. The maintainer chose how (20 December 2026): the refusal offers the quantity the desk accepts and the client hits it in one click; the desk never fills a part the client has not seen.

**Decision.**
- When a hit is refused for a risk limit, the desk computes the largest share of the request that every limit allows: the per-trade limits scale with the quantity (`DeskRiskLimits.AcceptableShareOf`), the net exposure of the desk may grow up to its limit and any trade reducing it is always accepted (`DeskExposure.AcceptableShareOf`). The offered part is that share of the requested quantity, rounded down to the precision the client used, and only when it is above zero and below the whole (`QuoteStream.PartOf`).
- The refusal carries it (`AcceptanceOutcome.AcceptableQuantity`, `QuoteAcceptanceMessage.AcceptableQuantity`). The ticket shows it with one button that hits that part at the price on screen (`AcceptPart` on the quote request hub, `IQuoteStreamGrain.AcceptPartAsync`).
- A part is traded at the price quoted for the whole request: a smaller size is never quoted wider, so the client gets a price no worse than the one shown for less risk. Last look, freshness and the limits are checked again for the part; the request is settled by that trade.
- A quantity the request does not offer (zero, more than requested, finer than its precision) is refused (`QuantityNotOffered`).

**Consequences.**
- No automatic partial fill: a client always sees and confirms the part before it trades.
- A new method beside `Accept` keeps the gateways and silos of two releases compatible during a rollout.
- The remaining quantity is not quoted further; the client asks again if it wants more.
