# 0104. Sloth writes the rules of the service objectives

**Status.** Accepted on 31 December 2026, kept after a trial of Pyrra.

## Context

The recording and alert rules of the three service objectives were written by hand: four windows and two alerts per objective. They were played against Sloth 0.16.0, given the same objectives, on the same simulated failures of the requests for stream (99 % within 25 ms):

| Failure | Rules by hand | Rules of Sloth |
|---|---|---|
| 20 % late for 40 minutes | critical and warning | critical and warning |
| 10 % late for 8 hours | warning | critical and warning |
| 4 % late for 30 hours | nothing | warning |
| 1.5 % late for 4 days | nothing | warning |
| 0.5 % late for 4 days, within the objective | nothing | nothing |

A slow decline could therefore spend the whole budget of a month without a word.

## Decision

The objectives are described once (`deploy/observability/service-objectives.yaml`) and Sloth writes their rules, committed in the chart. CI writes them again and refuses a difference. Sloth is a command of the workstation and of CI: its Kubernetes operator is not installed.

## Consequences

- A new objective is about fifteen lines of description instead of a set of rules.
- 51 rules are evaluated instead of 18, and a decline at six times the allowed pace is now critical, where it was a warning.
- Each objective has one alert name with two severities. The metrics are named by Sloth (`slo:…`), and what is left of each budget is recorded.
- Going back means keeping the generated file and dropping the tool: Prometheus reads ordinary rules.

## Pyrra, tried and set aside

Pyrra 0.10.2 was given the same three objectives on 31 December 2026, on a local Prometheus 3.17.0 with thirty days of simulated history, and the same five failures. It fires on the same four and stays silent on the fifth; a 20 % failure of 40 minutes is told as critical only.

Its screen shows the budget left of each objective without any work, but it is one more service to host, every alert has the same name by default where our alert cards expect one per objective, and it raises a critical alert by default when a measure is absent, which a desk without a trade since its start would receive for nothing. Sloth writes ordinary rules and records the budget left, which a Grafana dashboard can show.
