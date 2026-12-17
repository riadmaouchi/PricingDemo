# 0021 — Forward curve from the futures the venues quote with their options

**Context.** The engine took the carry of an expiry from the put-call parity of its quoted strikes (decision 0006) and fell back on one risk-free rate and one dividend yield per underlying (the 3-month US Treasury bill), whatever the expiry. Wings, short-dated and thinly quoted expiries had no parity, and crypto carry follows the futures basis, not the Treasury bill. The venues already send, with every option ticker, the price of the future (or synthetic forward) of its expiry and the index it is quoted against: Deribit `underlying_price` / `underlying_index` (`SYN.` for a synthetic) / `index_price`, OKX `fwdPx` with its index, Bybit `underlyingPrice` / `indexPrice`. Binance sends none.

**Decision.**
- The feeder keeps the latest venue forward of each chain (`VenueForward`) and sends it with the chain quotes (`OptionChainQuotesTick.ForwardPrice`, `ForwardIndexPrice`, `IsForwardFuturesPrice`); a forward that moves alone never republishes a chain, so conflation is unchanged.
- The engine keeps the newest forward per venue and chain; the futures carry of an expiry is the median across fresh venues of `ln(forward / index) / years` (`FuturesCarry`, not below one day to expiry). It replaces the dividend yield (`q = r − carry`), the rate keeps discounting.
- Order of the carry sources: forced by the desk, put-call parity, venue futures, desk parameters. The chain says which one it used (`Futures` with the number of venues).
- `UnderlyingGrain.DescribeForwardCurve` gives the curve of every quoted expiry (carry, forward on the composite spot, venues, real futures); MCP tool `describe_forward_curve`.

**Consequences.** Expiries without enough paired strikes get a market carry instead of a Treasury bill. The very short end is noisy (a few dollars of basis over one or two days is a large annual carry), which is why parity keeps priority. A rate curve per currency (MSD) remains the source of discounting.

**Revision (16 December 2026).** The carry of an expiry shorter than a week is read over a week (`FuturesCarry.MaturityFloorInYears`): divided by a year fraction of a day or two, a few dollars of basis turned into a double-digit annual carry (12.8 % at 1.6 days, audit 2026-12-03 finding I5). A chain also smooths its futures carry from one revaluation to the next (exponential, one-minute half-life, `FuturesCarry.SmoothedAfter`), so one noisy tick no longer moves every forward of the expiry.

