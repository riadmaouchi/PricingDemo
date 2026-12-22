# What the best RFQ platforms do that our two apps do not yet (17 December 2026)

A comparison of the client app and the trader cockpit with platforms built on the same split: a taker screen that asks for prices and a maker screen that answers them. It complements the [UI redesign plan](ui-redesign-plan-2026-12-17.md) with what the references do, and orders the gaps.

References read: Paradigm (RFQ builder, unified markets), Deribit Block RFQ (maker and taker channels, quote types), Adaptive Reactive Trader (open-source credit RFQ workflow), bank single-dealer platforms (Citi Velocity, UBS Neo, Barclays BARX), option strategy builders (TradingView, Barchart, OptionStrat), and published work on dealer RFQ pricing (size ladders, skew, last look). Sources at the end.

## 1. Client app (taker)

| Capability | Reference | What we have | Gap | Priority |
|---|---|---|---|---|
| Structure builder with presets (spreads, straddles, strangles, risk reversals, calendars), built from the buyer's perspective | Paradigm RFQ builder | Strategies of 2 to 4 legs requested from the ticket | Presets, the buyer's perspective made explicit, legs edited in one table | High |
| Delta hedge leg: add a future to make the package delta neutral | Paradigm "Add Future" | No future leg | A hedge leg priced from the forward curve (decision 0021) | Medium |
| Payoff chart at expiry and today, profit in green and loss in red, max gain, max loss, breakevens, greeks | TradingView, Barchart, OptionStrat | None | Payoff and risk summary in the ticket | High |
| Price tile: the live executable price with a countdown, accepted in the tile, confirmation in the blotter | Reactive Trader credit RFQ | Ticket with live bid and ask, validity, hit buttons | A countdown ring, a confirmation receipt, the trade appearing at once in Activity | High |
| Clear lifecycle: open, quoted, filled, cancelled, expired, with the reason (done: steps with their times in the price request ticket) | Deribit Block RFQ states | Statuses and the desk's reason on a refusal | Status timeline in plain words, expiry shown before it happens | Medium |
| Notifications: request sent, price received, filled, pulled (done: price arrived and outcome, toast and title count; a notification centre of the client's requests with browser notifications on its own click, #453) | Reactive Trader 4.5 | Toasts | Notification centre and optional browser notifications | Medium |
| Post-trade analysis: execution price against the market mid at the time of the trade | Single-dealer platforms (TCA) | My trades lists outcome and price | Slippage to mid and to the desk's theoretical at execution | Medium |
| Allocation of one trade to several accounts | Deribit (split across accounts) | One client account | Sub-accounts and allocation at the hit | Low |
| Request a price in words ("buy 10 BTC Dec 70k calls") (done: the client types it and the ticket opens on the option understood, #452) | Reactive Trader Credit NLP | None | Command bar parsing a request into the builder | Low |
| Portfolio: positions from my trades, marked, with P&L and expiries | Single-dealer platforms | None for clients | Client positions (UI plan K5; done: net contracts per option and net premium paid from my trades; marking at the market and P&L still to come) | High |

## 2. Trader cockpit (maker)

| Capability | Reference | What we have | Gap | Priority |
|---|---|---|---|---|
| Inbox notified in real time, sorted by urgency | Deribit maker channel, Reactive Trader sell side | Inbox with seconds left and edge (#201) | Sound or visual alert on arrival, unseen count in the tab | High |
| Quote by leg or by package | Paradigm leg prices, quoting by leg or by spread | Package price with automatic leg split | Edit one leg price and let the package follow, or the reverse | Medium |
| Pass on a request in one action | Reactive Trader "pass" | Reject with a reason | A one-key pass with preset reasons | High |
| Client quality next to the request (fill ratio, recent requests, profitability of the flow) | Deribit `taker_rating` | Client id only | Client card: requests, hit ratio, mark-out of past trades (done without mark-out: hit ratio, sides and contracts from the blotter; mark-out waits for the market after each trade, row below) | High |
| Pricing tiers per client and size ladders (wider spreads for larger size or weaker clients) | Dealer pricing literature (size ladders, tiers) | One spread and skew per request, size widening | Tiers per client and size, applied automatically, overridable | High |
| Inventory skew: lean the price against the desk position | Dealer pricing literature | Manual skew in ticks | Automatic skew from the desk delta and vega of the underlying | Medium |
| Cancel every quote at once | Deribit `cancel_all_block_rfq_quotes` | Desk halt | Already covered by the halt; add a keyboard shortcut | Low |
| Last look with a stated tolerance (done: the blotter states the rule with its values and the outcome of every hit, #455) | Price validation with a slippage tolerance | Version check and price no worse for the client | Show the tolerance and the last-look decisions in the blotter | Low |
| Automatic responder with a pluggable policy, the trader supervising | Maker SDKs with a pricing policy and last-look hook | Automatic pricing per request, manual override | Rules per underlying, size and client, a "fully automatic" switch per rule (UI plan C4) | High |
| Mark-out after the trade (P&L of each trade 1 s, 10 s, 1 min later) | Standard dealer analytics | Positions with P&L | Mark-out per trade and per client | Medium |

## 3. Both apps

| Capability | Reference | Gap | Priority |
|---|---|---|---|
| Desktop interop: open a chain or a request from another app | Reactive Trader on OpenFin with FDC3 | Not needed before a bank desktop asks for it | Low |
| Keyboard first for the cockpit, touch first for the client | Professional terminals and mobile trading apps | Cockpit shortcuts (UI plan C6), client layout responsive (K7) | High |

## 4. Order

1. **Client**: structure presets in a leg table, payoff chart with max gain, max loss and breakevens, price tile with countdown and receipt.
2. **Cockpit**: pass in one action, client card with hit ratio and mark-out, arrival alert.
3. **Cockpit**: pricing tiers per client and size, then the automatic responder rules.
4. **Client**: portfolio, lifecycle timeline, post-trade analysis.
5. **Both**: inventory skew, quote by leg, hedge leg, notifications.
6. Allocation, words to request and desktop interop when a client asks.

Each item ships with its tests, its texts in both languages, and the bundle budget of its app.

## Sources

- [Paradigm: RFQ, request for quotes](https://docs.paradigm.co/unified-markets/rfq-request-for-quotes), [taker's perspective](https://docs.paradigm.co/unified-markets/rfq-request-for-quotes/taker-s-perspective), [Unified Markets](https://paradigm.co/blog/introducing-unified-markets), [SignalPlus with Paradigm](https://signalplus.gitbook.io/signalplus-tutorial/how-to-use-paradigm-with-signalplus)
- [Deribit Block RFQ](https://support.deribit.com/hc/en-us/articles/25951371614621-Deribit-Block-RFQ), [Block RFQ API walkthrough](https://docs.deribit.com/articles/block-rfq-api-walkthrough)
- [Reactive Trader 4.0.0](https://newreleases.io/project/github/AdaptiveConsulting/ReactiveTraderCloud/release/v4.0.0), [4.5.0](https://newreleases.io/project/github/AdaptiveConsulting/ReactiveTraderCloud/release/v4.5.0), [Adaptive showcase](https://weareadaptive.com/showcase/)
- [Single-dealer platforms](https://www.Wikipedia.org/wiki/Single-dealer_platform), [Citi Velocity, single-dealer platform of the year](https://www.risk.net/awards/2441059/single-dealer-platform-year-citi)
- [TradingView options strategy builder](https://www.tradingview.com/support/solutions/43000707214-options-strategy-builder-design-your-trades-with-precision/), [Barchart payoff chart](https://www.barchart.com/trader/help/options/payoff_chart.php)
- [Market making by an FX dealer: tiers, pricing ladders and hedging](https://arxiv.org/html/2112.02269v3), [RFQ market making with size ladders](https://arxiv.org/html/2603.10569)
