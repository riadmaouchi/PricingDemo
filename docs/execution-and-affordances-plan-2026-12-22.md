# Plan: execution algorithms and the actions a response allows (22 December 2026)

Two additions asked by the maintainer: execution algorithms (TWAP, VWAP and their family) where the platform executes over time, and the part of HATEOAS that pays off for an application whose only consumers are its own desk and its agent.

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

## 2. HATEOAS for this platform

Full hypermedia (links to every related resource and action in HAL or Siren) helps consumers that discover an API they were not written for. Ours were: the desk reads typed wire messages generated from the gateway, the agent reads the MCP tools, and live data travels over SignalR, where hypermedia does not apply. Links would add weight and code with nobody following them.

What does pay off is the server stating **which actions the reader may take now**. Today the desk recomputes, from the role, the status of a request, the halt of the desk and the limits, whether a button is enabled; the gateway and the grains decide again. Two copies of one rule drift.

| # | Item | What it does | Acceptance | Effort |
|---|---|---|---|---|
| H1 | **Allowed actions in the messages** | A request for stream carries the actions its reader may take (`Hit`, `Cancel`, `AskAgain` for a client; `Price`, `Pull`, `Resume`, `Reject`, `ShiftVolatility` for a trader), computed by the grain and the gateway from the role, the status, the halt and the limits; pricing parameters and desk marks carry `Force`, `Release`, `Mark`, `BackToTheMarket` likewise. The desk enables a control only when its action is listed; the MCP tools list the same actions. | One rule per action on the server, tested; the desk holds no copy of them (a test over the components reads every disabled state from the message); a refused action still answers its reason code | 3 d |

## 3. Order

1. **A1**, the hedge by algorithm: it makes the existing hedge realistic and builds the parent order and slicing schedule that A2 and A3 reuse.
2. **H1**, the allowed actions: it removes the duplicated rules before A2 adds new actions.
3. **A2**, then **A3**.
