# 0019 — The market supplies volatility and carry unless the desk forces its parameters

**Context.** Each underlying has calibrated pricing parameters (volatility, risk-free rate, dividend yield). The engine replaces them as soon as the market says more: the smile values each strike when an expiry quotes enough strikes, and the put-call parity supplies forward and discount factor when 3 strikes are paired (decisions 0006 and 0016). A trader could change the parameters through the API but not from the desk, could not see which input the engine was really using, and a change of volatility on a quoted chain had no effect at all, since the smile replaced it.

**Decision.**
- Parameters carry two holds: *forces volatility* (no smile: every strike is valued at the parameter volatility) and *forces carry* (no parity: the parameter rate and dividend are used). Without a hold the market keeps the last word.
- Every change is a revision kept in `underlying_pricing_parameters_revisions`: values, holds, origin (`Trader` or `Calibration`), author (`preferred_username` of the token) and time. Calibration never overwrites what the desk forces: it calibrates only the part that is not held, and leaves an underlying whose two parts are held untouched (`ForcedByTheDesk`).
- The gateway sends writes to the pricing parameters API (`PUT`, `POST`, `PATCH`, `DELETE`) only for the `trader` desk role (`pricing-parameters-changes` route, policy `desk-trader`): access tokens do not carry desk roles, the gateway session does.
- Each chain describes what it priced with (`OptionChainGrain.DescribePricingInputs`, hub `DescribePricingInputs`): volatility source and strikes in the smile, carry source and paired strikes, rate, dividend, discount factor, forward. The desk shows it next to the desk parameters, their author and their history, and lets a trader change them with the version read (a concurrent change answers 409).

**Consequences.** Forcing a parameter changes executable prices for every client at once: it is a trader decision, versioned and attributed. Personal what-if scenarios that never reach client prices are a separate feature.
