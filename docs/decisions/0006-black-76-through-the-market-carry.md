# 0006 — Black-76 through the market carry

**Context.** A review noted that Deribit inverse options would be better valued with Black-76 on the future than with Black-Scholes on the index.

**Decision.** No second model: when the market quotes at least three strike pairs, `MarketCarry` infers the forward and the discount factor from put-call parity and the valuation uses them. Black-Scholes with that rate and carry yield is exactly Black-76 on that forward. Converting inverse premiums (coin × index) gives a dollar value consistent with linear settlement.

**Consequences.** A chain without enough quotes stays valued with the calibrated rate and no carry; reading the price of the expiry future as forward is the next improvement if those chains matter.
