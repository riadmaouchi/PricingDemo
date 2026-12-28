# 0070 — The desk replays past crises on the book of today

**Status.** Accepted on 28 December 2026.

**Context.** The value at risk (decision 0069) reads the last thousand days, which hold none of the large crises of the market, and it moves the market by one day only. The stress grid (decision 0066) stops at a fall of 30 % and a rise of 25 volatility points. Deribit's public daily history shows that real crises went further:

| Crisis | Days | Bitcoin | Its volatility | Ether | Its volatility |
|---|---|---|---|---|---|
| Crash of May 2021 | 15 to 22 May 2021 | −27.3 % | +37.2 points | −44.3 % | +58.1 points |
| Lender failures | 10 to 17 June 2022 | −34.4 % | +36.1 points | −39.8 % | +30.6 points |
| FTX failure | 6 to 9 November 2022 | −19.2 % | +58.0 points | −23.4 % | +73.3 points |

**Decision.**
- **Each crisis is one more move of the same revaluation** as the value at risk, applied to today's book by the engine, hedges included, bitcoin and ether together. The result is shown under the value at risk, costliest first.
- **The closes are kept in the code** (`PastCrises`), daily closes of the Deribit perpetual and of its 30-day volatility index: they no longer change, and the replay works when the history cannot be read.
- **March 2020 is left out**: the volatility index did not exist yet, and a fall replayed without its volatility would understate the loss of a desk short of options.
- **It informs and refuses nothing.** The stress grid, which the loss limit reads (decision 0067), is unchanged: widening it would refuse more trades, which is a decision of its own.

**Consequences.**
- Several days are applied at once: no time decay, and no hedge rebalanced on the way.
- One 30-day index moves every expiry by the same number of points: the loss on short expiries is understated.
- Only bitcoin and ether are replayed; the panel names them.
