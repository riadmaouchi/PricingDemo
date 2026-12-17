# Plan: a client site and a trader cockpit (2026-12-17)

## Why

The desk is one React application (`web`) for two audiences. A `client` requests streams, watches them, hits and cancels. A `trader` prices, pulls, rejects, halts, forces parameters, sets marks and reads positions, exposure and the P&L explain. Today the split lives inside one bundle:

- `TopBar` filters views by role (`traderOnlyViews`), and components check `canMakePrices` and `canRequestPrices`. A client downloads the whole cockpit: blotter, positions, parameters and marks panels, what-if, MCP-related screens.
- The gateway masks what clients must not see: `WithoutDeskPricing` on the board, `ToDeskMessage` for the blotter, `[Authorize(Policy = DeskRoles.TraderPolicy)]` per hub method. One forgotten mask exposes the desk fair or the decisions of the desk. This already happened once (audit 2026-12-03, C3), and again with the desk fair column offered to clients (#19, I19).
- Both audiences share one screen grammar, a dense grid built for traders. A client does not need forty columns to ask for a price.

## Target

| | Client site | Trader cockpit |
|---|---|---|
| Host | `client.<publicHost>` | `desk.<publicHost>` |
| Users | Keycloak role `client` | Keycloak role `trader` |
| Purpose | Find an option or a strategy, request a stream, watch it, hit, cancel; its own trades and their history | Price, risk and control the desk: chains, blotter, positions, exposure and limits, parameters and marks, what-if, markets, referential, halt |
| Screens | Product picker (underlying, expiry, strike ladder), request ticket, live streams, own trades | Multi-panel layout: chain grid, blotter always visible, risk header (exposure, halt, alerts), parameters and marks view, positions with explain and what-if |
| Data | Executable prices, screen market, its own requests and trades; never desk fair, marks, greeks of the desk, decisions or authors | Everything, as today |
| Startup bundle | Target ≤ 120 KB gzip | ≤ 243 KB gzip (today's budget) |

Both stay in one repository and share one design system, one wire generator and one gateway image.

### Front end

npm workspaces under `web/`:

```
web/packages/desk-kit     wire types, hub helpers (sharedHubConnection, typed invoke/stream), formatters, clock,
                          i18n machinery, themes and tokens, shadcn components, trusted types
web/apps/client           client site
web/apps/cockpit          trader cockpit (today's application, minus client-only code)
```

- Two Vite builds, two chiseled nginx images (`web-client`, `web-cockpit`), each with its own CSP and security headers (`webSecurityHeaders` runs on both).
- Messages are split per app (`client` and `cockpit` trees). Each key still carries `{ fr, en }`, so a missing translation still breaks `tsc`.
- Each workspace gets its own bundle budget, Vitest projects, Stryker JS configuration and incremental baseline, knip and Biome. Playwright splits into `e2e/client` and `e2e/cockpit`, both still in Chromium and WebKit.

### Gateway

One image, two deployments, chosen by `Gateway:Audience` (`Client` or `Cockpit`). Each deployment is stateless and runs several active replicas, as today.

- The `Client` audience maps only the client hub (`/hubs/client-quotes`: `RequestStream`, `RequestStrategy`, `WatchStream`, `Accept`, `Cancel`), the read-only option chain stream without desk measures, and the client's own trades. Nothing trader-only exists on that host, so a forgotten `[Authorize]` cannot leak desk data.
- The `Cockpit` audience maps today's hubs, routes and the MCP endpoint.
- Two Keycloak clients (`pricing-client-site`, `pricing-cockpit`), each with its own redirect URIs and its own `__Host-` cookie. The cockpit client requires the `trader` role at sign-in. They are reconciled by `deploy/keycloak/reconcile-desk-roles.sh`.
- The wire is generated per audience (`clientWire.generated.ts`, `cockpitWire.generated.ts`). A test fails if the client wire names a desk-only type or field (desk fair, marks, decisions, trace).
- New endpoint for a client's own trades: `GET /v1/requests/mine` on RequestHistory, filtered by the `sub` of the token (scope `request-history.read-own`).

### Pricing sheets: the trader works in rows, the way a spreadsheet works

Traders price in sheets. They type a row, read its values, copy it, change a strike, and group rows into a package. The cockpit offers the same gesture in its grids instead of fixed views.

- **Add a row by typing.** The last row of a sheet is always empty, as in a spreadsheet: typing an underlying, an expiry, a strike, a right, a quantity and a side creates the row. Enter or Tab moves through the inputs with completion from the referential (listed expiries and strikes first). The row is valued at once and stays live.
- **Inputs and outputs per row.** Inputs are editable cells: terms, quantity and side, plus optional personal overrides (volatility, spot move, days ahead, as in the what-if). Outputs stream from the engine: theoretical value, desk fair, greeks, screen bid and ask with their venues, edge, model volatility and its source. A cell the trader overrode is marked and can be reset to the market.
- **Rows make packages.** Selecting rows groups them into a strategy with ratios and a total line (premium, greeks, edge). A package can be sent as a manual price to an open request, or kept as a pricing to come back to.
- **Spreadsheet keyboard.** Arrows, Enter, Tab and Escape behave as in a spreadsheet; insert, duplicate (and duplicate with the next strike or expiry), delete and move rows; undo the last edits; sort and filter by column; copy rows as text to paste anywhere.
- **Same widget everywhere.** The sheet is one grid component, reused by the blotter (the trader adds a row to price an option no client asked for yet, next to the requests) and by the positions (a hedge or a planned trade added beside the real positions, its risk added to the totals and marked as planned).
- **Kept per trader.** Sheets are saved by the gateway per trader (`sub`) in the `desk-state` store, as favourite chains are, so they follow the trader across machines. They are personal: nothing in a sheet changes client prices, desk parameters or marks until the trader sends a price or saves marks explicitly.
- **Engine.** Listed options are valued from their chain grain (already streamed). A strike or an expiry that is not listed is valued on the volatility surface (#32, decision 0016 extended to valuation, flagged as unlisted). A new cockpit hub method streams the values of the rows of one sheet, conflated like the board, with only the changed cells sent.
- **Grid technology.** AG Grid Community (in use) supports cell editing, row transactions and keyboard navigation. Range selection, the fill handle and pasting a block from a spreadsheet are Enterprise features, so they need a licence or another grid. That is a decision, not a prerequisite: the sheet works without them.

### Platform

- Chart: `web-client` and `web-cockpit` deployments, one `HTTPRoute` per host, two gateway deployments. Network policies are extended (only the gateway of an audience reaches its own web).
- Every new component has an `enabled` switch and resources from values, and helm-unittest cases cover both.
- Aspire: two Vite dev servers and two gateway resources. The workstation footprint grows by two small nginx pods and one gateway pod: measure it with `platform:footprint` before and after.
- Previous host: `pricing.<publicHost>` redirects to the site of the signed-in role. A user with both roles chooses.

## Phases

| # | Phase | Content | Proof | Effort |
|---|---|---|---|---|
| 0 | Decisions | ADR 0030: hosts, two Keycloak clients, gateway audiences, what a client sees (theoretical value? screen market? greeks?), the client's own trades | ADR accepted | 0.5 d |
| 1 | Split without changing screens | `desk-kit` extracted; `cockpit` = today's app; `client` = today's client views only; two images, two routes; Dagger, CI planner and Stryker per workspace | Every current e2e test green on its app; client bundle measured; budgets recorded | 3 d |
| 2 | Gateway audiences | `Gateway:Audience`, client hub, per-audience wire, two Keycloak clients, cookies per host, `requests/mine` | Gateway tests per audience (a trader-only call on the client host is a 404, not a 403); wire leak test; two-pod integration test per audience | 3 d |
| 3 | Client site | Product picker and strike ladder, request ticket for options and strategies, live streams, own trades, empty and error states, accessibility (axe), visual references | e2e client journeys in both browsers; bundle ≤ 120 KB; mutation ≥ 80 | 4 d |
| 4 | Trader cockpit | Panel layout kept per trader, risk header (exposure, limits, halt), parameters and marks view with back to the market (#19), alerts from the desk metrics, keyboard shortcuts, several chains side by side | e2e cockpit journeys; render budget unchanged; load test at 50 traders unchanged | 5 d |
| 4b | Pricing sheets | Sheet grid with the typed last row, inputs and overrides, live outputs, packages and totals, spreadsheet keyboard, undo; saved per trader by the gateway; hub method streaming the rows of a sheet; reused in the blotter and positions; unlisted strikes and expiries once #32 values them | Grid unit tests (keyboard, transactions, overrides), conflation benchmark of the sheet stream, e2e: type a row, change a strike, group a package, reload on another browser | 5 d |
| 5 | Cutover | Old host redirects; role filtering removed from both apps (`traderOnlyViews`, `canMakePrices` in shared screens); `desk.md` split into `client-site.md` and `cockpit.md`; `running.md` URLs; pitfalls | `platform:verify`, smoke test on both hosts, live e2e on the workstation | 1 d |

Phase 1 changes no behaviour and can merge on its own. Phase 2 removes the leak class. Phases 3 and 4 can run in parallel once phase 2 has merged.

## Progress

- Phase 1, step 1 (17 December 2026): one package, two Vite pages, `index.html` (cockpit, `src/App.tsx`) and `client.html` (client site, `src/client/ClientApp.tsx`), on one shell (`src/shell/DeskShell.tsx`).
  - The quote request hub is split into client requests and desk requests (`clientQuoteRequests.ts`, `deskQuoteRequests.ts`), and the chain board receives its pricing parameters panel from the cockpit only.
  - `bundle:client-leaks` fails the `desk` group if any chunk the client page can reach, static or lazy, names a desk-only hub method or route.
  - The startup budget is kept per page (client 230 KB, cockpit 243 KB).
  - The client page is served at `/client.html` until step 2 gives it its host. Messages are still shared.

- Phase 1, step 2a: the gateway serves the cockpit or the client site (`Gateway:Audience`); the client hubs hold no desk method.
- Phase 1, step 2b: the client host is routed to the client gateway (`services.gatewayClient`, off until an environment turns it on), with its own Keycloak client and secret. One `web` image serves the page of each host (decision 0030, revision).

- Phase 1, step 3 (first part): messages are split per page. The desk view texts (`parameters`, `parametersView`, `blotter`, `positions`) live in `cockpitMessages.ts`, added by the cockpit entry only. The client startup budget goes from 230 to 227 KB. The npm workspaces remain to do.

## Risks

- **Two sessions for a user holding both roles.** One sign-in per host, accepted; Keycloak SSO makes the second one silent.
- **CI time.** Two desk builds and two e2e suites. Keep one `desk` group running both apps in parallel containers, with a stage budget per app.
- **Workstation memory.** One more gateway pod (about 180 MB under load) and two nginx pods. Measure before turning it on in `workstation`; the light profile may keep one gateway serving both audiences, routed by host.
- **Mutation baselines.** The incremental desk baseline is keyed per workspace; the first run of each app mutates it fully.

## Decisions

Taken in [decision 0030](decisions/0030-client-site-and-trader-cockpit.md) on 17 December 2026:

1. A client sees the screen market of the venues and our executable price inside its own request only; never our theoretical value, greeks, smile, desk fair, marks, trace or decisions.
2. Subdomains `client.` and `desk.`, each with its own cookie, CSP, Keycloak client and image.
3. One gateway image with two compositions (`Gateway:Audience`), deployed separately; one shared deployment on the workstation.
4. The client sees its own trades and its net position per option derived from them.
5. AG Grid Enterprise for the cockpit (licence to buy before phase 4b), Community for the client site.
6. At most 20 sheets of 500 rows per trader; only rows in the viewport streamed, conflated every 250 ms; hub messages decoded in a Web Worker.
