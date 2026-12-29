# 0035 — Expired positions settle at the Deribit delivery price

**Context.** A desk position never settled: an option that expired stayed open for ever, with its premium as the only profit and loss (item M3 of the architecture improvement plan, review B7). Settling needs the underlying price at expiry. The listed chains come from Deribit, Binance, Bybit and OKX, and each venue settles on its own index; the platform has no settlement price of its own.

**Decision.**
- Every expiry settles at 08:00 UTC of its date at the delivery price Deribit publishes for the underlying (`public/get_delivery_prices`, index `<symbol>_usd`), read 15 minutes after that time. Deribit lists the most expiries and its delivery price is the reference of the crypto options market.
- Settling books one closing trade per expired position at its intrinsic value (`ExpirySettlement`), through the same booking as client trades, under an id derived from the option and its expiry: every Positions replica runs the settlement every 15 minutes, and the unique trade id makes the second one a duplicate, as for any redelivered trade. No leader, no schedule owner.
- An index option settled at the close (SPX) settles at the official close of the index on its expiry day, series `SP500` of FRED, once a FRED key is given to the positions (`FredIndexClosingPrices`, `DeliveryPricesByProduct`). Deribit is never asked for it, and the close of another day is never used.
- Deribit publishes its delivery prices from the latest to the oldest, 100 at a time: they are read page by page down to the expiry, so a platform left off for weeks still settles what expired meanwhile.
- No delivery price, no settlement: the position stays open and the next round tries again (an external source degrades to missing data, never to a failure).

**Consequences.**
- A position on an option of another venue settles at the Deribit index, which can differ from that venue's index by a few dollars at expiry. Venue-specific settlement indices are a later refinement if the gap matters.
- Underlyings Deribit does not index never settle automatically; they stay open, visibly expired.
- Positions now reaches the internet (Deribit) from its pods; the network policies of the chart filter ingress only, so no rule changes.
- FRED publishes the close after the session, sometimes on the next business day (on 25 December 2026 the close of the 24th was not there yet), so an index position settles later than a crypto one, under the same trade id.
