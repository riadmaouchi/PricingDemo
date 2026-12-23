# 0055 — Venue trades are published as traded volume per second

**Status.** Accepted by the maintainer on 23 December 2026: the hedge venue and the algorithms read the trades of the venues rather than a size invented from spot moves.

**Context.** Three parts of the execution plan wait for what the venues trade, not only for their prices:
- a passive slice (item A3, `RestingSlice`) fills only when the market trades through its limit, and an iceberg shows its next part once the shown part has filled; the simulated hedge venue cannot decide either from a spot price;
- a POV hedge is refused (`VolumeNotAvailable`) and a VWAP hedge falls back to TWAP for lack of a volume profile (decision 0052);
- the market history keeps no traded volume yet (decision 0053), so backtests replay prices without size.

The feeders already receive trades from some venues and keep only their price: Binance sends aggregated trades (`aggTrade`, quantity `q`), Bitstamp its trades (`live_trades`, `amount`), and Coinbase a ticker on every match (`last_size`). Bybit, OKX and Kraken send tickers without the size of a trade and need their trade channel (`publicTrade`, `trades`, `trade`).

The maintainer chose this over two alternatives: a size invented from each composite spot move (fast but a made-up figure), and leaving A3 aside.

**Decision.**
- **A feeder reads the size of each trade** a venue sends with its price (`VenueTick.TradedQuantity`), on Binance, Bitstamp and Coinbase with their price messages, on Bybit (`publicTrade`, block trades left out) and Kraken (`trade`, without its opening snapshot of past trades) from their trade channel, whose trades count in the volume only and never move the spot. OKX comes later: it trades these underlyings in tether while its spot here is a dollar index, so its trades need a venue of their own to be converted.
- **Trades are aggregated per venue, underlying and second of the venue timestamp** (`TradedSecond`: volume, low, high, volume weighted price, trade count) and published once the second is over, on a new durable topic `market-data.venue-traded-volume`. A second carries no quote: nothing is conflated away, and a second without trade is not published.
- **A/B feeders** (decision 0012): both members of a pair aggregate the same trades on the same venue timestamps and publish the same second. Readers keep one second per venue, underlying and second; when the two differ because a member lost trades, the one with the larger volume is kept, since a lost trade can only remove volume.
- **Readers:**
  - the `UnderlyingGrain` keeps the last minutes of traded seconds per venue: the volume a POV slice takes a share of, and the profile a VWAP slice follows;
  - the simulated hedge venue fills a resting slice against the seconds after it rested whose low (for a bid) or high (for an offer) trades through its limit, up to the volume of those seconds, at the limit price;
  - the market history records every traded second (a hypertable beside the spot ticks), and the Parquet archive gains a `traded-volume` kind.

**Consequences.**
- One more message per venue and underlying and second at most; quiet markets send nothing. The topic joins the NATS permissions of the feeders, the pricing silo and the recorder, the event hubs of the Azure transport, and the topic list of Redpanda.
- POV leaves `VolumeNotAvailable` once the underlying has seen traded seconds from a venue, and VWAP reads a real profile.
- What the venues traded while a POV order was paused is not counted when it resumes: it would trade its share of the whole pause at once.
- A passive hedge is an algorithm of its own (`Resting`), not a way to place TWAP slices: the whole order rests at the limit, an iceberg when it shows part of its size, and expires with what it filled. A limit that already crosses the market is refused, since it would fill at a worse price than the market.
- A second is matched once it is 5 s old, so the seconds of a slower venue and the larger volume of the second feeder are in before it is read; a second counts its whole volume at its furthest price, which can fill more than was really traded beyond the limit.
- The underlying gives its traded seconds in dollars (tether venues at the tether basis, set aside when tether leaves the dollar), so a limit in dollars is compared with dollars.
- Trades of a venue whose feed is down are missing, never estimated: a slice resting while its venue is silent stays unfilled.
- The changes ship in order, each with its tests: feeder aggregation and publication, the underlying grain, the market history, then the simulated venue and the passive and iceberg slices of the hedge order.
