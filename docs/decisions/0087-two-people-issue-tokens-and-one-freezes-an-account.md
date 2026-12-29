# 0087 — Two people issue tokens, one is enough to freeze an account

**Status.** Accepted on 28 December 2026.

**Context.** One trader could create tokens alone, up to the dollars recorded as deposited, and nothing could stop an account whose owner misbehaves. The decision log of the desk (decision 0078) did not hear about the ledger.

**Decision.**

- **Issuance by two people.** The same order is sent twice to `PUT /v1/issuances/{movementId}`. The first person asks for it and is answered 202; another person sending the same account and amount approves it and is answered 200. The same person again stays at 202. A request is forgotten after 24 hours. The rules of the ledger are checked at both steps, and the movement keeps both names.
- **Who is another person.** Accounts are compared by the subject of the access token, never by the name shown, which can change.
- **Freeze.** One trader freezes an account at once, with a reason, even one never used: this is also the list of refused accounts. No token enters nor leaves it, whatever the movement. Its trades wait, and its results at expiry wait when tokens are owed. Another trader than the one who froze it releases it, with a reason.
- **Speed against care.** Stopping takes one person, since waiting costs; creating money and releasing an account take two.
- **Decision log.** The request, the approval, the freeze and the release are published as decisions of the desk, through an outbox written in the same transaction, and archived by the request history like the others.
- The answers say whether the reader may approve or release (`youMayApprove`, `youMayLift`), so the desk keeps no copy of these rules.

**Consequences.**

- A desk with one trader cannot issue tokens. The smoke tests and demonstrations need two identities.
- Deposits, redemptions, transfers and pledges still take one person. A false deposit is the remaining way to back tokens with nothing: in a real service, deposits come from the statement of the bank.
- Freezing the account `desk` stops every settlement.
- A client sees that its account is on hold, not who froze it nor why.
- An account frozen while it owes a margin keeps its margin call open: its pledge cannot be completed until it is released.
