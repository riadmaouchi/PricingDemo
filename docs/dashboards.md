# Dashboards

What each Grafana dashboard tells, and what on it should worry. They are in the folder *Pricing platform*; the measures behind them are described in [operations](operations.md), and what to do when an alert rings in [the cards of the alerts](alerts.md).

The pictures are real dashboards over simulated figures: they show the shape of a trouble, never what the platform measured. Four of them tell the same hour, in which OKX stopped answering from 14:26 to 14:34 while a pod of the positions restarted.

Two habits help on every dashboard: the table beside a chart gives the last and the largest value of each curve, and a click on a name shows that curve alone.

## Service objectives

Are the promises of the desk kept, and how much trouble can it still afford this month?

![The error budget left of the three objectives over a week, with three falls and the alerts they raised](images/dashboards/service-objectives.png)

- **Error budget left**: 100 % is a period without a late event, 0 % an objective missed. It is green above a half, orange below, red under a quarter. Under a quarter, put off risky deliveries.
- **Error budget left over time**: a cliff is an incident, a slope is a slowness that lasts. Here the prices came late on the evening of 28 December and cost 14 points in two hours and a half.
- **Speed at which the budget is spent**: at 1 the budget lasts exactly the 30 days. The desk is paged at 14.4 over an hour or 6 over six hours, warned at 3 over a day or 1 over three days.
- **Share of late events over an hour**: the same trouble in plain figures, one request in five here.
- **Alerts firing by objective**: when each alert rang, and for how long. An empty panel is good news.

The budget covers what Prometheus keeps: 15 days on the shared environments, 6 hours on the workstation.

## Market data

Do the venues still speak, and how many of them make the spot?

![OKX falls silent for eight minutes: its quotes stop, its failures rise and the composite spot loses a venue](images/dashboards/market-data.png)

- **Venue quotes per second**: a curve that drops to zero is a venue cut off. All of them together point at the feeders or the broker.
- **Venue quote failures per minute**: zero in normal times. It rises with a venue that refuses us or no longer answers.
- **Composite spot contributors (average)**: venues behind the spot of an underlying. Losing one of seven changes nothing for a price; at 1, no other venue confirms the spot and an alert rings.
- **Composite spot publications per second**: the rhythm at which the engine receives a new spot. A flat zero means that its options are valued on an old one.

## Pricing engine

Are the options valued fast, on a fresh spot, and close to the market?

![The age of the spot doubles while a venue is silent, the time of a revaluation does not move](images/dashboards/pricing-engine.png)

- **Chain revaluations per second by underlying**: follows the market and the chains being watched.
- **Chain revaluation p99 duration**: a few milliseconds to a few tens. A lasting rise is a silo short of processor.
- **Spot age at revaluation (p95)**: under a second in normal times. Here it doubles during the outage, for every underlying: the trouble comes from the market, not from the engine. An alert rings above 5 s.
- **Chain watchers**: gateways following a chain for the screens of the traders.
- **Orleans activations**: requests and chains held in memory. It must come down again after a busy hour.
- **Orleans messages per second**: sent and received go together; a lasting gap is a silo that no longer answers.
- **Volatility points outside the bid-ask, average of the hour**: how far our smiles leave the prices of the venues, for the smiles valuing today and for the surface computed beside them. Close to zero is right.
- **Volatility points outside the bid-ask, average of the day**: the usual level, to compare the hour with. An alert rings when the hour is above 1 point, or above 0.5 and twice the day.

## Trader streaming

Does each trader see the prices in time?

![Twenty-one streams, almost only changes sent, half a second from the venue to the screen](images/dashboards/trader-streaming.png)

- **Open trader streams**: boards open on the screens. A sudden fall is a gateway that restarted.
- **Messages per second by kind**: a `snapshot` carries a whole board, a `delta` only what changed.
- **Option values sent per second**: the real load of the network, many values travelling in one message.
- **Delta share of messages**: close to 100 %. A fall means that screens ask for whole boards again, because they missed messages.
- **Delay until the price is on screen (p95)**: measured in the browsers, since the venue gave its price and since the engine valued it. The gap between the two is spent before the engine.

## Overview

Which service is unwell?

![The errors of the positions service rise when one of its pods restarts, everything else stays level](images/dashboards/platform-overview.png)

- **HTTP requests per second by service**: a service at zero while the others work is cut off.
- **HTTP 5xx ratio by service**: an alert rings above 2 %. Here a restart cost half a percent for a few minutes.
- **HTTP p99 latency by service**: the slowest request in a hundred.
- **gRPC internal calls per second**: what the services ask one another, by method.
- **GC heap size by service**: must come down after a load; a staircase that only climbs is a leak.
- **Gen2 collections per minute**: the costly collections. Many of them slow every answer of the service.
- **Pod CPU usage (cores)** and **CPU throttling ratio**: a pod held back often needs a higher limit, or one more replica.
- **Pod memory working set vs limit**: an alert rings above 90 %; at 100 % the pod is killed.
- **Container restarts (1h)**: zero outside a delivery. Read it beside the errors: it often explains them.

## Trader assistant

What does the assistant cost, and do the traders trust what it proposes?

![Tokens by trader and kind, proposals accepted and refused over a day](images/dashboards/trader-assistant.png)

- **Tokens spent over 24 hours** and **Tokens over 24 hours by trader**: to compare with the daily ceiling of a trader; an alert rings at 80 % of it.
- **Tokens per minute by kind**: `cached-input` costs far less than `input`.
- **Share of the input read from the cache**: a fall raises the bill for the same questions.
- **Proposals traders accepted, over 24 hours**: by action. A low share is an action the assistant proposes badly.
- **Actions over 24 hours by outcome**: done, refused by the trader, expired or out of date. Many out of date means that it proposes too slowly for the market.
- **Actions run without approval, over 24 hours**: only those the trader allowed in advance.
- **Actions refused before any proposal, over 24 hours**: what the desk rules stopped, by tool and reason.

## When a dashboard changes

A dashboard is one JSON file in `deploy/helm/pricing-platform/files/dashboards`. Describe a new panel here and take the picture again: the tool tests refuse a dashboard without its picture and a panel this page does not name.
