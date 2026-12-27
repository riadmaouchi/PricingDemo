# Plan: execution algorithms, backtests, the actions a response allows and a desktop cockpit (22 December 2026)

Four additions asked by the maintainer: execution algorithms (TWAP, VWAP and their family) where the platform executes over time, backtests of what the desk decides automatically, the part of HATEOAS that pays off for an application whose only consumers are its own desk and its agent, and a desktop application for the cockpit.

## 1. Where execution algorithms belong

The platform quotes requests for stream: a client hits one executable price for one quantity, and nothing is worked over time. Two places do execute a quantity that can move the market:

- **The desk hedge** (decision 0042): the risk strip proposes the delta hedge of an underlying and sends it in one click, filled at once by `IHedgeVenue` (today `SimulatedHedgeVenue`, at the composite spot). Fifty bitcoins in one order is the trade a desk never does on a real venue.
- **A large client order**: a client who wants several hundred contracts of one option or strategy is better served by the desk working the quantity over the day than by one price for the whole size.

References: the algorithm suites of the dealer and crypto venues (Deribit and OKX algorithmic orders, Bloomberg EMSX, Talos), and the usual benchmarks of transaction cost analysis (arrival price, TWAP and VWAP of the period).

| # | Item | What it does | Acceptance | Effort |
|---|---|---|---|---|
| A1 | **Hedge by algorithm** | The trader sends the proposed hedge as a parent order: TWAP (equal slices over a duration), VWAP (slices following the traded volume of the venue) or POV (a share of the observed volume), with a limit price and a deadline. The risk strip shows the progress, the average price against the benchmark of the period, and pause, resume and cancel. Each child order goes through `IHedgeVenue`; each fill is booked into the desk exposure as today. | Pure slicing schedules tested with a fake clock (equal slices, volume curve, participation cap, limit price never crossed, remaining quantity after a cancel); a grain test that a parent order survives a silo failure and resumes its schedule; an end-to-end test sending a TWAP hedge on the simulated venue | 4 d |
| A2 | **Client parent orders** | A client asks for a quantity over a duration instead of one price; the desk works it as successive requests for stream within the client's limit, and the client follows the average price and the quantity done; the trader sees the parent order in the inbox and may pause or stop it. | Lifecycle (working, paused, done, stopped, expired) tested in `Quoting.Entities`; booking of each child trade exactly once; the client never sees desk information (desk audience) | 5 d |
| A3 | **Passive and hidden slices** | Limit child orders resting at the touch, and iceberg orders showing part of their size, for the hedge venue. | Simulated venue fills a resting order only when the market trades through it; tests of the shown and hidden quantities | 3 d |

Design to keep:

- A parent order is one Orleans grain (`HedgeOrderGrain`, later `ClientOrderGrain`): one activation in the cluster, durable state in `desk-state`, a reminder for its next slice, every replica of the silo active. The schedule is a pure function of time, quantity and market (`SlicingSchedule`, in `Quoting.Entities`), read through the injected `TimeProvider`, so tests run a day in milliseconds.
- Volume comes from the venues the feeders already read: the traded volume per venue and underlying is published with the spot when the venue sends it; VWAP without volume falls back to TWAP and says so.
- A structuring choice (decision to add): where parent orders live (Quoting, beside the desk grain) and what a real venue adapter must offer.

## 2. Backtests

The desk decides automatically more and more: automatic spread and skew per client tier and size, inventory skew (decision 0039), the trade signal, last look, and soon the hedge by algorithm. Each is tuned today by judgment. A backtest replays recorded market days through the same code and says what a setting would have earned, cost or risked, before a trader turns it on.

It needs the market history (libraries plan, L3): spot ticks, option quotes and the requests clients sent, kept with their venue timestamps.

| # | Item | What it does | Acceptance | Effort |
|---|---|---|---|---|
| B1 | **Replay engine** (chain valuation built, `OptionChainReplay`, [decision 0057](decisions/0057-a-recorded-day-is-replayed-through-the-pricing-entities.md); client requests replayed one by one, `QuoteBacktest`; the recorded quotes of a chain are read over gRPC, `StreamOptionChainQuotes`, and a recorded chain valued again from them, `IRecordedChainReplay`, [decision 0064](decisions/0064-a-backtest-replays-the-chain-in-its-own-process.md); both joined on recorded requests by `CompareQuotingRules`) | Replays a recorded day into the real pricing and quoting code: the chain grains revalue on the recorded quotes, recorded client requests arrive at their times, the market clock is a replay `TimeProvider` (the grains already read `MarketClock`), so a day runs in minutes and twice to the same result | The same day replayed twice gives identical quotes, trades and P&L; no wall clock read (banned symbols); runs in Dagger on a recorded day kept as a fixture | 5 d |
| B2 | **Quoting rule backtests** (built with the pricing rules, client tiers, size and delta rules, inventory lean and risk limits of the desk, for single options and packages, partial fills and open requests per client included, `QuoteBacktest`; the traded requests of a recorded day compared under up to four sets of rules, `CompareQuotingRules`; its deployment and the cockpit view next) | Replays a day under several settings of the automatic pricing rules (half spread, skew, client tiers, size buckets, inventory skew, last-look tolerance) and compares hit ratio, desk P&L marked at the desk fair, mark-out at 1 s, 10 s and 60 s (decision 0038), and peak exposure against the limits | Report per setting with the same figures as the live desk; a setting change proposed from a backtest carries the report link; tests on a synthetic day with known outcomes | 4 d |
| B3 | **Hedge algorithm backtests** (built on recorded spot and volume, `HedgeBacktest`, tool `backtest_hedge`; a VWAP follows the volume of the five days before, live and replayed) | Runs TWAP, VWAP and POV hedges (A1) on recorded spot and volume, reporting slippage against arrival price and against the TWAP or VWAP of the period, and the residual delta over time | Benchmarks computed by the same code as live execution reports; tests on a synthetic market where the expected slippage is known | 3 d |
| B4 | **Backtests in the cockpit** (hedge comparisons built as a service of their own, `Quoting.Backtester`, [decision 0059](decisions/0059-backtests-run-in-a-service-of-their-own.md); hedge settings and pricing rules (the rules in force against other half spreads, on the traded requests of a period) are compared below the parameters, over a period at once or over up to 14 finished days studied in the background, [decision 0065](decisions/0065-several-days-of-pricing-rules-are-studied-in-the-background.md); the load test of live quoting during a backtest remains) | A trader picks days, a rule or algorithm and settings to compare; the run happens in the background on a replay silo, never on the live cluster, and the report opens beside the parameters | Runs isolated from live quoting (separate silo, no message reaches the live topics); load test shows no change of live latency during a backtest | 3 d |

The trader agent's evaluation (trader agent plan, phase 4) replays the same days through B1.

## 3. HATEOAS for this platform

Full hypermedia (links to every related resource and action in HAL or Siren) helps consumers that discover an API they were not written for. Ours were: the desk reads typed wire messages generated from the gateway, the agent reads the MCP tools, and live data travels over SignalR, where hypermedia does not apply. Links would add weight and code with nobody following them.

What does pay off is the server stating **which actions the reader may take now**. Today the desk recomputes, from the role, the status of a request, the halt of the desk and the limits, whether a button is enabled; the gateway and the grains decide again. Two copies of one rule drift.

| # | Item | What it does | Acceptance | Effort |
|---|---|---|---|---|
| H1 | **Allowed actions in the messages** | A request for stream carries the actions its reader may take (`Hit`, `Cancel`, `AskAgain` for a client; `Price`, `Pull`, `Resume`, `Reject`, `ShiftVolatility` for a trader), computed by the grain and the gateway from the role, the status, the halt and the limits; pricing parameters and desk marks carry `Force`, `Release`, `Mark`, `BackToTheMarket` likewise. The desk enables a control only when its action is listed; the MCP tools list the same actions. | One rule per action on the server, tested; the desk holds no copy of them (a test over the components reads every disabled state from the message); a refused action still answers its reason code | 3 d |

## 4. A desktop cockpit

Traders work on several screens all day: panels torn off onto other monitors, a blotter always on top, alerts that reach them when the browser is behind another window, keys that work from anywhere, and the other applications of the desk talking to the cockpit (FDC3). A browser tab gives none of that reliably. The client site stays a web site.

**Technology: Tauri 2, wrapping the cockpit we already have.** The shell is a small Rust process with the system web view; the cockpit is `web/apps/cockpit` unchanged (decision 0050 made it a workspace of its own), loaded from the desk host, so it keeps its session (the gateway cookie, tokens never in the browser), its CSP and Trusted Types, and every delivery updates the desktop at once. The shell adds only what a page cannot do, behind a narrow command list: windows per panel, always-on-top, native notifications, global shortcuts, the system tray, launch at login, auto-update of the shell itself (signed), and an FDC3 desktop agent bridge.

Weighed against:

- **Electron**: Chromium on every system, so it behaves exactly as our Chromium end-to-end tests prove, but a 150 MB download and a Chromium and Node runtime per window, and a larger attack surface (Node in the main process). Kept as the fallback if WebKit (below) cannot be made to run the cockpit.
- **.NET (Avalonia, MAUI) or Flutter**: native widgets, but the cockpit would be written a second time, and every desk feature twice.

The risk of Tauri is its web view: WebView2 (Chromium) on Windows, WKWebView (WebKit) on macOS and WebKitGTK on Linux. WebKit is already one of our two end-to-end browsers, and its shared worker failed on 22 December (#474): the desktop runs the same end-to-end suite in each web view before it ships.

| # | Item | What it does | Acceptance | Effort |
|---|---|---|---|---|
| D1 | **Desktop shell** | Tauri 2 app (`desktop/`, Rust shell) opening the cockpit of a configured desk host in its own window, the sign-in through the system browser and back to the app, notifications of the desk alerts, single instance, signed installers for Windows, macOS and Linux built in Dagger, shell auto-update from the release. | Playwright end-to-end suite of the cockpit run inside the WebView2 and WKWebView of the shell; the CSP and the gateway refuse any command the shell does not list; a decision records the choice | 5 d |
| D2 | **Panels on several screens** | Any view or widget opens in a window of its own (the workspaces of decision 0037 become arrangeable across monitors), windows remembered per trader and screen layout, always-on-top for the inbox; the windows share one hub connection through the shell. | Windows restored after a restart on the same screens; one connection per hub whatever the number of windows (counted end to end) | 4 d |
| D3 | **Desk interop (FDC3)** | The cockpit joins the FDC3 desktop agent of the desk: it broadcasts the instrument on screen and opens a chain or a request from an intent another application raises (an order management or a chat tool). | Conformance tests of the FDC3 contexts we use (instrument, order); a chain opened from an intent in an end-to-end test | 3 d |

## 5. Order

1. **A1**, the hedge by algorithm: it makes the existing hedge realistic and builds the parent order and slicing schedule that A2 and A3 reuse.
2. **H1**, the allowed actions: it removes the duplicated rules before A2 adds new actions.
3. **B1** and **B2** once the market history is kept (libraries plan, L3), on recorded days kept as Parquet fixtures (L3b, decision 0054); **B3** after A1; **B4** last.
4. **A2**, then **A3**.
5. **D1**, **D2**, **D3** whenever traders ask for the desktop; D1 first, since D2 and D3 live in its shell.
