# 0081 — The desk watches the pegs of the stablecoins

**Status.** Accepted on 28 December 2026.

**Context.** The desk is to settle premiums in a token that stands for a dollar (axis 12 of the improvement plan). A stablecoin is worth one dollar only as long as the market believes it. Until now the platform read tether alone, to convert the venues that quote in it, and no trader saw it. On 28 December 2026 Kraken quoted USDC at 0.9998 dollar, USDT at 0.9990 and EURC at 1.06643 dollar for a euro at 1.06638.

**Decision.**

- USDC is the reference of the desk: it is quoted in dollars, as the prices of the desk, and its issuer is authorised in the European Union. EURC, of the same issuer, stands for the euro. USDT is followed because Binance and Bybit quote in it.
- Kraken streams the four prices needed (USDT, USDC, EURC and the euro, in dollars) whenever it streams an underlying; Coinbase streams USDT, the only one of them it still quotes in dollars. They take the path of any underlying: feeders in pairs, venue timestamps, composite spot.
- A peg is the price of the token divided by the price of its own currency, so a move of the euro is never read as a depeg of EURC.
- Beyond 0.25 % the peg is strained, beyond 0.5 % it is lost. The second threshold is the one that already sets aside the venues quoting in tether. The first is above the usual gap of USDT (0.1 %).
- A token trades less often than bitcoin: its peg is read on quotes of the last 5 minutes, not of the last 10 seconds. Without one the peg is unknown, never held.
- The pegs are read by a stateless grain and shown to traders only.

**Consequences.**

- USDC, EURC and the euro come from one venue: a wrong price on Kraken is not corrected by another. Bitstamp quotes USDC and the euro and can join.
- The watch warns; it refuses nothing yet, since no venue of the platform quotes in USDC and nothing is settled in a token. The ledger and the settlement (steps 12.2 and 12.3) will refuse a token whose peg is lost or unknown.
- The thresholds are a judgement on one day of prices, to be revised on recorded ones.
