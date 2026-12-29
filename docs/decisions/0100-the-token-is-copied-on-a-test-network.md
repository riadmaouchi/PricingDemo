# 0100 — The token is copied on a test network

**Status.** Accepted on 29 December 2026. Continues [decision 0082](0082-a-ledger-of-a-simulated-dollar-token.md).

**Context.** The ledger of the simulated dollar lives in PostgreSQL. The desk wants to see the same ledger on a blockchain, as a bank would publish a token, without any real money and without making the settlement of its trades depend on a network.

**Decision.**

- **PostgreSQL stays the ledger.** Refusals, freezes, margins and the two-person issuance are decided there. The network receives a copy of what was recorded, within seconds, and never answers a client.
- **The token is a standard one**: ERC-20 with one owner, both from OpenZeppelin (`DeskToken.sol`). An issuance mints, a redemption burns, a pledge moves tokens to a second address of the same account. A deposit moves dollars only, so it is not copied.
- **The contract itself ignores a movement it already holds**, by the identifier of the movement. Every replica of the service may therefore send what waits, without a leader: two replicas sending the same group move the tokens once.
- **What waits is found by an index** on the network of each movement (`ix_token_movements_by_network`): the round of every five seconds reads the movements to send, not the whole ledger.
- **The contract is found, not configured.** Its address follows from the signer alone. A replica that finds no contract there deploys it; two replicas doing so send the same transaction.
- **Only known test networks are accepted** (Anvil, Sepolia, Base Sepolia, Hoodi), checked on the identifier the network gives. The code has no list of real ones to forget one from.
- **Nothing on the network names a client.** The addresses are derived from a secret and the account, and nobody holds a key for them: only the ledger moves the tokens.
- `GET /v1/reserve/network` compares the two, account by account: `Agrees`, `CatchingUp`, `Differs` with the accounts, or `Unreachable`.
- The library is Nethereum. The compiled contract is kept next to its source, and a test compiles it again to check that both agree.

**Consequences.**

- Off by default. `mise run dev:token-network` runs it with Anvil in a container.
- Anvil starts from nothing each time. The ledger notices it by the first block of the network, and copies everything again.
- On a public test network the signer pays gas in test ether, which somebody must ask for; its address is in the warning the service logs until it can. This was never tried.
- Whoever holds the secret can move every token of the copy, never those of the ledger. Changing the secret starts another copy.
- Each round reads the movements that were not copied yet, without an index: fine for the volumes of a test, to be measured before a large ledger is copied.
- A network may rewrite its latest blocks. The ledger believes the first receipt; the audit would then say `Differs`.
