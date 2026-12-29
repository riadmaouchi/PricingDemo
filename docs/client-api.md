# Client API

A client program can ask the desk for an executable price on a listed option or a package of them, follow it and trade it, or have the desk trade a quantity over time, without the site. Why it is built this way is in [decision 0077](decisions/0077-a-client-program-trades-through-an-api-of-the-client-gateway.md), and in [decision 0096](decisions/0096-programs-trade-packages-and-have-orders-worked-over-time.md) for packages and orders worked over time. The full contract is `api/client-api.json`, served at `https://client.<host>/v1/openapi.json`.

It is off by default. `components.clientApi: true` turns it on in a Helmfile environment (already on in `local` and `workstation`), and Aspire always offers it on `https://localhost:5174`.

## Admitting a program

In the realm `pricing` of Keycloak, once per program:

1. Create a confidential client with a service account, and no browser flow.
2. Add `quote-requests.trade` and `instruments.read` to its default client scopes.
3. Give its service account the realm role `client`.
4. Hand the secret over by a channel made for secrets, never by mail or chat.

The program is a client of its own for the desk: its limits, its tier, its requests and its trades are not those of the people who sign in on the site. To close its access, disable the client in Keycloak: its last token stops working within minutes.

## Getting a token

```bash
curl -s https://identity.<host>/realms/pricing/protocol/openid-connect/token \
  -d grant_type=client_credentials -d client_id=<program> --data-urlencode client_secret@<file holding the secret>
```

Send it in `Authorization: Bearer <token>` and renew it before it expires.

## Trading an option

| Step | Call |
|---|---|
| Find the option | `GET /v1/underlyings/BTC/expiries`, then `GET /v1/option-chains/BTC/2027-03-26` |
| Ask for a price | `PUT /v1/quote-requests/{requestId}` with the option as the chain gives it and a quantity |
| Follow it | `GET /v1/quote-requests/{requestId}/prices`, server-sent events named `price` |
| Trade it | `POST /v1/quote-requests/{requestId}/acceptance` with the version, the side and the price seen |
| Give it up | `DELETE /v1/quote-requests/{requestId}` |

```json
{
  "option": { "optionId": "…", "underlyingSymbol": "BTC", "expiryDate": "2027-03-26", "strike": 60000, "right": "Call" },
  "quantity": 2
}
```

```json
{ "priceVersion": 7, "side": "Buy", "price": 3615 }
```

## Trading a package

A package of 2 to 4 options of one underlying is asked for in the same call, with `legs` instead of `option`, and gets one price for the whole. Every other call is the same. The price may be below zero: buying such a package pays the client.

```json
{
  "legs": [
    { "option": { "optionId": "…", "underlyingSymbol": "BTC", "expiryDate": "2027-03-26", "strike": 60000, "right": "Call" }, "side": "Buy", "ratio": 1 },
    { "option": { "optionId": "…", "underlyingSymbol": "BTC", "expiryDate": "2027-03-26", "strike": 70000, "right": "Call" }, "side": "Sell", "ratio": 1 }
  ],
  "quantity": 2
}
```

The sides describe the package as the client buys it: accepting with `Buy` trades them as written, with `Sell` the other way round.

## Having a quantity traded over time

| Step | Call |
|---|---|
| Start | `PUT /v1/parent-orders/{orderId}` |
| Read | `GET /v1/parent-orders/{orderId}`, or `GET /v1/parent-orders` for every order the desk still follows |
| Stop | `DELETE /v1/parent-orders/{orderId}`: the answer tells what was done |

```json
{
  "option": { "optionId": "…", "underlyingSymbol": "BTC", "expiryDate": "2027-03-26", "strike": 60000, "right": "Call" },
  "side": "Buy",
  "quantity": 10,
  "quantityStep": 0.5,
  "durationInMinutes": 60,
  "limitPrice": 3650
}
```

The desk trades in equal parts over the duration, from one minute to a week, each part a multiple of `quantityStep`, never beyond `limitPrice` when there is one. The duration counts from the first time the desk receives the order: sending it again neither restarts nor extends it. `state` ends at `Done`, `Stopped` or `Expired`; an order may end with less than it asked for, so read `quantityDone`.

## What a program must know

- **The request identifier is yours**: a new UUID for each request. When a call gets no answer, send the same one again: the desk returns the request already open.
- **After an acceptance without an answer, read the request** before anything else. `Accepted` with a `trade` means it was traded. Never open a second request to find out.
- **An acceptance answers 200 even when the desk refuses**: read `isTraded`. `refusal` says why, and `acceptableQuantity`, when present, is the largest part the limits of the desk allow.
- **A price is valid until `validUntil`.** The desk trades at the price you send or a better one, never a worse one.
- **The price stream ends with your token.** Open it again with a new one; the first event is the current state.
- `409` on asking: the desk refuses the request (halted, too many open requests, quantity too large) or the identifier already names another one. `429`: too many calls, wait for `Retry-After`.

## Sandbox

The sandbox is the whole platform on a simulated market: the same API, the same limits, invented prices, and trades that commit nobody. It is an environment of its own (`sandbox`), on its own cluster and with its own Keycloak, so its tokens open nothing on the real desk, and the other way round.

It runs the release of staging. To install it, on a cluster kept for it:

1. Set its host name in `deploy/environments/sandbox.yaml` (`publicHost`).
2. Run `helmfile --file deploy/helmfile.yaml.gotmpl --environment sandbox apply`.
3. Sign in to its cockpit as a trader and click **Calibrate** once: a new platform has no volatility, so it gives no price until then.
4. [Admit the program](#admitting-a-program) in the Keycloak of the sandbox.

The desk prices alone there: it is not stopped when no trader is present (`traderAbsenceTimeout`). To move to the real desk, a program changes three things: the host, the address of the tokens and its secret.
