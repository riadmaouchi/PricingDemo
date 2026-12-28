# Roadmap

What is left to do on the platform, in one place. It replaces the plans and audits written between 3 and 22 December 2026, listed at the end; what they delivered is described in the guides and in the [decisions](decisions/README.md). An item leaves this page in the pull request that delivers it.

## To do, nothing blocks it

| Area | What is missing | Why |
|---|---|---|
| Reliability | A message the outbox cannot send is retried for ever before all the others, and sent rows are never purged (`OutboxDispatcher`; review of 9 December, B8) | One unreadable message would stop every instrument or parameter change from leaving, and the table only grows |
| Reliability | A desk halt that pulls prices while a silo stops can still wait for the silo | The halt is the kill switch of the desk |
| Prices | The dollar tick of an option quoted in its underlying follows the spot at every tick (`PremiumTickSchedule`; review, C8) | The version of a quote may change without a real move of the price; measure how often before choosing a fixed grid |
| Prices | The volatility surface fits the market less well than the smiles, so it stays in shadow ([decision 0016](decisions/0016-volatility-surface-in-shadow.md)) | One surface free of arbitrage would value every expiry |
| Trader screen | The report of the day has no profit and loss since the morning, and does not list the halts that were lifted | The day is explained only from the greeks of the moment |
| Performance | The delay is measured from the venue to the engine, not up to the screen, and no budget in the CI watches it | The trader feels the last step |
| Client site | An API for clients, documented, with a sandbox | A client can only trade from the site |
| Security | Two persons to raise a risk limit; the decision log exported to a storage nobody can modify | A limit is a setting one person can change alone |
| Assistant | A summary in the morning and the explanation of a gap in the result, read only | No billed call is made without the agreement of the owner |
| CI | Three groups over their time budget ([#606](https://github.com/riadmaouchi/PricingDemo/issues/606)); an image whose inputs did not change is built again | A slow check delays every change |
| Tests | Mutation floors of the gateway (74), `Quoting.Grains` (65) and `Pricing.Grains` (56) below 80 ([#33](https://github.com/riadmaouchi/PricingDemo/issues/33)) | Part of the gap comes from the runner, which misses kills made through the grain test cluster |
| Tests | The regression backtest runs on a synthetic day | A real recorded day would hold it to real markets |

## To measure first

| What | Where | What the measure decides |
|---|---|---|
| Market data over Kafka: each message is awaited alone, and a competing consumer reads the history it missed (review, D10) | Before Azure | Produce a round at once, start from the latest value |
| Strict mutual TLS for a namespace whose callers live outside the mesh (review, D8; [#47](https://github.com/riadmaouchi/PricingDemo/issues/47)) | A cluster running the mesh | Enrol the callers or relax the rule |
| Quoting latency while a backtest runs | The running platform | Whether backtests need more isolation |
| Startup and load figures of the desk (`desk:load`), screens and visual references in the MINT colours | The running platform | New references |

## Waiting for someone or something

| What | Waits for |
|---|---|
| Hedges sent to the Deribit test venue | A test account and its key |
| Azure foundations, staging, feeders on premises, canary and rollback proven, alert receiver and audit export ([#26](https://github.com/riadmaouchi/PricingDemo/issues/26), [#27](https://github.com/riadmaouchi/PricingDemo/issues/27), [#28](https://github.com/riadmaouchi/PricingDemo/issues/28)); the steps are in [Setting up Azure](azure-setup.md) | An Azure subscription |
| First question to the assistant on a real deployment, then a week of proposals measured before any autonomy ([decision 0033](decisions/0033-one-trader-agent-per-trader-in-our-own-host.md)) | The data processing terms of the Foundry deployment, and a budget |
| Prices shown to clients in production ([feed licences](feed-licences-2026-12-17.md), [#30](https://github.com/riadmaouchi/PricingDemo/issues/30)) | A licence for each source |
| Index options on a live feed ([#31](https://github.com/riadmaouchi/PricingDemo/issues/31)) | A run while the American market is open |
| Automatic updates of the desktop cockpit ([Running the platform](running.md)) | The update key of the owner |
| Windows workstation run live | A Windows machine |
| Grouped dependency updates | The Renovate application installed on the repository |

## Kept for later or set aside

| What | When it comes back |
|---|---|
| Kargo to promote releases | Once staging and production run |
| Lightweight Charts | When the client site shows more than 24 hours of prices |
| Agent-to-Agent protocol | If the assistant has to talk to other agents |
| Sharing one compiled solution between CI groups | If runner minutes become the limit: measured slower than building in each group |
| Requiring branches up to date with `main` | Not planned: every merge sent every open pull request back to a full run |
| A dedicated quoting silo | If a load test shows contention ([decision 0034](decisions/0034-quoting-runs-in-the-pricing-silo.md)) |
| Requests for quote, a price asked once instead of streamed | After requests for stream, if a client asks for it |
| RabbitMQ as one more transport | If a deployment needs it: it only has to pass the transport contract |
| Coyote 1.8 and its strict mode | Once it is on NuGet |
| Stable Orleans Journaling | When it leaves alpha; the watches tell ([decision 0029](decisions/0029-exit-plan-from-alpha-orleans-journaling.md)) |

## The plans this page replaces

Each link opens the plan as it last stood, with the reasons and the figures of the time.

| Plan | Subject |
|---|---|
| [Audit of 3 December](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/audit-2026-12-03.md) | Version control, leaks to clients, risk limits, marks, Azure |
| [First CI plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/ci-improvement-plan.md) | Gates and watches apart, planner, stage budgets |
| [Architecture review of 9 December](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/architecture-review-2026-12-09.md) | Safety of quotes and trades, resilience, scale |
| [CI speed plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/ci-speed-plan-2026-12-13.md) | Desk mutation baseline, concurrency scenarios, parallel tests |
| [Release plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/release-plan-2026-12-15.md) | Conventional Commits, release-please, signed images |
| [Windows workstation plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/windows-workstation-plan-2026-12-15.md) | The workstation inside WSL 2 |
| [Architecture improvement plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/architecture-improvement-plan-2026-12-17.md) | Money path, isolation of quoting, market inputs, operability |
| [CI/CD improvement plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/ci-cd-improvement-plan-2026-12-17.md) | Trustworthy checks, readable failures, delivery, supply chain |
| [Desk split plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/desk-split-plan-2026-12-17.md) | Client site and trader cockpit as two products |
| [Trader agent plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/trader-agent-plan-2026-12-17.md) | The assistant of the trader, its limits and its cost |
| [UI redesign plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/ui-redesign-plan-2026-12-17.md) | Request inbox, workbench, client shell |
| [UI gap plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/ui-gap-plan-2026-12-17.md) | The two applications against RFQ platforms |
| [UI overhaul plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/ui-overhaul-plan-2026-12-19.md) | Design foundation and both applications in six waves |
| [Feature challenge](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/ui-feature-challenge-2026-12-20.md) | Each capability of the best platforms against ours |
| [Execution plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/execution-and-affordances-plan-2026-12-22.md) | Hedge algorithms, backtests, allowed actions, desktop cockpit |
| [Libraries plan](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/libraries-plan-2026-12-22.md) | Libraries adopted, kept for later or set aside |
