# 0104. Sloth writes the rules of the service objectives

**Status.** Accepted on 31 December 2026, on trial.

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
