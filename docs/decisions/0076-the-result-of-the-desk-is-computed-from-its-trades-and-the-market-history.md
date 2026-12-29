# 0076 — The result of the desk is computed from its trades and the market history

**Status.** Accepted on 28 December 2026.

**Context.** The report of the day gives the greeks and the trades of the desk, but not what the desk won or lost since the morning. The usual way is to save the value of the positions every morning. It needs a job that runs exactly once whatever the number of pods, and a morning missed is a day without a result.

**Decision.**

- Nothing is saved in the morning. The positions compute the result of any period of at most 31 days on demand (`GET /v1/positions/result`): value of the options at the end, less their value at the start, less the premiums paid in between. The quantities come from the booked trades, the prices from the market history (`ListOptionMids`).
- A price is the median of the mids of the venues, each read at its latest quote of the five minutes before the instant.
- An option held at one end of the period without a recorded price there is **not measured**: it is counted next to the result and never priced at zero. An underlying with no measured option has no result.
- The positions read the history **with the token of the trader who asks**, passed on as it came, instead of a service account of their own. The cockpit asks for the `market-history.read` scope at sign-in. No secret, no Keycloak client and no Entra application is added, and the history is read only while a trader is asking.

**Consequences.**

- Any pod answers, and a day in the past can be asked again as long as the history is kept.
- The result covers options only. The hedges are kept by the desk, not in the positions, so a hedged desk read the options side of its result alone until [decision 0095](0095-the-result-of-the-day-counts-the-hedges.md).
- A trader signed in before this release has a token without the new scope: every option they held is "not measured" until they sign in again, at most 12 hours later.
- With Entra ID, the desk application must expose `market-history.read`, or every sign-in is refused.
