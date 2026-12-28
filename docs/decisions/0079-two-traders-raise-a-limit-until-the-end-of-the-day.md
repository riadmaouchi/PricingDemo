# 0079 — Two traders raise a limit of the desk until the end of the day

**Status.** Accepted on 28 December 2026.

**Context.** The limits of the desk (net dollar delta per underlying, net vega, vega per expiry, worst stress loss) are settings. When a client brings a block that needs more room, the only way was to change the setting: one person does it alone, no reason is kept, and nothing brings the limit back afterwards.

**Decision.**
- **One trader asks, another approves.** The request names the limit, the new amount and a reason; nothing changes until it is approved. The two traders are told apart by the subject of their account, not by their name, and the desk grain checks it, not the screen.
- **It ends by itself.** A raise, approved or still waiting, ends at midnight UTC of the day it was asked. Any trader can decline or end it before; ending makes the desk safer, so one person is enough.
- **At most twice the usual limit**, and one raise at a time per limit. Going further stays a change of settings, reviewed as such.
- **Only the limits of the whole desk.** The limits of one trade (contracts, premium, notional, vega) are not raised this way.
- **Kept with the state of the desk** (`desk-state`), so a restart neither loses nor extends a raise. A raise that cannot be stored is refused.
- **Written in the decision log** (decision 0078): asked, approved with its end and who asked, declined or ended early.

**Consequences.** Everything that reads a limit of the desk (refusals at the hit, the part of a trade still acceptable, the meters of the risk strip, the inventory lean) uses the raised one while it lasts. When it ends the desk may hold more than its usual limit: trades that reduce the exposure still pass, the others are refused. A desk with a single trader present cannot raise a limit. The assistant has no tool to ask for a raise or to approve one.
