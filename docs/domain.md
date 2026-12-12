# Market data, pricing and trading

The vocabulary follows the glossary of [CLAUDE.md](../CLAUDE.md#glossary): option chain, listed option, expiry slice, underlying market, theoretical value, pricing sheet, composite spot, A/B feeds, venue listing, tick size schedule, market quote, implied and model volatility, request for stream, executable quote, last look, desk position.

## Market data sources

All sources are public and free.

| Venue | Spot | Option chains | Other |
|---|---|---|---|
| Deribit | Index over WebSocket | BTC and ETH (inverse, premium in coin), linear USDC options | DVOL volatility index |
| Binance | WebSocket `aggTrade` | BTC, ETH, BNB, SOL, XRP, DOGE (`<underlying>usdt@optionMarkPrice`) | Daily closes for realised volatility |
| Bybit | WebSocket `tickers` (application ping) | BTC, ETH, SOL, XRP, DOGE (`tickers.<symbol>`, batches of 50) | — |
| OKX | WebSocket `index-tickers` (text ping) | BTC, ETH (`tickers`, `opt-summary` for mark volatility, `index-tickers`) | — |
| Coinbase | WebSocket `ticker` | — | — |
| Kraken | WebSocket v2 `ticker` | — | — |
| Bitstamp | WebSocket `live_trades` | — | — |
| FRED | — | — | 3-month Treasury bill rate (DGS3MO) |

### Real-time feeds

Each venue adapter (`IVenuePriceStream` for spots, `IVenueOptionTickerStream` for options) only builds the subscription and reads one message. `StreamingVenuePriceSource` and `StreamingOptionQuoteSource` own the connection, the pings, a bounded receive buffer (512 KB, so a stalled consumer throttles the venue instead of filling memory), and reconnect only on a closed or silent connection (60 s), never on a timer. REST polling is the configurable fallback (`Delivery=Polling`).

| Venue | Option feed | Conversion to dollars |
|---|---|---|
| Deribit | One connection subscribed to `ticker.{option}.100ms` of the followed underlyings and to `instrument.state.option.any`, which adds every new strike or expiry without reconnecting | Inverse options converted with the Deribit index; USDC options already in dollars |
| Binance | `wss://fstream.binance.com/market/stream`, one `<underlying>usdt@optionMarkPrice` stream per underlying (every option, every second) | Prices in USDT |
| Bybit | `tickers.<symbol>` for every `Trading` option of `instruments-info`, batches of 50 | Dollar prices |
| OKX | `tickers` per option, `opt-summary` and `index-tickers` per family; 60 per request (requests under 4 KB) and 300 options per connection, connections opened 500 ms apart: beyond about 400 options OKX drops a connection after a minute | Coin premium × index, sizes × `ctVal` × `ctMult` |

### Conflation

| Stage | Rule |
|---|---|
| Feeder books | `VenueSpotBook` and `OptionQuoteBook` keep the latest tick per venue or option; a quote is republished only when its market changes (bid, ask, sizes, mark, volatility), never for a new timestamp alone |
| Feeder relays | Spots every 100 ms, option chains every 250 ms, only what changed; an unchanged chain whose venue keeps restamping it is republished every 30 s for liveness |
| Underlying grain | Newest tick per venue and option venue symbol by venue timestamp; older or duplicate ticks from the other feeder are dropped |
| Chain grain | Inputs only mark the chain changed; a timer revalues it at most every 250 ms while it has watchers |
| Gateway | One upstream stream per chain shared by every trader, latest value only |
| Desk | Deltas only for values whose display changes |

With the four option venues live, conflating on market changes took the feeder from 1.0 to 0.3 core and the silo from 0.28 to 0.09 core ([benchmarks](benchmarks.md#option-quote-conflation-optionquoteconflationbenchmarks)).

### Composite spot

The composite spot of an underlying is the median of the fresh venue spots (younger than `Pricing:VenueQuoteStalenessThreshold`, 10 s), computed by `UnderlyingGrain`. A venue whose option chains were not refreshed for two minutes is forgotten by pricing. A spot older than `Pricing:SpotStalenessThreshold` (5 s) flags every theoretical value stale; values are never hidden.

## Reference data

Every consolidated option carries its **venue listings** (table `instruments.venue_listings`): venue symbol, premium currency (BTC for inverse options, USDT or USDC otherwise), contract multiplier, minimum quantity and **tick size schedule** by price step (Deribit: 0.0001, then 0.0005 above 0.005). Bids round down to the tick, asks round up.

The **reconciliation** (`POST /v1/option-chains/reconciliations`, the desk **Synchronize** button, and a CronJob every 15 minutes):

- lists new chains and strikes added during the day;
- revises a listing whose tick, multiplier or minimum quantity changed;
- **delists** logically (`DelistedAt`) what a venue no longer trades, never deleting; an **unavailable** venue never delists anything;
- publishes `OptionChainRevised`: chain grains reload their composition and traders get a new snapshot.

A second CronJob purges chains expired for more than 90 days.

## Valuation

### Model

Black-Scholes per strike on the expiry slice (discount factors and time scaling shared by every option of an expiry), with greeks: delta, gamma, vega per volatility point, theta per day, rho per rate point. Valuing a chain of 500 strikes (1,000 options) takes about 19 µs without allocation. Deribit inverse options are handled as Black-76 through the market carry ([decision 0006](decisions/0006-black-76-through-the-market-carry.md)).

Expiries cut off at 08:00 UTC on the expiry date.

### Implied volatility

Solved per option on bid, mid and ask by a bounded Newton method started from the previous volatility. The pricing market of a crossed option is the tightest two-way venue, so bid and ask volatilities are never inverted.

### Market carry

The forward of each expiry comes from the **market**: a weighted regression of put-call parity (call mid − put mid against strike) on the near-the-money strikes quoted on both sides gives the forward and the discount factor, which also covers Deribit inverse options converted to dollars (their discount factor is spot over forward). The regressed discount factor is kept only when the rate it implies is within 25 points of the calibrated rate: on a short expiry its noise is multiplied by 1 / years (a one-day expiry showed a 60 % rate), so the calibrated rate fixes the discount factor and parity only reads the forward. Below three pairs, the calibrated rate is kept. The forward is shown in the chain header.

### Futures carry and forward curve

When an expiry has no put-call parity (fewer than three paired strikes), the venues still quote its futures or forwards next to the options (Deribit `underlying_price` against `index_price`, OKX `fwdPx`, Bybit `underlyingPrice` against `indexPrice`). The annual carry of the expiry is the median of `ln(forward / index) / years` across venues, with maturities floored at one day, applied as a dividend yield `q = r − carry` ([decision 0021](decisions/0021-forward-curve-from-venue-futures.md)). Order of precedence for the carry: put-call parity, then futures, then the calibrated parameters; a carry forced by the desk overrides all three. The short end is noisy (12.8 % annual carry measured at 1.6 days): parity keeps priority there.

### Pricing parameters, forced by the desk

Volatility, rate and dividend yield of each underlying are calibrated (Deribit DVOL, FRED) and versioned. A trader can **force** the volatility (the smile is then ignored) or the carry (put-call parity and futures are then ignored); calibration never overwrites a forced value, and every change is a revision with its author and time, shown in the parameters panel of the chain ([decision 0019](decisions/0019-desk-forces-pricing-parameters.md)). What a chain was really valued with is published as its **pricing inputs**: volatility source (smile, parameters, forced), carry source (put-call parity, futures, parameters, forced), rate, dividend, discount factor and forward.

### Desk marks and desk fair price

The trader states a volatility view per underlying and expiry **relative to the market smile**: an ATM shift (±30 points at most) and a skew shift (±20 points per 10 % of log-moneyness), the desk volatility floored at 1 %. The chain is revalued a second time at that desk volatility: the **desk fair price**. Requests for stream are quoted around it and edge is measured against it; clients never see it (the board sent to a client drops desk-only measures). Marks are kept by `DeskVolatilityMarksGrain` in the `desk` grain storage; **Back to the market** clears them ([decision 0022](decisions/0022-desk-fair-price-from-volatility-marks.md)).

### Volatility smile

At every revaluation the engine fits one SVI curve per expiry on the mid implied volatilities of out-of-the-money options, weighted by the inverse of their spread in volatility points, then corrects the residuals with a Gaussian kernel (bandwidth 0.04 in log-moneyness) that fades back to SVI away from quotes. Each strike is valued at its own volatility (**model volatility**); with fewer than five strikes quoted on both sides the chain keeps the calibrated volatility (DVOL).

Each quoted strike is valued **from its neighbours**: its own quote is left out of the residual correction, and a second SVI fit ignores outliers with Cauchy weights. A quote far from its neighbours therefore leaves the spread instead of being absorbed. On a real snapshot (BTC 25 December 2026), the gap to the market was 0.30 volatility point root mean square and 0.04 point at the money.

The weighted moments of the SVI fit are computed with `Vector<double>` (−20 % at 500 strikes, −25 % at 2,000, [benchmarks](benchmarks.md)).

### Revaluation and publication

```mermaid
flowchart LR
    spot[Composite spot] --> mark{chain changed}
    quotes[Venue chain quotes] --> mark
    params[Pricing parameters] --> mark
    listing[Chain composition] --> mark
    timer[Timer, RevaluationInterval] --> revalue
    mark --> revalue[Revalue: implied volatilities, market carry, smile, theoretical values, greeks]
    revalue --> update[Columnar update: one array per measure]
    update --> watchers[Gateway feeds and quote streams]
```

The published update is columnar (`OptionTheoreticalValueColumns`): one array per measure keeps every array under the Large Object Heap threshold up to about 5,300 options, and the gateway passes the arrays to the trader board without copying.

## Crossed markets and arbitrages

The best bid of one venue can exceed the best ask of another. The desk shows that market as it is, with both venues, and the inspector names them with the net gain after both taker fees. Fees per leg follow each venue schedule (desk `venueTakerFees`): 0.03 % of the underlying, capped at 12.5 % of the premium on Deribit, 7 % on OKX, 10 % on Binance, 12.5 % assumed on Bybit. Base schedules were read on 28 November 2026 on the public pages of [Deribit](https://support.deribit.com/hc/en-us/articles/25944746248989), [OKX](https://www.okx.com/en-us/learn/top-crypto-options-platforms) and [Bybit](https://www.bybit.com/en/help-center/article/Bybit-Option-Fees-Explained); sources disagree for Binance (0.024 % or 0.03 %), the desk keeps the higher one. The **Cross-venue arbitrages** card lists only the crosses that stay profitable after fees.

## Trade signals

For every out-of-the-money option (relative to the forward) the **Signal** column shows the side of the market closest to the theoretical value and the gap in ticks: positive when the theoretical value beats the executable price, negative for the ticks still missing. **Signal from** sets the threshold (0 to 10 ticks beyond the bid or the ask, to cover fees and slippage). The **Best opportunities** card ranks options from the closest to the farthest from their signal. Nothing is signalled on a stale spot, an expired chain, a crossed market or an option without a tick size. On liquid Deribit chains gaps mostly stay under one tick: an efficient market.

## Requests for stream (RFS)

A client asks for a price on a listed option and a quantity; the desk streams an **executable** two-way price until the client trades, cancels, or the request expires (2 minutes).

```mermaid
stateDiagram-v2
    [*] --> Streaming: RequestStream
    Streaming --> Pulled: trader pulls
    Pulled --> Streaming: trader resumes
    Streaming --> Accepted: client hits a valid version
    Streaming --> Rejected: trader rejects with a reason
    Pulled --> Rejected: trader rejects
    Streaming --> Cancelled: client cancels
    Pulled --> Cancelled: client cancels
    Streaming --> Expired: lifetime reached
    Pulled --> Expired: lifetime reached
    Accepted --> [*]
    Rejected --> [*]
    Cancelled --> [*]
    Expired --> [*]
```

| Rule | Detail |
|---|---|
| Automatic price | Centre = theoretical value + **skew in ticks**, rounded to the nearest tick, then ± **half spread in ticks** (1 by default): the spread is exactly twice the half spread and the theoretical value stays between bid and ask. `decimal` end to end. An option worth less than the spread is only offered |
| Screen | For a quantity covered by the size shown on screen on that side, the desk never quotes wider than the screen, never on the wrong side of the theoretical value |
| Size | Beyond the screen size, each doubling of the quantity adds one tick on that side (20 at most); without a known size the reference is one contract |
| Manual price | The trader sets bid and/or ask; they stay until the return to automatic pricing |
| Pull | The trader withdraws the price; the client sees no price and cannot trade until it is resumed |
| Last look | The client hits the version it sees with the price it saw. If the desk replaced it meanwhile, the client is served at the current price as long as that price is no worse for it; otherwise refused (`StaleQuote`). Refused as well after the 2-second validity (`QuoteExpired`) or without a price on that side. An unchanged price keeps its version; only its validity is extended |
| Execution | A durable `TradeExecuted` (`quoting.trades-executed`) with the trade id as message id: retried until it succeeds, deduplicated by the transport, never doubled |
| Rejection | The trader rejects an open request with a reason (200 characters at most); the client sees "Rejected by the desk" and the reason |
| History | Every effective change with its time and author: request, automatic pricing, manual price, pull, resume, rejection, refused hit, execution, cancellation, expiry, restoration. A settled request stays visible 5 minutes |
| Roles | Keycloak roles `client` (request, watch, hit, cancel) and `trader` (blotter, pricing, pull, reject, halt), required method by method by the hub; the desk shows only what the user may do |
| Ownership | Only the client who asked may watch, hit or cancel the request (token subject) |
| Risk limits | Maximum quantity, maximum premium per trade, maximum open requests per client (`Quoting` settings). The trader can **halt quoting** with a reason: every open price is pulled and new requests are refused until quoting resumes |
| Volatility shift | The trader moves the volatility of one request by up to ±20 points; each leg's theoretical value moves by vega × shift (first order), recorded as a decision, the desk parameters untouched ([decision 0020](decisions/0020-quotes-carry-their-pricing-and-a-volatility-shift.md)) |
| Pricing trace | Each executable quote carries, leg by leg, what it was priced with: theoretical value, model volatility, vega, forward, spot, parameters version and sources; the trade keeps it |
| What the client sees | Its bid, ask, validity, status, its own trade, and the decisions that concern it (requested, pulled, resumed, rejected, refused hit, traded, cancelled, expired) authored by "desk"; never the theoretical value, the half spread, the skew, the pricing trace nor trader names (`ToClientMessage`) |
| Fresh market only | A request quotes only while its market is fresh: spot not stale, chain not expired, last valuation younger than `Quoting:MarketDataTolerance` (10 s). Otherwise the price is withdrawn at once, never extended, and a hit is refused (`MarketDataStale`); quoting resumes with the next fresh valuation |
| Desk halt | Every halt pulls again every request still streaming; a request that reports itself streaming while the desk is halted (resumed alone, reloaded, or whose pull failed) is pulled again; acceptance refuses while the desk is halted (`DeskHalted`) and fails closed when the desk cannot answer |
| Listed terms | The option of a request is the one its chain lists under the option id: the client's right and strike are checked against the chain on its first valuation, and a request on an unlisted option or with other terms is rejected by the desk before any price (`RejectUnlessListedAs`) |
| Manual price collar | A manual bid is at most the desk fair and a manual ask at least the fair; a manual price needs a known fair; a side the fair moves through is withdrawn until the fair comes back (`PriceManually`) |
| Uncertain volatility | A leg valued at the calibrated volatility (no smile: too few quoted strikes or a feed outage) widens the automatic half spread by its vega × 5 volatility points, weighted by its ratio, rounded up to whole ticks (`UncalibratedVolatilityTicks`) |
| Durability | Every request, its decisions and its trade are written to Valkey (`quoting` grain storage); a trade is written before it is published, which resumes after an interruption without duplicates; a restored request says so in its history |

### Strategies

From the clicked strike and its neighbours the ticket offers call spread, put spread, straddle, strangle, butterfly and **calendar** (sells the clicked option, buys the same strike and right at the next tradable expiry read from the Instruments API).

| Rule | Detail |
|---|---|
| Legs | 2 to 4 distinct options of one underlying, possibly across expiries (each leg carries its own; the grain follows the chain of each), ratio 1 to 10, buy or sell |
| Price | Theoretical value = signed sum of the legs, quoted on the finest tick of the legs with the same rules as an option; the covered size is the one of the thinnest leg; a package may be quoted below zero (the client receives the premium), including by hand |
| Fill | The package price is split on the legs at their theoretical value; the gap lands on the most valuable leg whose price rises with it, otherwise on the most valuable leg while it stays at or above zero, otherwise every leg is lowered in proportion: no leg ever fills below zero (property `LegFillProperties`). A package whose legs all go one way is quoted and priced by hand only on that side of zero (`CanBeFilledAt`). Each leg publishes its own `TradeExecuted` with an id derived from the trade and the leg rank |

## Desk positions

Every executed trade is published as a durable `TradeExecuted`; the **Positions** service books it on the desk side (the client buys, the desk sells).

| Rule | Detail |
|---|---|
| Position | Net quantity per option (negative when the desk is short), weighted average open price, realised P&L when the position shrinks, reopened at the trade price when it flips side |
| Exactly once | Each trade is recorded with its id; a redelivered or duplicated message is booked once, across pods |
| Concurrency | The position carries a version; when two pods change it at once, the second reloads and replays (3 attempts, then the message is redelivered) |
| Read | `GET /api/positions/?underlyingSymbol=BTC` (scope `positions.read`); the desk **Positions** view with unrealised P&L against the theoretical value of the chain on screen |
| Chain risk | Aggregated greeks of the open positions of the chain on screen: delta, gamma, vega per volatility point, theta per day |
| Expiries | Open positions first, then expired ones (from 08:00 UTC on the expiry date), then flat ones, by expiry then strike |
| Storage | Dedicated PostgreSQL database, schema `positions`, EF Core migrations |
