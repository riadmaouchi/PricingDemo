# Feature challenge: what the client trades with and what the trader prices with (20 December 2026)

The [overhaul plan](ui-overhaul-plan-2026-12-19.md) redesigns how both applications look. This document challenges what they do: each capability a professional taker or maker finds on the best platforms, what we have today, and what is missing. A row is "have" only when it works end to end on the workstation platform; a row the screens only hint at is "partial".

## 1. Client: trade options as on the best taker platforms

References: Deribit and OKX options (chain, Block RFQ taker), Paradigm taker, Binance options, tastytrade and IBKR (retail options), single-dealer platforms (Citi Velocity, UBS Neo).

| # | Capability | Best platforms | We have | Verdict |
|---|---|---|---|---|
| C1 | Chain with bid, ask, mark, implied volatility and greeks, centred on the money, filtered by delta or moneyness | Deribit, OKX, IBKR | Bid, ask and implied volatility per side, the indicative price and desk volatility when the screen is not licensed, delta and theta on demand (#344, #356), a mark column and a filter of the strikes by delta band (#367) | Have |
| C2 | Market context: price of the underlying, change of the day, ATM volatility and its term structure | Deribit, Binance, Coinbase | Price of the underlying, forward, implied volatility of the model and days to expiry above the chain (#341) | Have: change over 24 hours, a 24-hour drawing and the at-the-money volatility of the six nearest expiries in the underlying hero (`DescribeAtTheMoneyTermStructure`, without the desk's 25-delta wings) |
| C3 | Strategy builder with presets, payoff, max gain and loss, breakevens, greeks in words | OptionStrat, tastytrade, Paradigm | Presets, editable legs, payoff, breakevens, sensitivities | Have |
| C4 | Live executable price with countdown, protected trade action, receipt with the price against the screen | Reactive Trader, single-dealer platforms | Ticket with countdown; receipt with the executed price against the price clicked (#349) and against the screen mid (#350) | Have: the price button is held for half a second to trade (`holdToTradeInMilliseconds`), so a stray tap trades nothing |
| C5 | Partial size: a client asks for a size the dealer fills in part or prices in tranches | Paradigm, Deribit Block RFQ | A hit refused for a desk limit offers the part the desk accepts, traded in one click (decision 0041) | Done |
| C6 | Portfolio marked live: positions, value at the market mid, P&L today and since the trade, greeks of the book | Deribit, IBKR, tastytrade | Live value at the mid, profit against the premium paid, dollar delta and vega per point (#338, #348), the result of the day estimated from the move of each underlying over 24 hours (`dayProfitAndLossOf`) | Have (the day is an estimate: no option mark of the day before is kept) |
| C7 | Close or roll a position in one action (asks the opposite package, or the same strike at a later expiry) | tastytrade, IBKR | Close and Roll from the live portfolio: the opposite option, or the calendar to the next expiry, at the size of the position | Have |
| C8 | What-if on my book: spot and volatility moves, expiry | thinkorswim, IBKR Risk Navigator | Spot, volatility and days-ahead what-if on the live portfolio | Have |
| C9 | Execution quality: price against mid and against the dealer theoretical at the trade | Single-dealer platforms (TCA) | Trade against the screen mid on the receipt (licensed clients) and the desk edge against it on the blotter; the activity reports the last 7 and 30 days against the screen mid archived with each trade, on licensed sites only (decision 0046) | Have |
| C10 | Delta hedge leg (future or perpetual) added to a package | Paradigm "Add future" | The ticket asks for the delta to be hedged; the trade carries a leg on the underlying at the spot that cancels it, which the desk takes into its exposure (decision 0045) | Done (recorded on the trade, never sent to a venue) |
| C11 | Notifications: price received, filled, about to expire, position near expiry | Deribit, Reactive Trader | Toast and tab title count for the price, the trade, the expiry, a cancellation or a refusal; browser notification while the tab is hidden once allowed | Done: a position expiring within a day is announced and listed above the portfolio |
| C12 | Phone-first: chain one side at a time, ticket as a bottom sheet | Binance, Robinhood | Bottom bar; the chain one side at a time on a phone (`sidesShownAtFirst`); the ticket as a bottom sheet with a handle (`TicketSheet`); a workspace stacks its widgets | Have |

## 2. Trader: price every request as in the best dealer cockpits

References: Bloomberg RFQe and Tradeweb (dealer side), 360T, Deribit and Paradigm maker, bank option desks (pricing with tiers, skew, inventory and hedging).

| # | Capability | Best cockpits | We have | Verdict |
|---|---|---|---|---|
| T1 | Request queue sorted by deadline, countdown, client named, arrival alert | RFQe, Tradeweb | Inbox by section with deadlines and counts, client named, title count, browser alert on arrival (#346) and on limits (#365), sound on arrival | Have |
| T2 | Fair value against the market: desk fair, screen, edge in ticks per side | RFQe, Paradigm | Workbench with fair, screen, edge | Have |
| T3 | Price in one hand movement: tick nudges, join or improve the screen, manual price, pass | RFQe | Tick nudges, manual price, pass with preset reasons | Have: pass reasons worded in the reader's language everywhere, client export and decision history included (#433) |
| T4 | Client tiers: spread and skew per client tier and size bucket, applied when the request arrives | Bank desks, 360T | Rules per client tier, the trader places each client in a tier (#340) | Have |
| T5 | Inventory skew: lean the price against the desk delta and vega of the underlying | Bank desks | An inventory skew in ticks shown; rules lean automatically against the desk delta and against the net desk vega, each with its own maximum (decision 0039, `MaximumVegaSkewInTicks`) | Have |
| T6 | Volatility surface control: ATM and skew marks per expiry, market against marks, reason above a threshold | Bank desks | Desk marks with policy | Have |
| T7 | Risk before the trade: desk delta and vega after the trade against limits | RFQe, bank desks | Exposure after the trade, limits, halt | Have |
| T8 | Hedge: proposed delta hedge on the spot or futures venue after a trade, sent or recorded | Bank desks, Paradigm | Proposed delta hedge per underlying in the risk strip (#343) | Done: sent in one click to a simulated venue and booked in the desk exposure (decision 0042) |
| T9 | Book risk ladder: P&L and greeks by spot and volatility move, expiry buckets | Bank desks, thinkorswim | P&L explain, what-if on the chain, ladder over every expiry of the underlying | Have |
| T10 | Mark-out: P&L of each trade 1 s, 10 s, 1 min after, per client | Dealer analytics | Sampled by the request at 1 s, 10 s and 60 s and archived with it (decision 0038) | Have: per client over seven days on the client card of the cockpit |
| T11 | Quote a package by leg or by package, and see each leg against its market | Paradigm | Package price split automatically; the request detail shows each leg against its market (fair, screen, volatility, forward) | Done: the trader prices a package leg by leg, the package price being the sum of the legs (`QuoteStream.PriceByLeg`, #430) |
| T12 | Automatic responder per rule, supervised, with a kill switch | Maker SDKs, RFQe auto-quoting | Rules price on arrival, halt | Have |
| T13 | Audit: every decision with author, reason and prices, exported | Regulated dealers | Decision history, CSV export | Have |

## 3. What to build, in order

Ordered by what a professional user misses first; each ships with its tests, both languages, the three themes and its budgets.

| Order | Item | Why first | Effort |
|---|---|---|---|
| 1 | C6 portfolio marked live, with P&L and greeks | A client who traded cannot see what the trade is worth | 3 d |
| 2 | C7 close or roll in one action | The obvious next action on a position | 2 d |
| 3 | T4 client tiers and size buckets | The core of dealer pricing; today every client gets the same spread | 4 d |
| 4 | T3 pass with preset reasons | One key to decline, a reason the client understands | 1 d |
| 5 | C2 market context on the trade page | A client decides with the market in view | 2 d |
| 6 | T8 proposed delta hedge after a trade | A dealer never leaves a trade unhedged | 3 d |
| 7 | C1 mark, greeks and a delta filter in the client chain | What every venue shows | 2 d |
| 8 | T10 mark-out per trade and client | Tells which flow loses money | 3 d |
| 9 | C4 hold-to-trade and the price against the screen on the receipt | Trust in the execution | 1 d |
| 10 | T9 book risk ladder | The trader's end-of-day view | 3 d |
| 11 | C9 execution quality, C8 what-if, C10 hedge leg, C5 partial size | Depth | 8 d |
| 12 | T1 alerts, T5 automatic inventory skew, T11 quote by leg, C11, C12 | Polish of the main paths | 6 d |

Items 1 and 2 touch the client app only; 3, 4 and 6 touch the quoting context and the cockpit; each is its own pull request.
