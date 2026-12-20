# The desk

A trading terminal built with React 19, [shadcn/ui](https://ui.shadcn.com) (Radix and Tailwind v4), AG Grid and uPlot. It talks only to the gateway: REST under `/api` with the session cookie and the `X-CSRF: 1` header, and one SignalR WebSocket per hub with MessagePack.

## Views
The desk is two applications ([decision 0030](decisions/0030-client-site-and-trader-cockpit.md), [UI redesign plan](ui-redesign-plan-2026-12-17.md)): the **trader cockpit** (`index.html`), described below, and the **client app** (`client.html`). The client app has its own shell: the same languages (French and English) and themes as the cockpit, light by default until the client chooses one, both chosen in the account menu of the header (`ClientAccountMenu`, with sign-out), a header with **Markets**, **Trade** (the chain of the chosen underlying and expiry, with requests for stream) and **Activity** (the client's own trades), its own texts (`clientMessages`), and none of the cockpit tools (views, status bar, favourites). On a phone the sections become a bottom bar.


| View | Who | Content |
|---|---|---|
| **Option chain** | everyone | Expiry strip, chain header (its freshness says **frozen** once no valuation arrived for a minute, two liveness republications of the venues: a cut stream no longer looks live, and the grid and inspector stop trusting the market), smile, grid, inspector, price request ticket (a notification when the price arrives and when the request ends, counted in the title of the page while it is hidden; the steps of the request: requested with its time, priced, then traded, expired, cancelled or declined with its time; a ring counting down the validity of the live price, a receipt once traded with the total premium, execution time and reference; with the payoff at expiry of the option or strategy: its shape before the price, then at the ask with max gain, max loss and breakevens; none for a calendar), best opportunities, cross-venue arbitrages; a trader puts the pricing sheet, the requests for stream or the positions beside the chain, resizes the separator, and finds that layout again at the next session (`SidePanelPicker`, `ChainWorkspace`, `/bff/desk-layout`); the receipt compares the executed price with the price the client clicked: filled at it, or improved by the last look (`priceImprovementOf`) |
| **Workspaces** | trader | Named workspaces, up to 10 per trader, switched by tabs, created, renamed and deleted; each is a grid of 12 columns where up to 12 widgets (option chain, smile of the chain followed, sheets, requests for stream, positions, markets) are placed by dragging their title and sized by their corner, or moved and resized one step at a time from the buttons of their header; saved per trader by the gateway (`/bff/workspaces`) and followed by every tab; the first workspace starts from the chain and the view the trader kept beside it ([decision 0037](decisions/0037-workspaces-of-free-widgets-per-user.md), `WorkspaceView`, `workspaces.ts`) |
| **Requests for stream** | trader | Each request names its client by the name it signed in with (the `name` claim, else its username, else the start of its identifier), carried from the request to the desk (`StreamRequest.ClientName`). The inbox the cockpit opens on (the trader's last view is remembered): a request arriving while the cockpit tab is hidden raises a browser notification once the trader allowed it ("Alert outside the tab", `alertArrivals`, one notification per request, tagged by its id); open requests first under "To answer", settled ones under "Settled", each section with its count, a bar under the seconds left draining with the life of the request, the one expiring soonest on top, with the seconds left (red in the last 15 s) and the edge of my bid and ask to the desk fair in ticks; the workbench of the selected request shows my price against the desk fair and against the screen in ticks, and warns when my price crosses the market; price shortcuts that fill the manual bid and ask (join the market, improve it by a tick, desk fair ± the half spread; never a bid above nor an ask below the fair, written in the trader's notation), applied by the trader; a card of the client of the selected request (requests, open ones, hit ratio over the prices it answered, buys and sells, contracts traded, over the requests the blotter shows); pass in one click with a preset reason (size too large, market moving too fast, no appetite at this strike) or reject with a typed one; a new request is announced, and counted in the title of the page while it is hidden; pricing controls and desk halt; keyboard: J / K (or the up and down arrows) move between requests, X pulls or resumes the selected price, the left and right arrows move an automatic price by a tick (skew), P goes to the manual bid and R to the rejection reason, never while a field is being typed in (`requestInbox.ts`, `blotterKeys.ts`, `priceKeyEffectOf`) |
| **Trade** | client (client app) | The market of the underlying above the chain: its price, the forward at the expiry, the implied volatility of the model and the days left to the expiry (`marketContextOf`); a light chain instead of the cockpit grid: the ten strikes nearest the forward first, every strike on demand, call and put bid and ask with the mid implied volatility of each side (a dash when the market implies none); a "Greeks" switch adds the delta and the theta per day of each side; tapping a price opens the price request ticket on that option; prices are paused (no button) while the market is stale, expired or frozen (`SimpleChain`); under the payoff of the ticket, what moves the value of the option or strategy in plain words: what it gains or loses if the underlying moves 1 % either way (delta and gamma), for one volatility point and for one day, from the greeks of the chain shown (`StrategySensitivities`, `strategyGreeks.ts`); a client not licensed for venue quotes sees the indicative prices of the desk (theoretical value) and its volatility instead of the screen bid and ask, said as such, each one asking for an executable price (`quotesTheScreen`) |
| **My trades** | client (client app, Activity) | My portfolio first, marked live: the market value, the profit against the net premium paid over all my trades, and the dollar delta (each underlying at its own spot, so underlyings add up) and vega per point of the book, as four figures; each position with its net contracts (legs and ratios included, a client sell counting negative), its mark at the market mid (the theoretical value, said so, when the market is one-sided), its value and its delta, from the chain of each live position streamed while the page is open (`LivePortfolio`, `portfolioMarks.ts`); live or expired, with the net premium paid; then the client's own settled requests, newest first: instrument and legs, quantity, outcome, side and price of the trade, the desk's reason on a refusal; never the decisions of the desk (`/api/request-history/mine`); filtered by outcome (all, traded, declined, cancelled, expired) and exported as CSV as shown (one line per request, legs written out, `my-trades-<day>.csv`); a "What if?" under them: the client types a spot move in percent and a volatility move in points and reads what the portfolio would make or lose (greeks of the moment, second order in spot, `portfolioMoveOf`), nothing sent |
| **Workspaces** (client) | client (client app) | The same named workspaces as the cockpit (decision 0037), with the widgets a client may see: the light option chain of the expiry chosen above, my trades and markets; saved per client by the gateway (`/bff/workspaces`) |
| **Positions** | trader | Desk positions by chain: open, expired, flat; realised and unrealised P&L; risk of the chain on screen; a risk ladder of the whole book of that underlying (every open expiry followed live: profit and loss at each spot move from −10 % to +10 %, second order, per expiry and for the book, with delta, vega per point and theta per day per expiry, `riskLadder.ts`); personal what-if: spot move in percent, volatility move in points and days ahead applied to the desk greeks of the chain on screen (delta, gamma, vega, theta), with a grid of spot and volatility moves; kept in the trader's browser only, it never reaches the desk parameters nor client prices |
| **Sheets** | trader | Pricing sheet: type a row in the last empty row (underlying, expiry, strike, right, side, quantity) and it is valued by the engine every second, listed options on their chain (desk fair, theoretical value, screen bid and ask, greeks), other strikes and expiries on the volatility surface or refused by name; duplicate and remove rows; the package line adds up premium at the desk fair and greeks; kept per trader by the gateway in `desk-state` (`/bff/pricing-sheets`, trader only, at most 20 sheets of 500 rows), the browser copy serving as a cache (decision 0030) |
| **Parameters and marks** | trader | Every underlying with its desk volatility, rate and dividend, what a trader forces (volatility, carry), who changed it and when; the desk marks of each expiry of an underlying with their author and reason; **Back to the market** releases what is forced or sets the marks to zero, with the reason typed once for the actions (required beyond the reason thresholds of decisions 0019 and 0022); expanding an underlying also lists the expiries it forces on their own (volatility, carry or both, released one by one) and forces another from typed percentages, the carry always as rate and dividend together (`ExpiryHolds`); the auto-pricing rules of the desk are edited below (client tier, underlying, minimum quantity, half spread, skew, minimum edge, delta band; a rule of a tier comes before a rule for every client), the client card of a request places its client in a tier (`ClientTierField`), saved for every trader and used by the next requests, with who changed them and when (`AutoPricingRulesEditor`) |
| **Markets** | everyone | Composite spot index per venue, option quotes per venue, data providers (listings, volatility, rates) with **Synchronize** and **Calibrate** |
| **Referential** | everyone | Listed contracts, paged by cursor (200 per page), expired contracts marked |
| **Inventory skew** | trader (request detail) | The desk position on the option of an open single-option request, read from the positions API, and the skew it suggests: one tick per 10 contracts held, at most 3, lower prices while the desk is long and higher while it is short; one click applies it to the automatic pricing (`InventorySkew`, `inventorySkewTicks.ts`); an automatic pricing rule with a maximum inventory skew (column of the rules editor, 0 by default, at most 20 ticks) applies a lean itself: the skew moves by up to that maximum against the desk dollar delta of the underlying relative to its limit, re-read every 5 s, each change a decision of the rules (decision 0039) |
| **Command palette** | trader (cockpit) | Cmd+K or Ctrl+K anywhere in the cockpit opens a palette that goes to any view the trader may open, by typing part of its name; loaded on first use (`CommandPalette`, `paletteShortcut.ts`) |

## Option chain

| Element | Use |
|---|---|
| Underlying picker | Type the first letters (`et`, `so`…): suggestions from the referential, ↑ ↓ Enter, Escape; the nearest expiry opens |
| Favourites | The star of the header pins the chain in the **Favourites** bar with its live spot; ⌘/Ctrl + 1…9 switches; at most 12, kept per trader by the gateway (`/bff/favourite-chains`) and cached in the browser |
| Expiry strip | Trading expiries with `D-n` or **Today**; expired expiries grouped in the **Expired** menu |
| Chain header | Composite spot (click it for the spot index of every venue), freshness, quoted options, market forward, model volatility, parameters version |
| Smile | IV bid, mid, ask and mark of the market per strike (puts below the forward, calls above) and the model volatility; the forward dotted |
| Parameters | The **Parameters** button of the chain header opens what the chain is valued with (volatility, carry and their sources, rate, dividend, forward), the form to force volatility or carry with their revisions, and the desk marks (ATM and skew shifts, **Back to the market**) with their history; trader only |
| Grid | Calls, strike, puts: IV bid · bid size · bid · ask · ask size · IV ask · theoretical · signal · ticks · delta · RFS. The theoretical value is framed when it leaves the market; in-the-money and at-the-money rows tinted; cells flash when the bid, ask or theoretical value changes; **Columns** chooses the groups shown (**Desk fair and volatility** for traders only); widths kept per trader |
| Inspector | Market and Greeks tabs for the call and the put of a strike: theoretical, bid, ask, theoretical − mid, implied volatilities, venue mark volatility, Δ Γ ν Θ ρ; position in the market (gauge bid → ask with the theoretical value, gap in ticks and in volatility points); crossed market line with both venues and the net after fees; **Request a price** Call / Put |
| Price request ticket | Option or strategy (call spread, put spread, straddle, strangle, butterfly, calendar), quantity presets, streaming executable bid and ask that flash when they move, screen, size adjustment, quote version and validity; **Buy** at the ask, **Sell** at the bid |
| Best opportunities | Options ranked from the closest to the farthest from their signal |
| Cross-venue arbitrages | Crosses profitable after both taker fees: option, net gain, buy venue and price, sell venue and price, size |
| Status bar | Stream state, sequence, valuation age, parameters version, venue coverage (opens Markets), model |

## Requests for stream (trader)

The blotter lists every request: client, option or legs, quantity, status, bid and ask sent, theoretical value, pricing mode. A filter shows all or open requests. Selecting a row opens its detail: prices, screen and size adjustment, steppers to widen or tighten the spread and move the skew in ticks, pull and resume, back to automatic, manual bid and ask, rejection with a reason, the volatility shift stepper (the pending target is kept until the server confirms it, so quick clicks add up), what each leg was priced with (theoretical value, model volatility, vega, forward, spot, parameters version and sources), and the decision history (latest six, the whole history on demand). **Halt quoting…** pulls every price of the desk with a reason until **Resume quoting**.

The cockpit shows a trader a risk strip above every view (`RiskStrip`, refreshed every 3 s): whether the desk quotes or is halted, the proposed delta hedge of each underlying (sell or buy its net dollar delta in units at the composite spot, nothing below 100 USD, `deltaHedgeOf`; a proposal, nothing is sent to a venue), the net dollar delta of each underlying against its limit (the closest to its limit first) and the net vega against its limit, each with a meter that turns amber from 80 % and red at the limit (`limitUsage.ts`), and the halt switch: **Halt quoting…** with a reason, **Resume quoting** once halted (`HaltQuoting`, shared with the blotter); the limits come from the desk grain (`Quoting:MaximumNetDollarDeltaPerUnderlying`, `Quoting:MaximumNetVegaPerVolatilityPoint`). The detail of a request shows, for each side the client may take, the dollar delta and vega the trade would add to the desk and what the desk would then hold, amber close to a limit and red beyond it (`RequestExposure`, `exposureAfterTrade.ts`; the request view carries the desk greeks if the client buys, `DeskDollarDeltaIfClientBuys`, `DeskVegaIfClientBuys`, desk only).

## Language, themes and formats

FR and EN in the top bar; every string goes through `web/src/i18n/messages.ts` (each key carries its French and English text, so a missing translation breaks `tsc`) and every number and date through `useDeskFormatters`. Themes: **Terminal** (Binance-like palette), **Night**, **Day** and **System**, remembered per browser. Every text colour of every theme reaches the WCAG AA contrast of 4.5:1 on every surface and row tint it is drawn on.

## Wire contract

```mermaid
sequenceDiagram
    participant D as Desk
    participant H as OptionChainHub
    D->>H: StreamTheoreticalValues(underlying, expiry)
    H-->>D: Snapshot (sequence n, measure names, composition, all values)
    loop each revaluation that changes what this trader sees
        H-->>D: Delta (sequence n+1, base n, changed option indices, changed values)
    end
    H-->>D: periodic Snapshot refresh
    Note over D: a delta whose base is not the last sequence received triggers a resubscription
```

- The snapshot carries the names of the measures (`TraderBoardMeasures`: theoretical value, greeks, bid, ask, sizes, implied volatilities, tick size, model volatility, venues), so adding a measure never breaks the desk.
- Deltas are computed per trader against what that trader was last sent, with display-precision tolerance.
- `web/src/wire/deskWire.generated.ts` is generated from the gateway hubs and messages (`UPDATE_DESK_WIRE=1 dotnet test tests/Gateway.Tests -- --filter-class "*DeskWireTypesTests"`); the test fails when the file is stale and checks the names against what the MessagePack protocol really sends. Desk types only narrow wire strings; hub calls go through typed helpers, so a renamed method, argument or field breaks `tsc`.
- Enums travel as strings (`"Snapshot"`, `"Delta"`); amounts of requests for stream travel as invariant strings to stay exact.
- One SignalR connection per hub is shared by every chain, favourite spot and venue health stream; it stops on `pagehide`.

## Security in the browser

| Measure | Where |
|---|---|
| Tokens never reach the browser | Gateway BFF, `__Host-` cookie, `SameSite=Strict` |
| Anti-forgery header on `/api`, `/bff/favourite-chains`, `/bff/web-vitals`, `/bff/logout` | `X-CSRF: 1` |
| A call without a session answers 401, the desk returns to sign-in | `AnswerDeskCallsInsteadOfSigningIn`, `deskQueryClient` |
| Content Security Policy (`default-src 'self'`, `script-src 'self'`, `object-src 'none'`, `base-uri 'self'`, `form-action 'self'`, `frame-ancestors 'none'`), `X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy: no-referrer`, `Cross-Origin-Opener-Policy`, `Cross-Origin-Resource-Policy`, `Permissions-Policy` | `web/nginx.conf`, repeated in every location; checked by Dagger `web-security-headers` |

## Quality gates of the desk

| Gate | Tool | Threshold |
|---|---|---|
| Lint | Biome, warnings are errors, unused imports and variables refused | zero finding |
| Types | `tsc --noEmit`, `noUnusedLocals`, `noUnusedParameters` | zero error |
| Dead code | knip (files, exports, dependencies; CSS imports followed) | zero finding |
| Unit, component and integration tests | Vitest, Testing Library, the whole desk against simulated hubs | all pass |
| Accessibility without layout | axe-core in jsdom on every view | no violation |
| Theme contrast | `themeContrast.test.ts` computes WCAG ratios from the CSS tokens, including stacked row and cell tints | 4.5:1 |
| Clock | `clockReads.test.ts`: time read only through `useDeskClock()` | no direct read |
| Mutation | Stryker JS, incremental | break at 80 (90.1 on 2026-12-03) |
| Bundle | `bundle-budget.json` | startup JavaScript ≤ 240 KB gzip, largest lazy chunk ≤ 360 KB gzip |
| End to end | Playwright in Chromium and WebKit against a deployed desk | all pass |
| Accessibility with layout | `@axe-core/playwright`, WCAG 2.1 AA, every view in the three themes and both browsers | no serious or critical violation |
| Content Security Policy | Playwright records `securitypolicyviolation` events | none |
| Rendering budget | Chrome DevTools `TaskDuration` over 10 s of a streaming chain | < 2 s |
| Web vitals | `web-vitals` sends LCP, INP, CLS, FCP and TTFB to `/bff/web-vitals`, recorded as the OpenTelemetry histogram `desk.web_vitals` | observed in Grafana |

The main thread spends about 6 % of its time on the desk code and React and 0.1 % on SignalR decoding during a streaming chain: no web worker is needed ([benchmarks](benchmarks.md)).
