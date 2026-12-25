# 0061 — Index options are read from Alpaca, for personal use, once a key is given

- Status: accepted
- Date: 2026-12-24

## Context

Options on the S&P 500 only existed on the simulated market. Exchange data is licensed (#30), and most free sources do not cover index options or forbid automatic access. The free plan of Alpaca answers for SPX and SPXW options on its `indicative` feed (checked on 24 December 2026): two-sided quotes stamped by the venue, 200 requests per minute, no greeks, and the index level itself refused.

## Decision

- The market data feeder reads Alpaca only when `MarketData:Alpaca:ApiKeyId` and `ApiSecretKey` are set, and never next to a simulated market. Without a key nothing changes.
- Only the options settled at the close (root `SPXW`) are read: the monthly `SPX` root settles at the open, which the product does not describe (decision 0060).
- The level of the index is implied by put-call parity: the median over the five strikes nearest the money of `strike + call mid - put mid`, on the next trading day. It is a forward a few days out, a few basis points from the index.
- Every quote keeps the time stamped by the venue, never the time it was read, so a delayed feed shows as stale instead of passing for a live price.
- Nothing is asked while New York is closed. The index is read every 2 seconds and the chains every 15, so the two members of a feeder pair stay under the limit of one key.
- The contracts are listed from Alpaca too, on the next six weekly expiries and on the strikes that are multiples of 25: the exchange lists every 5 points, over a thousand contracts per expiry. The step is fixed rather than a window around the index, which would delist and list strikes as the market moves.
- The calibrated volatility of the index is the last VIX published by FRED, read through its API with the key of the market news. Without that key it is missing, never read from the token of the same symbol.
- A venue follows only the underlyings it trades (`UnderlyingsTradedOnVenue`). `SPX` is also the symbol of a token on crypto exchanges, whose price would otherwise enter the composite spot of the index.

## Consequences

- The quotes are derived by Alpaca, not those of the exchange, and their delay is not known yet: it is to be measured in session. They are for the personal use of the key's owner and are not to be shown to clients.
- The composite spot of the index has one contributor, so nothing cross-checks it.
- The key reaches the services under Aspire only; no shared environment carries it.
