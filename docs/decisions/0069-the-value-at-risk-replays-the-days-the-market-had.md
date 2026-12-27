# 0069 — The value at risk replays the days the market really had

**Status.** Accepted on 27 December 2026.

**Context.** The stress grid of decision 0066 says what the desk would lose in a large move, not how often such a move happens. The limits need both. The platform has recorded its own market for a few days only, too short to say anything about a bad day in a hundred.

**Decision.**
- **The history is Deribit's**, free and public: the daily price and 30-day implied volatility index of bitcoin and ether over a thousand days, read by the pricing parameters service (`ListDailyMarkets`).
- **Today's book is revalued by the engine after each of those days**: the spot moves by the same percentage, the volatility by the same number of points, hedges included, as for the stress grid. No distribution is assumed, and the days on which bitcoin and ether fell together stay together.
- **Three losses are shown**: the one exceeded one day in twenty, the one exceeded one day in a hundred, and the average loss of the worst hundredth of the days; with the five days that would cost the book the most.
- **Fewer than 250 days measure nothing**, and **an underlying without a history is named and left out**, never counted as riskless.
- It is measured at most once a minute, on demand, and the history is read again every hour. It informs and refuses nothing: the limit stays on the worst stress loss (decision 0067).

**Consequences.**
- Only bitcoin and ether have a volatility index at Deribit: the other underlyings of the desk are outside the figure, and the panel says so.
- One index of 30 days moves the volatility of every expiry by the same number of points: the risk of a short expiry, whose volatility moves more, is understated.
- The move is applied at once: a day of time decay is not counted.
- A thousand days hold ten in a hundredth: the loss exceeded one day in a hundred rests on few days, and a crisis older than the history is not in it. The stress grid remains the answer to those.
