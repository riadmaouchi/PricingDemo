# UI overhaul plan: two products at the level of the best platforms (19 December 2026)

The [UI redesign plan](ui-redesign-plan-2026-12-17.md) split the desk into a trader cockpit and a client app and gave each its features; the [gap plan](ui-gap-plan-2026-12-17.md) listed what RFQ platforms do that we did not. Most of both is delivered. What is left is not a missing feature: it is the distance between screens that work and screens a trader or a client would choose over the platforms they already use. This plan starts from what the two applications look like today on the running platform, names what the best platforms do better, and orders the work.

## 1. What the screens show today

Read on the workstation platform (commit a6560d9, 1600 × 900 and a 390 px phone, French, 19 December 2026).

### Trader cockpit

| Screen | What is wrong |
|---|---|
| Top bar | Eight views in one segmented control, underlying picker, stream state, two language buttons, theme select and account: it overflows at 1600 px (the account is cut off) and gives every view the same weight |
| Request inbox | Clients are raw identifiers (`ef7d2480-1e00…`); a trader's free-text reason is shown raw next to the status, with no preset reasons to pick from; settled requests fill the list while it is the home of open ones; the keyboard help is a sentence in the header; the desk exposure is unstyled text; the detail panel is clipped on the right |
| Option chain | The grid starts 520 px down, under five stacked bands (risk strip, favourites, a stray "Panel beside the chain" label, tickers, toolbar) and the smile; the smile scale is crushed by one wing quote (300 %), its legend shows empty dashes; prices are truncated ("12 949,6…"); the inspector is clipped |
| Workspaces | The grid uses 700 px of a 1600 px screen; each widget carries nine arrow buttons; widgets clip their content (the request help wraps one word per line); favourites and expiries land at the bottom of the page |
| Status | "Offline" in the stream badge next to live data elsewhere; two status bands at the bottom |

### Client app

| Screen | What is wrong |
|---|---|
| Navigation | The selected section is white on a pale tint: unreadable in the day theme |
| Trade | Opens on the expiry of the day, where no venue quotes any more: ten rows of dashes as a first impression; the two strikes at the money are nearly invisible (contrast); no price of the underlying, no chart, nothing says what to do |
| Header | Four theme buttons and two language buttons permanently in the header; on a phone it wraps over three rows before any content |
| Activity | Two bare tables; an empty portfolio is one grey sentence; a cancelled request shows no reason and no way to ask again |
| Phone | The chain is a five-column table squeezed to 390 px with wrapped headers; no bottom navigation, no sheet for the ticket |

Three of these are defects, not taste (unreadable selected section, invisible at-the-money strikes, overflowing cockpit bar): they are fixed first (wave 0).

## 2. References, and what each one does better

| Platform | Side | What we take |
|---|---|---|
| Bloomberg Terminal, Launchpad | Dealer | Density without clutter: one type scale, aligned numerics, colour only for state; every action has a key; panels linked by a colour group (the security chosen in one drives the others) |
| Tradeweb and Bloomberg RFQe, 360T | Dealer RFQ | The request is a row that ages visibly; price, pass and reference market are one hand movement apart; a countdown the eye reads without reading digits |
| Deribit (chain, Block RFQ maker), Paradigm | Crypto options, maker | Chain centred on the strike with the money line; mark, bid and ask with their volatilities side by side; a ticket that never hides the chain |
| Interactive Brokers OptionTrader, thinkorswim Analyze | Pro options | Risk profile of a position and a what-if on the same chart; the chain filtered by strikes around the money and by delta |
| Laevitas, Amberdata, Greeks.live | Volatility analytics | Term structure, skew by delta (25Δ risk reversal and butterfly), surface heat map: the market read in three small charts instead of one smile |
| Linear, Raycast, Superhuman | Fast tools | One command palette for everything; optimistic interface, no spinner under 200 ms; skeletons shaped like the content; shortcuts taught in place, not in a help sentence |
| tastytrade, Robinhood, OptionStrat | Retail options | An option explained in one line ("you pay 1,325 $, you profit above 48,325 $"); the payoff as the centre of the ticket; probability and breakeven before greeks |
| Revolut, Stripe, Kraken Pro, Coinbase Advanced | Client apps | A calm page with one primary action; empty states that say what to do next; the same app on a phone, with a bottom bar and sheets |
| Reactive Trader (Adaptive) | RFQ demo, both sides | Price tiles with a countdown ring and a clear executed state; motion that explains what changed |

## 3. Scope: a full overhaul that keeps what is already right

The request of 19 December 2026 is an overhaul to the best standard of the market, not a polish: every screen of both applications is redesigned on the foundation of section 5, and none keeps its present layout by default. What the applications already do as the best platforms do is kept and carried into every new screen; an item that would lose one of these is not done.

| Kept | What it means for the overhaul |
|---|---|
| Two languages, French and English, one tree with both texts per key | Every new text ships in both; numbers, dates and typed amounts follow the language (`useDeskFormatters`, `amountToWire`); nothing is worded by the server |
| Three themes (terminal, night, day) and the system choice | Every token, chart and state is designed in the three; contrast is tested per theme; the client app stays light by default |
| Workspaces per user, named, saved by the gateway | They become the canvas of both applications: the designed screens are the default workspaces, and every new panel is a widget a user can place, link and save |
| Preferences per user (columns, widths, favourites, layout), shared across tabs | New preferences use the same gateway stores and the same channel between tabs |
| Keyboard in the cockpit, accessibility at AA in both | Every action keeps a key; axe stays clean in every theme and state |
| One connection per hub shared by every tab, snapshot then deltas | New live panels subscribe through the same shared streams |
| Budgets as gates: startup JavaScript, rendering of the streaming chain, mutation score | The overhaul ships inside them; a budget moves only with a measurement |
| Roles: a client never sees desk information | New client screens read only client messages |

## 4. Principles

1. **One question per screen.** The cockpit home answers "which request needs me now"; the client home answers "what can I trade and what does it cost".
2. **Numbers first.** Tabular figures, right aligned, one precision per measure; a number never truncates: the column adapts or the unit changes (k, M).
3. **Colour is state, not decoration.** Green and red for direction, amber for attention, one accent; a state is never colour alone (icon or text with it).
4. **Nothing moves without a reason.** A price that changes flashes once, a row that arrives slides in, a countdown drains; nothing else animates. Reduced motion is respected.
5. **Keyboard in the cockpit, thumb in the client app.** Every cockpit action has a key shown on its control; every client action is reachable with one hand on a phone.
6. **Fast is a feature.** A view answers in under 100 ms from input to paint; the budgets of the bundle and of rendering stay gates.
7. **Explained for the client, never for the trader.** The client app says what a number means; the cockpit never spends a line on it.

## 5. Foundation shared by both applications

| # | Work | Proof | Effort |
|---|---|---|---|
| F1 (done: colours in three levels, a primitive palette that the semantic tokens of each theme name and components read, the three themes resolving to the same colours as before, one numeric font, every text token tested at 4.5:1 on the surfaces that carry text (#467); started: one type scale of eight steps, 11 to 28 px, replaces the 25 font sizes found; `typeScale.test.ts` refuses a size off the scale; colours are literals only in the theme token blocks, `themeTokens.test.ts` refuses one in a rule or a component; every padding, margin, gap and offset sits on a 4 px grid, 1 and 2 px hairlines aside, `spacingGrid.test.ts` refuses one off it (#434); radii and elevation are tokens of each theme (`--radius-*`, `--shadow-glow`) and a disabled control reads `--text-disabled`, solved for contrast in each theme (#437); a global reset outside the cascade layers no longer overrides the colour of buttons (`cascadeLayers.test.ts`, #456)) | **Design tokens in three levels** (primitive, semantic, component): surfaces, text, state, spacing on a 4 px grid, radii, elevation; one type scale (12, 13, 14, 16, 20, 28) and one numeric font with tabular figures; the three themes derived from the same semantic names | `themeContrast.test.ts` extended to every semantic pair, selected and disabled states included; no colour literal left in component CSS (lint rule) | 3 d |
| F2 (done: the kit lives in Storybook, decision 0047, `mise run desk:stories`: every button variant and size, badges, the segmented control, inputs and the states of a view in the three themes; axe checks every story in every theme (`kitStories.test.tsx`); each story has a visual reference taken on Linux in the desk group (`web/stories-visual`), a missing one is written and exported as `story-references`, a changed one exported as `story-differences` (#431)) | **Component kit reviewed**: button, segmented control, tabs, badge, table, tile, sheet, toast, empty state, skeleton, countdown ring; each with its states (hover, focus, pressed, disabled, loading) in a gallery page served in development | Gallery page with visual references per theme; axe clean | 4 d |
| F3 (done: one name per option and chain, `optionNames.ts`; compact amounts in the risk strip, relative times in the activity of a client, `compactAmount`, `percent`, `relativeTime` and `relativeTimeOf`) | **Number and time formatting**: compact amounts, signed changes, relative times ("12 s ago"), option names in one form ("BTC 25 Dec 47,000 C") everywhere | One formatter per measure in `useDeskFormatters`, tested in both languages; no truncated figure in the visual references | 2 d |
| F4 (done: every animation and transition is declared under `prefers-reduced-motion: no-preference`, checked over every sheet by `reducedMotion.test.ts`; pull, resume, the volatility stepper and skew show their target at once and go back when refused, quick clicks add up (`usePendingTarget`, #426); the keys of the inbox (X, arrows) do the same (`KeyCommand`, #432)) | **Motion and feedback**: price flash, arrival, countdown, executed state; optimistic updates on trader actions with rollback | Unit tests of the states; `prefers-reduced-motion` honoured (test) | 2 d |
| F5 (done: pass reasons are codes worded in the reader's language on the ticket, the client activity, the inbox, the client export and the trader's decision history (#433); the client glossary is `Glossary.tsx`) | **Texts**: refusal codes are already worded by the desk in both languages; the reason a trader gives when passing becomes a choice among preset reasons (worded in the language of whoever reads it) with an optional free note; a glossary of the client vocabulary | Preset reasons travel as codes (wire types); tests in both languages | 2 d |
| F6 (done: `EmptyState` with an error tone and `LoadingState` in `components/kit`, used by the activity of a client, the desk positions, the parameters view, the markets view, the pricing sheets (read and save failures) and the reference data (with "Try again"): what is missing, why, and the next action) | **Empty, loading and error states** designed for every view: what is missing, why, what to do | One test per view and state | 2 d |

## 6. Trader cockpit

Target layout: a slim left rail for the views (icons with labels on hover, the request count on its icon), a top line reduced to the underlying, the risk strip and the halt, and a work area of linked panels.

```
┌ rail ┬ BTC ▾ · Δ −33.8k $ ▓▓░░ · vega 10 $/pt ▓░░░ · feeds 6/7 ·            [ Halt ] ┐
│ ▣ 3  ├──────────────────────────┬────────────────────────────┬──────────────────────┤
│ ≡    │ Inbox: open requests     │ Workbench                  │ Market of the option │
│ ◔    │ ● Acme  BTC 25D 47k C ×5 │ fair · screen · my price   │ smile · term · skew  │
│ ▤    │   12 s ▓▓▓░  edge +2 t   │ [ −1 ] bid ask [ +1 ]      │ position after trade │
│ ⚙    │ settled today ▸          │ P price · X pull · R pass  │                      │
└──────┴──────────────────────────┴────────────────────────────┴──────────────────────┘
```

| # | Work | Reference | Proof | Effort |
|---|---|---|---|---|
| T1 (done) | **Shell**: left rail instead of the eight-view bar; language, theme and account in one menu; one status line; the stream state told once | Bloomberg, Linear | No overflow from 1280 px (e2e at 1280, 1600, 2560); visual references | 3 d |
| T2 (done: settled requests of the day wait in a collapsed section found by client, option or status (#445); the inbox shows the requests to answer and the settled ones as two sections with their counts, and each open request a bar draining with its life; the client is named by the name it signed in with, in the inbox, its card and the arrival notice; client tiers and hit ratio beside each client added) | **Inbox as a queue**: open requests only, the oldest deadline on top, a countdown bar per row, client names instead of identifiers, the client tier and hit ratio in the row; settled requests in a collapsed "today" section with search | Tradeweb RFQe, Deribit maker | Tests of the ordering and of the sections; names come from the identity provider through the gateway | 4 d |
| T3 (done: my bid and ask are handles on the price scale, dragged or moved by keys, and the exposure after the trade shows as bars against its limits (#450); the price scale of a request, screen, mine and the desk fair in ticks of the fair; the keys of the inbox shown on its buttons and in the ? sheet, and acting at once with a pending target (#432)) | **Workbench**: the three prices (desk fair, screen, mine) on one horizontal scale in ticks, my bid and ask as two handles moved by keys or drag; exposure after the trade as two bars against their limits; price, pull and pass with their keys on the buttons | Bloomberg RFQe, Reactive Trader | Component tests; e2e pricing a request with the keyboard only | 5 d |
| T4 (done: tickers in the top line, favourites as tabs, the toolbar in the grid header, figures never cut, the first row at 199 px at 1600 × 900 (#459), a tick converted from the underlying read to a hundredth of a tick (#463); started: the chain opens centred on the strike at the money, once per chain, then leaves the scroll to the trader; columns grouped in market, model and greeks, each folding to its essential column (#446); the forward line drawn between the strikes around it (#451); tickers in the top line, toolbar in the grid header and figures never cut in review (#459)) | **Chain that starts at the top**: tickers merged into the top line, favourites as tabs of the chain, toolbar in the grid header; strikes centred on the money with a money line; columns grouped (market, model, greeks) and collapsible; figures never truncated | Deribit, IB OptionTrader | First grid row above 200 px at 900 px height (e2e); rendering budget kept | 4 d |
| T5 (done: the term structure sets the desk marks beside the market and opens the chain of an expiry (#449); term structure of the at-the-money volatility with the 25Δ risk reversal and butterfly per expiry added; started: the smile is framed on the venue marks and the model, so a wide wing quote is clipped instead of flattening the curve) | **Volatility panel**: smile on a robust scale (wings clipped with a marker), term structure of the at-the-money volatility, 25Δ risk reversal and butterfly per expiry, market against desk marks; clicking an expiry opens its chain | Laevitas, Amberdata | Pure functions tested on recorded chains; the charts share the chain's selection | 5 d |
| T6 (done: the designed cockpit is the trader's first workspace, widgets resized by their edges, the keyboard arrangement in a menu, end-to-end drag, resize, reset and link (#468); started: drag and resize were there; "Starting layout" puts the active workspace back to the first layout of its audience, `resetWorkspace`; full screen from the workspace bar (`useFullScreen`); every widget follows the one chain selected, so the chain, the smile and the positions of a workspace are linked by construction; several link groups to come only if a trader asks for two chains side by side) | **Workspaces as the canvas**: the designed cockpit (inbox, workbench, market) is the default workspace a trader can rearrange or reset; a workspace uses the whole screen; widgets are moved by drag and resized by their edge (the keyboard path kept in a menu); a link group makes the chain, the smile and the positions follow the same underlying and expiry | Bloomberg Launchpad | e2e: drag, resize, link; widths from 1280 px | 4 d |
| T7 (done: ladder and scenario grid already there, expiry calendar and waterfall explain added) | **Positions as risk**: a ladder of P&L and greeks by spot move and by volatility move, the expiry calendar, the explain (delta, gamma, vega, theta, marks) as a waterfall | thinkorswim Analyze | Pure functions tested; visual references | 4 d |
| T8 (done: no help sentence left in the cockpit headers, the keys live in the ? sheet (#443); views, favourite chains, underlyings, the trading expiries of the underlying on screen, the open requests (opened in the inbox, `focusRequest`) and actions in the palette, G-letter shortcuts and the ? sheet done) | **Command palette as the main door**: every view, underlying, expiry, request and action; shortcuts shown on controls and in a `?` sheet, no help sentence in headers | Linear, Raycast | Every action reachable from the palette (test over the action registry) | 2 d |
| T9 (done: arrivals, title count, sound, browser alerts and limits earlier; about to expire, quiet mode and kept preferences added) | **Alerts**: a new request, one about to expire and a limit at 80 % announce themselves (title count, optional sound, optional browser notification); a quiet mode | Deribit, Reactive Trader | Tests of the triggers; preference saved per trader | 2 d |

## 7. Client app

Target: a page a first-time visitor understands in ten seconds, the same on a phone.

```
┌ Options      Markets  Trade  Portfolio  Activity                         ◐  FR ▾  AC ┐
│  BTC  47,004 $  ▲ 1.2 % today        [ sparkline 24 h ]        implied vol 53 %     │
│  Expiry  [ 25 Dec · 6 d ]  [ 1 Jan · 13 d ]  [ 29 Jan ]  [ more ▾ ]                  │
│  ┌ Calls ─────────────┬ Strike ┬ Puts ──────────────┐   ┌ Ticket ─────────────────┐ │
│  │ bid   ask    IV    │ 47,000 │ bid   ask    IV    │   │ Buy 1 BTC 25 Dec 47k C  │ │
│  │ ─── at the money ──┼────────┼─────────────────── │   │ you pay 1,325 $         │ │
│  └────────────────────┴────────┴────────────────────┘   │ profit above 48,325 $   │ │
│                                                         │ [ payoff chart ]        │ │
│                                                         │ [ Request a price ]     │ │
│                                                         └─────────────────────────┘ │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

| # | Work | Reference | Proof | Effort |
|---|---|---|---|---|
| L0 (done: the designed Trade and Portfolio pages are the client's first workspaces, one `ClientTradePage` for the section and the widget, the phone layout checked end to end (#468); started: the designed portfolio page is a widget of the client workspaces, its default portfolio workspace (#447); a client opens on two workspaces, Trade with the chain beside its activity and Portfolio with its activity beside the markets, `clientFirstWorkspaces`; on a screen up to 640 px a workspace is its widgets stacked in reading order, `widgetsInReadingOrder`) | **Client workspaces on the new kit**: the designed Trade and Portfolio pages are the default workspaces of a client, rearranged with the same drag, resize and reset as the cockpit; on a phone a workspace is its widgets stacked in order | Revolut, Kraken Pro | Default workspace equals the designed page (visual reference); e2e on a phone | 2 d |
| L1 (done: one account menu with language, theme and sign-out; sections as a bottom bar with 44 px targets on a phone) | **Header and navigation**: four sections (Markets, Trade, Portfolio, Activity), one account menu with language and theme; a bottom bar on a phone | Revolut, Kraken | Selected section at 4.5:1 in the three themes; one header row at 390 px (e2e) | 2 d |
| L2 (done: hero and markets as cards) | **Underlying hero**: price, change of the day, a 24-hour sparkline, the at-the-money implied volatility; markets as cards that open the trade page | Coinbase Advanced, Robinhood | Tests; data from the composite spot and the board | 3 d |
| L3 (done: indicative prices without the screen #356, one side at a time, the money line, one "no price right now" per unpriced strike) | **Chain that always has prices**: opens on the first expiry with two-way quotes; expiries as chips with days left; the money line; a row without a market says "no price right now" once, not five dashes; on a phone, one side at a time (calls or puts) with large touch targets | Deribit, Binance options | Never opens on an unquoted expiry (test); touch targets of 44 px (e2e) | 4 d |
| L4 (done: the sentence and the breakevens marked on the payoff; the ticket is a bottom sheet with a handle on a phone, `TicketSheet`; each preset shows the shape of its payoff, `presetPictures.ts`, none for a calendar) | **Ticket as the centre**: beside the chain on a desktop, a bottom sheet on a phone; a sentence that says what the client pays, the most they can lose and where they profit; the payoff chart with breakevens marked; presets as pictures of their payoff | tastytrade, OptionStrat | Sentences tested for every preset in both languages; axe clean | 4 d |
| L5 (done: two-way price with a countdown ring, the moving side flashed, a button held half a second to trade, a receipt with the price against the one clicked and against the screen mid; the end-to-end tests trade through `holdToTrade`) | **Price as a tile**: the live two-way price with a countdown ring, the price change flashed, a held button to trade (no accidental tap), a receipt with the price against the screen at that instant | Reactive Trader, single-dealer platforms | e2e from request to receipt on the simulated market | 3 d |
| L6 (done: Portfolio is a section of the client next to Trade, the activity keeps the requests only; the expiries of the positions on a timeline with days left and value, `expiryStops`; positions as cards with their payoff at expiry and days left, `PositionCard`; the estimated result of the day, `dayProfitAndLossOf`) | **Portfolio page of its own**: value, P&L of the day and since the trade, positions as cards with their payoff at expiry and days left, an expiry timeline; "close" asks for a price on the opposite package | tastytrade, IB | Pure functions tested; e2e closing a position | 4 d |
| L7 (done) | **Activity as a timeline**: each request as a story (asked, priced, traded or why not) with the reason in plain words and "ask again" | Stripe, Revolut | Tests of each outcome | 2 d |
| L8 (done) | **First visit**: a three-step guide on the real screen (choose an expiry, tap a price, read the ticket), dismissible, never shown again; a glossary reachable from every term (delta, implied volatility) | Robinhood | Preference saved per client; tests | 2 d |

## 8. How the result is judged

| Measure | Today | Target |
|---|---|---|
| Cockpit: keystrokes from a new request to a price sent | 3 (`planTargets.spec.ts`, #469) | at most 3, without the mouse (e2e) |
| Cockpit: first row of the chain | 199 px (#459) | above 200 px |
| Client: time to a first live price after sign-in | 0.5 to 0.8 s warm, about 3 s cold on a loaded Mac (#469) | under 3 s on the simulated platform (e2e) |
| Client: chain opened without prices | never in the end-to-end runs (`@smoke`, #469) | never |
| Contrast failures (selected, disabled, at the money) | 0 in the token tests; two faults of the client phone found by axe and fixed (#471) | 0, tested |
| Startup JavaScript, cockpit and client | 160.6 KB, 107.3 KB at sign-in and 158.3 KB signed in (#462) | not above their budgets |
| Rendering budget of the streaming chain | above budget on the workstation since the chain shows its full width (2.4 to 2.6 s of tasks per 10 s against 2 s, 22 December, to be measured on a quiet machine) | kept |
| axe serious findings, three themes, both apps | 0 on the views tested | 0 on every view and state |

Each item ships with its tests, its texts in both languages, its visual references in the three themes and the budgets of its app. The gallery of F2 is the reference a reviewer opens.

## 9. Order

| Wave | Content | Why first |
|---|---|---|
| 0 | The three defects: selected section of the client navigation, at-the-money strikes in the day theme, the cockpit bar overflow; the chain of the client opens on a quoted expiry (L3, first half); preset pass reasons (F5) | Bugs a first visitor sees in ten seconds |
| 1 | F1, F3, F2, F6 | Every later screen is built from them; changing tokens after the screens costs twice |
| 2 | Client: L1, L2, L3, L4, L5 | The client app is the smaller surface and the one shown first; it proves the kit |
| 3 | Cockpit: T1, T2, T3, T8 | The request path is the trader's day |
| 4 | Cockpit: T4, T5, T6 | The market views |
| 5 | L6, L7, L8, T7, T9, F4 polish | Depth once the main paths are right |

About 70 days of work in all; waves 0 to 2 (about 30 days) already change what both applications look like.

## Sources

Section 2 describes the platforms as they are publicly known and reuses the sources of the [gap plan](ui-gap-plan-2026-12-17.md); nothing was measured on them, and each item should be checked against its reference when it is designed. The audit of section 1 comes from screenshots of the workstation platform taken on 19 December 2026.
