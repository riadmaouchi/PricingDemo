# UI redesign plan: a dealer cockpit and a client trading app (17 December 2026)

Decision 0030 split the desk into two pages, but both still open on the same option chain board, in the same shell, with the same top bar. A trader and a client see almost the same screen; only a few columns and views differ. The two products answer different questions and should not look alike:

| | Trader cockpit | Client app |
|---|---|---|
| Question of the user | "Where should I make my price, and which requests need me now?" | "What does this cost, can I trade it, what did I trade?" |
| Unit of work | A request for stream to answer, a price to make against the market | An option or a strategy to buy or sell |
| Density | Dense, keyboard first, several panels at once, live everything | Calm, one task per screen, touch friendly, explained |
| References | Dealer side of Bloomberg RFQe and Tradeweb, Deribit Block RFQ maker view, Paradigm maker | Deribit, OKX and Binance options apps on the taker side, Paradigm taker, broker option chains |

## 1. Trader cockpit: price, beat the market, answer requests

### Layout

A workstation of docked panels (resizable, saved per trader), opening on the **request inbox**, not on a chain:

```
┌ Risk strip: net delta, vega, gamma per underlying · limits used · desk halt switch · feed health ┐
├──────────────────────────┬───────────────────────────────────────────┬─────────────────────────┤
│ Request inbox            │ Pricing workbench (the selected request)  │ Market of the request   │
│ new, priced, expiring    │ legs, desk fair, market bid/ask per venue │ smile around the strike │
│ sorted by urgency        │ my price: spread, skew, vol shift, manual │ venue book, trades      │
│ keyboard: J/K, Enter     │ edge against fair and against the market  │ position and exposure   │
│                          │ price / pull / reject (one key each)      │ after the trade         │
├──────────────────────────┴───────────────────────────────────────────┴─────────────────────────┤
│ Chains and pricing sheets (tabs): the market view and the trader's own rows                    │
└────────────────────────────────────────────────────────────────────────────────────────────────┘
```

### What changes

| # | Feature | Why | Effort |
|---|---|---|---|
| C1 (done: the inbox is the home of the cockpit, open requests first, soonest expiry on top, seconds left and edge) | **Request inbox** as the home: every open request with client, instrument, size, time left, its current price and edge, sorted by urgency; new requests flash and sound (optional) | The trader's first job is answering requests, today they sit in a blotter tab | 3 d |
| C2 (done: the workbench of the selected request shows the desk fair, the screen, my price and its edge in ticks) | **Pricing workbench** for the selected request: desk fair, market best bid/ask with venue, my bid/ask, edge to fair and to the market, quote version and validity; controls for spread, skew, volatility shift, manual price with collar | Today the controls are spread over the blotter detail | 4 d |
| C3 (done: shortcuts fill the manual prices) | **Price against the market**: "join best", "improve by one tick", "at fair ± n ticks" buttons; a warning when my price is through the market or outside the desk fair collar; the screen market shown on the same axis as my price (a price ladder) | "Make better prices according to the market" needs the market next to my price, in ticks | 3 d |
| C4 (done: rules per underlying, size and delta band with a minimum edge, a request arrives priced, the trader edits them from the parameters view) | **Auto-pricing rules per underlying and size**: default spread, skew by delta, size widening, minimum edge; a request arrives already priced and the trader only overrides | Answer faster; most requests need no manual touch | 4 d |
| C5 (done: the strip shows the halt state, every delta and vega against its limit and the halt switch above every view; the exposure a request would add is shown in its detail) | **Risk strip** always visible: desk greeks against limits, the exposure a request would add before it is priced, halt switch | Price with the book in mind | 2 d |
| C6 (done: Cmd+K palette; J / K / X, ← / → by a tick, P manual price, R reject in the blotter) | **Keyboard-first**: command palette (Cmd+K), J/K to move in the inbox, P price, X pull, R reject, arrows to move price by a tick | Speed under load | 2 d |
| C7 (done through C9: the panel beside the chain with its resizable separator, then named workspaces where chains, the smile, sheets, requests for stream, positions and markets are widgets placed freely; a docking library was not needed) | **Docking layout** saved per trader (gateway store, like pricing sheets); chains and pricing sheets become panels | One screen arranged the trader's way | 4 d |
| C9 (done: the chain columns, widths, smile, detail and signal threshold saved per user by the gateway; named workspaces of freely placed widgets (decision 0037) stored per user by the gateway: chain, smile, sheets, requests for stream, positions and markets in the cockpit; chain with its ticket, own trades and markets on the client site) | **Own workspace for traders and clients** (asked on 19 December 2026): each user saves and customises their layout, the AG Grid columns shown and a workspace where they add, move and remove widgets (chain, smile, blotter, positions, sheets, markets for the trader; chain, ticket, activity for the client), saved per user by the gateway | Every user arranges the screen they work in | 5 d |
| C11 (done: `mise run dev:tools` on Aspire adds RedisInsight and the broker console next to pgweb; `testingTools.enabled` deploys on the workstation a read-only pgweb per database, RedisInsight on both Valkeys and Redpanda Console; Keycloak keeps its own admin console, nothing to add) | **Optional testing tools** (asked on 19 December 2026): a preconfigured PostgreSQL client and the like for Valkey, the broker and Keycloak, off by default (started: `mise run dev:tools` on Aspire adds RedisInsight and the broker console next to pgweb; `testingTools.enabled` deploys on the workstation a read-only pgweb per database, RedisInsight on both Valkeys and Redpanda Console; Keycloak keeps its own admin console) | Inspect the platform without installing anything | 2 d |
| C10 (done: the option chain and quote request hubs shared by every tab through a SharedWorker, each stream opened once; layout, chain columns and favourites follow from tab to tab) | **Several tabs at once** (asked on 19 December 2026): a SharedWorker holds one SignalR connection per hub for every tab of the browser and fans the streams out, preferences changed in one tab reach the others (BroadcastChannel) | Many screens without many connections | 3 d |
| C8 | Chains in the cockpit keep the dense grid: theoretical, desk fair, venue quotes, edge, signals, inspector | Market view for the trader | existing |

### Visual identity

Dark by default, dense typography (tabular numbers, 13 px), colour reserved for meaning: edge (green to the desk, red against), urgency (amber when a request is about to expire), stale data (grey hatch). No decoration.

## 2. Client app: a classic trading application

### Layout

```
┌ Header: logo · Markets · Trade · Portfolio · Activity · account ┐
├─────────────────────────────────────────────────────────────────┤
│ Markets: underlyings as cards (price, 24 h change, implied vol) │
│ Trade: chain simplified (strike, bid, ask, mid IV) by expiry   │
│        → order ticket on the right: buy/sell, quantity,        │
│          strategy builder (call spread, put spread, straddle)  │
│          payoff chart, max loss / max gain, breakeven          │
│          "Request a price" → live executable price, countdown, │
│          one-click trade, confirmation                         │
│ Portfolio: what I traded and what it is worth now             │
│ Activity: my requests and trades with their outcome           │
└─────────────────────────────────────────────────────────────────┘
```

### What changes

| # | Feature | Why | Effort |
|---|---|---|---|
| K1 (done: Markets, Trade and Activity, the portfolio inside Activity) | **Own shell and navigation** (Markets, Trade, Portfolio, Activity), light theme by default, no trader vocabulary (no "desk", "RFS", "skew", "edge") | Today it is the cockpit with fewer tabs | 2 d |
| K2 (done: strikes around the money, every strike on demand, tap a price for a ticket, the mid implied volatility of each side) | **Simplified chain**: by expiry tabs, strikes around the money first, bid/ask/mid IV only, a "show all strikes" switch; tap a price to start a ticket | A client chooses an option; the cockpit grid is for traders | 3 d |
| K3 (done: presets, editable legs, payoff chart, max gain and loss, breakevens, and the greeks in plain words) | **Order ticket with strategy builder**: preset strategies, legs editable, payoff chart, max gain/loss, breakeven, greeks summary in plain words | What a client needs to decide | 5 d |
| K4 (done: request, live price with countdown, trade and receipt) | **Request a price as a flow**: request → live price with countdown → trade → confirmation receipt; clear states (waiting for the desk, price pulled, expired, rejected with the reason) | The RFS mechanics become a normal "get a quote" experience | 3 d |
| K5 (done: positions from the client's own trades in Activity) | **Portfolio**: positions built from the client's own trades, marked at mid, P&L, expiry calendar | A client app shows what I hold (the endpoint is a new client-scoped read) | 4 d |
| K6 (done: outcome filters and CSV export) | **Activity**: "My trades" becomes a timeline with filters and CSV export | Existing view, reshaped | 1 d |
| K7 (started: axe over every section of the client site and its price ticket in the desk tests; an end-to-end check on a phone screen, no sideways scroll and no serious axe finding with contrast) | **Responsive and accessible**: works on a phone, AA contrast, keyboard and screen readers | Clients are not on trading screens | with each item |
| K8 (done: client startup 108.3 KB gzip, SignalR on demand and the signed-in site on its own chunk, libraries kept) | **Bundle**: the client app built from its own entry with its own small component set, 120 KB target (npm workspaces of the architecture plan, E4) | Fast first screen | with E4 |

## 3. Shared kit, nothing else shared

`desk-kit`: wire types, hub connection, formatters, i18n, theme tokens, number inputs, accessibility helpers. Each app owns its shell, navigation, layout and components; a component moves into the kit only when both apps use it unchanged.

## 4. Order

1. **K1, C1, C2** (9 days): the two apps stop looking alike: a client shell, and the cockpit opening on its inbox and workbench.
2. **C3, C5, K4** (8 days): price against the market with the book in view; the client quote flow.
3. **K2, K3** (8 days): a chain and a ticket made for clients.
4. **C4, C6, C7** (10 days): faster trader with rules, keyboard and layout.
5. **K5, K6, K8** (5 days and the workspaces).

Each step ships with its tests (Vitest, Playwright in Chromium and WebKit, axe), visual references updated on purpose, and the bundle budgets of both apps.
