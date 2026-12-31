# Alerts

One card per alert: what it means, what to look at, what to do. The title of a card is the name of its alert, so `alerts.md#` followed by that name in lower case opens it. A test refuses an alert without a card and a card without an alert (`eng/test/alertCards.test.ts`).

Three severities: `critical` touches money or every trader, now; `warning` will if nobody acts; `info` tells what somebody did on purpose. When prices are in doubt, halt the desk first (*Halt quoting…* in the risk strip, with a reason) and look afterwards: a halt pulls every price and refuses every hit until a trader resumes.

Logs are read with `kubectl -n pricing logs deploy/<service>`, or in Grafana when Loki is on. The dashboards are in the folder *Pricing platform*.

## Market data

### SpotUsedByRevaluationsIsStale

- **Means** (critical): one revaluation in twenty of an underlying runs on a spot more than 5 s old. Its values are flagged on the desk and its requests lose their price.
- **Look at**: the *Market data* dashboard, quotes per venue: one silent venue is another alert, all of them point at the feeders or the broker. Then the logs of the feeders (`Broker unavailable`, `lost or silent`) and of the silo.
- **Do**: when the feeders are down or cannot reach the broker, bring those back first. When the feeders publish and the spot stays old, the silo is late: read its CPU and its restarts. Nothing has to be pulled by hand: a request quotes on a fresh market only.

### CompositeSpotHasASingleContributor

- **Means** (warning): the composite spot of an underlying rests on one venue, so nothing contradicts a wrong price.
- **Look at**: which venues of the underlying went silent (*Market data* dashboard), and the peg of tether in the risk strip: beyond 0.5 % the venues quoting in tether are set aside on purpose.
- **Do**: bring the venues back. Until then compare the spot with another source, and halt the desk if they disagree.

### VenueStoppedQuoting

- **Means** (warning): a venue sent nothing for five minutes while the feeders kept asking it.
- **Look at**: the announcements of the venue in the cockpit (maintenance, incident), then the logs of the feeders for that venue: a refused subscription, a stream lost again and again, a refused address.
- **Do**: wait for the end of a maintenance, the feeders reconnect alone. When the venue sends wrong prices or refuses us, turn it off with its flag `market-data-venue-<venue>-enabled`, without a delivery.

## Desk

### DeskMarksMovedSharply

- **Means** (info): a trader moved the volatility marks of an underlying beyond the threshold that asks for a reason.
- **Look at**: the reason and the author, in the history of the marks (**Parameters** of the chain).
- **Do**: nothing when the reason holds. Otherwise talk to the trader; setting both shifts to 0 goes back to the market.

### DeskMarksExpired

- **Means** (info): marks reached 24 hours and went back to the market, so the desk now quotes the smile alone.
- **Look at**: the history of the marks of the underlying.
- **Do**: the trader who still holds that view sets the marks again.

### PricingParametersMovedSharply

- **Means** (info): a trader forced or changed the volatility or the carry of an underlying beyond the threshold that asks for a reason.
- **Look at**: the reason and the author, in the revisions of the parameters.
- **Do**: nothing when the reason holds. Otherwise release the forced value: the market takes over at the next revaluation.

## Assistant

### AssistantNearsTheDailyTokensOfATrader

- **Means** (info): the assistant of one trader spent more than 80 % of a day of tokens over the last 24 hours. At the ceiling it stops answering until midnight UTC.
- **Look at**: the *Trader assistant* dashboard: tokens by kind, and the share read from the cache.
- **Do**: tell the trader. A ceiling is raised by the owner of the budget only (`traderAgent.dailyTokensPerTrader`).

### AssistantActionsAreRefused

- **Means** (warning): the assistant asked for the same action more than five times in fifteen minutes and was refused each time. Nothing was done.
- **Look at**: the tool and the reason carried by the alert, then the conversation of the trader.
- **Do**: when the reason is a limit the trader chose, nothing. When the assistant insists on something it may never do, switch its actions off and keep the conversation: it is a defect to report.

### AssistantActsWithoutApproval

- **Means** (info): the assistant ran an action alone, within the autonomy its trader gave it.
- **Look at**: the review of the actions, in the assistant panel.
- **Do**: nothing when it was expected. The trader takes the autonomy back in the settings of the assistant, or stops every action at once.

### AssistantSwitchedOffByATrader

- **Means** (warning): a trader stopped every action of the assistant, most often because one surprised them.
- **Look at**: its last proposals and actions, with their reasons.
- **Do**: ask the trader what happened before the actions are turned on again.

## Services

### ServiceErrorRateHigh

- **Means** (critical): more than 2 % of the answers of one service are server errors, for five minutes.
- **Look at**: the *Overview* dashboard: did it start with a delivery? Then the errors in the logs of the service, and the state of what it depends on (database, broker, Keycloak).
- **Do**: when it started with a delivery, go back to the previous version. Otherwise repair the dependency; the services reconnect alone.

### DeskScreenStoppedInABrowser

- **Means** (warning): a screen of the desk stopped in the browser of a user, who saw a page asking them to reload.
- **Look at**: the line `The desk failed in a browser` in the logs of the gateway: it names the error and its place in our scripts.
- **Do**: when several users meet it since a delivery, go back to the previous version. In any case open an issue with that line.

### PricingPodMemoryNearLimit

- **Means** (warning): a pod uses more than 90 % of its memory limit, and is stopped at 100 %.
- **Look at**: the memory of the pod over the day on the *Overview* dashboard: a slope is a leak, a step is a load.
- **Do**: for a load, raise the limit of the service in the values of the environment. For a leak, restart the pod in a quiet moment (the other replicas serve meanwhile) and take a profile (`mise run platform:profiling on`).

### PricingPodRestarting

- **Means** (warning): a pod restarted more than twice in fifteen minutes.
- **Look at**: `kubectl -n pricing describe pod <pod>` for the reason (`OOMKilled`, a failed probe), and `kubectl -n pricing logs <pod> --previous` for the last words of the program.
- **Do**: out of memory, see the card above; a failed start after a delivery, go back to the previous version. A silo that loops most often cannot reach its membership store (Valkey `orleans-clustering`).

### OutboxMessageNotTakenByTheBroker

- **Means** (critical): the broker has refused a message of a service for ten minutes. The message is kept and sent again every minute: nothing is lost, but whoever waits for it is late.
- **Look at**: the errors of the outbox in the logs of the service: a broker that does not answer concerns every topic, a refused right or a message too large only one.
- **Do**: repair the broker or the rights of the client; the message leaves alone afterwards. Never delete the row of the outbox.

## Prices against the market

### SmilesDriftFromTheMarket

- **Means** (warning): the smiles fitted on an underlying have sat outside the bid-ask of the venues for half an hour, twice as far as the day before, or by more than one volatility point.
- **Look at**: the smile of the nearest expiries on the chain: one venue far from the others, a wide market, few quoted strikes. The *Pricing engine* dashboard compares the hour with the day.
- **Do**: compare the desk prices with the screen before quoting. When one venue pulls the smile away, turn its flag off; when the market moves too fast for the fit, widen the pricing rules or halt the desk.

## Books

### BooksOfTheDeskDisagree

- **Means** (critical): the trades, the settled requests and the positions of the last seven days do not tell the same thing. The [kinds of gap](operations.md#alerts-prometheusrule) are described with the reconciliation.
- **Look at**: the logs of `positions-api`: each gap names its option, its request and both quantities. For a trade that is not booked, look for its message in `messaging.dead-letters`.
- **Do**: publish the lost message again (booking twice is impossible), or have the position corrected by the person who answers for the books. Hedge on the quantities traded, not on the position, until then.

### BooksOfTheDeskNotReconciled

- **Means** (warning): no comparison of the books went to its end for hours. The books may be right: nobody knows.
- **Look at**: the warning `Reconciliation of the books deferred` in the logs of `positions-api`, and the state of its database.
- **Do**: repair what stops it; the next round runs alone, every hour.

### DeskExposureDisagreesWithThePositions

- **Means** (warning): the limits of the desk are checked against a quantity that is not the one of the positions, so a trade may be refused or accepted wrongly.
- **Look at**: the error `The limits of the desk count another quantity than its positions` in the logs of the silo that quotes: the option and both quantities. An alert on the books at the same time means the positions are the wrong side.
- **Do**: repair the books first. When they are right, follow the limits by hand on that underlying and open an issue: the exposure has no correction by hand.

### TokenLedgerDisagreesWithThePositions

- **Means** (critical): the token ledger and the positions do not keep the same trades over the last seven days.
- **Look at**: the logs of `token-ledger-api`: each gap tells what both sides keep. A trade waiting for its payment is not a gap.
- **Do**: find the side that is wrong, publish the lost message again when there is one, and have two people agree on any movement of tokens that corrects it.

### TokenLedgerNotReconciled

- **Means** (warning): the ledger has not been compared with the positions for hours.
- **Look at**: the warnings of `token-ledger-api`, and whether it reaches `positions-api` over gRPC (a refused token, a network policy).
- **Do**: repair the link; the next round runs alone, every hour.

## Service objectives

A *fast* alert means that 2 % of the errors allowed in a month were spent within an hour: act now. A *slow* one means 5 % within six hours: act today. Both have the same causes.

### TickToDeskErrorBudgetBurning

- **Means** (critical): more than one revaluation in seven runs on a spot older than a second, or six in a hundred for hours.
- **Means** (warning): three revaluations in a hundred for a day, or one in a hundred for three days.
- **Look at**: the budget left and since when it falls, on the *Service objectives* dashboard, then the age of the spot per underlying on the *Pricing engine* dashboard. One underlying points at its venues, all of them at the feeders, the broker or the CPU of the silo. For a warning, what changed since it began: a delivery, a venue that sends less, more underlyings.
- **Do**: when critical, as for [a stale spot](#spotusedbyrevaluationsisstale). A warning needs no halt: the desk still flags what is stale.

### RequestToQuoteErrorBudgetBurning

- **Means** (critical): more than one refresh in seven of the requests for stream comes later than 25 ms after the revaluation it follows, or six in a hundred for hours. Clients see prices that lag behind the market.
- **Means** (warning): three refreshes in a hundred for a day, or one in a hundred for three days.
- **Look at**: the budget left and since when it falls, on the *Service objectives* dashboard, then the CPU of the silos that quote, the number of open requests, and the length of the revaluations (*Pricing engine* dashboard). For a warning, the same figures over the day: does it follow the number of requests or a delivery?
- **Do**: add a silo. When clients hit late prices, halt the desk until it is caught up. A warning leaves until the next busy hour.

### HitToBookingErrorBudgetBurning

- **Means** (critical): more than one trade in seventy takes over 5 s to reach the positions, or six in a thousand for hours, so the traders hedge on a late book.
- **Means** (warning): three trades in a thousand for a day, or one in a thousand for three days. On a quiet day, a few late trades are enough.
- **Look at**: the budget left and since when it falls, on the *Service objectives* dashboard, then the outbox of the silo (an alert of its own), the backlog of `quoting.trades-executed` and the logs of `positions-api` with its database. For a warning, how many trades were late, and what happened at those instants: a delivery, a restart of the broker or of the database.
- **Do**: repair the broker or the database. No trade is lost: each is kept until it is booked, and booked once. Nothing when a known restart explains a warning.
