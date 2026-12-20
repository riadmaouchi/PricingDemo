# 0039 — Inventory skew applied by the automatic pricing rules, off by default

**Context.** The trader sees the skew the desk position suggests and applies it by hand. Dealer desks lean their automatic prices against their inventory, so a desk long delta sells more easily than it buys. Leaning changes the prices clients receive: it is a risk policy of the desk, so applying it automatically was agreed with the maintainer (20 December 2026) only as an explicit, per-rule choice.

**Decision.**
- An automatic pricing rule gains a maximum inventory skew in ticks, 0 by default (no lean). With a non-zero maximum, the automatic skew of a request covered by the rule is moved by `−round(maximum × clamp(desk dollar delta of the underlying / its limit, −1, 1) × sign(option delta))` ticks, positive skew raising both sides: a desk long delta lowers the price of calls (clients buy them, the desk sells delta) and raises the price of puts.
- The desk dollar delta is the one the desk grain already holds per underlying (`DeskExposure`, decision 0027); the request reads it with its rules, at the same refresh, and records a decision whenever the applied lean changes, authored by the rules, as for any automatic pricing change.
- A trader's manual skew on a request replaces the automatic one, lean included, as today.

**Consequences.**
- Nothing changes for any client until a trader sets a maximum on a rule; the default rules ship with 0.
- A strategy leans on its net delta (sum of its legs) the same way.
- The lean is bounded by the maximum and by the delta limit: a desk at its limit leans by the full maximum, never more.
