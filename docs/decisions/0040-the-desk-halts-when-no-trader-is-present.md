# 0040 — The desk halts when no trader is present

**Context.** Automatic pricing rules and live requests keep quoting clients whether or not anybody watches the desk. A trader who leaves the cockpit (meeting, lost network, closed laptop) leaves executable prices nobody supervises. The maintainer asked that quoting stop when no trader has been in front of the cockpit for a configurable time, and chose the behaviour (20 December 2026).

**Decision.**
- Presence is measured in the cockpit: a trader is present while the cockpit tab is visible and the trader interacted with it (keyboard, pointer, touch) within the last minute. While present, the cockpit reports it to the desk every 15 seconds (`ReportPresence` on the quote request hub, trader role).
- The desk grain (`QuoteBlotterGrain`, one activation in the cluster) keeps the last report of each trader. When no trader reported for `Quoting:TraderAbsenceTimeout` (2 minutes by default, 0 turns the watch off), it halts the whole desk with the existing halt: every price is pulled, new requests are refused, automatic pricing rules quote nothing. The halt is a decision authored by the presence watch, with a reason code the cockpit words in the trader's language.
- `Quoting:TraderAbsenceWarning` (30 seconds) before the halt, the desk status carries the time of the halt: the cockpit shows a countdown with an "I am here" button, and a browser notification while its tab is hidden.
- Resuming is manual: a trader back at the desk sees why quoting stopped and resumes it, as after any halt.
- A desk grain activated anew (silo failover, first start) counts its activation as a presence, so it never halts before a full timeout.

**Consequences.**
- Fail-safe: a crashed browser, a lost network or a gateway that does not relay the reports halts the desk after the timeout, which is the purpose.
- Every replica stays active: reports reach the single desk grain through any gateway pod; no state lives in a pod.
- Environments without a trader (load tests, client-only demonstrations) set the timeout to 0.
