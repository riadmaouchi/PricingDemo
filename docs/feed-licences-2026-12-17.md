# Licences of the market data feeds (17 December 2026)

Audit finding I20, issue #30: every feed the platform reads is public and free, and its terms for commercial use and redistribution were never checked. This review reads the published terms of each source. It is not legal advice: a counsel must confirm it before any commercial use.

## What the platform does with the data

| Use | Who sees it | Kind of use |
|---|---|---|
| Pricing, smiles, surface, forward curve, desk fair price | The engine, then traders in the cockpit | Internal use, derived data |
| Market quotes (best bid and ask per venue, venue names), spot per venue | Traders in the cockpit **and clients on the client site** (decision 0030) | Display to third parties: redistribution |
| Executable quotes and trades | Clients | The desk's own prices, derived from venue data |
| Calibration (DVOL, Treasury bill rate) | The engine | Internal use |

The client site makes the platform a redistributor of venue data: that is the use every exchange restricts.

## Sources

| Source | Data read | What the published terms say | Verdict |
|---|---|---|---|
| Deribit | Option chains, tickers, DVOL, futures | Membership terms (Deribit FZE, January 2026), clause 2.10: market data and derived data are for personal use only; no commercial or redistribution grant is published | **Blocks commercial use** without a written licence |
| OKX | Option tickers, futures, spot | API Agreement: public endpoints remain subject to it, with market data restrictions in its own section; market data defined broadly (prices, books, volatility surface …) | Restricted: a licence is needed to redistribute |
| Bybit | Option tickers, futures, spot | API Terms: limited, non-sublicensable, non-transferable, revocable licence; "you shall not commercially exploit the APIs" (6.9) | **Blocks commercial use** without agreement |
| Binance | Options, spot | No policy published specifically for public market data (developer forum); historical datasets have their own terms; no use of the Binance name without consent | Unclear: written permission before redistribution |
| Coinbase | Spot | Market Data Terms of Use (February 2023): all rights reserved beyond the licence; redistribution through authorised partners (Kaiko, Tardis.dev …) or a partner agreement | Redistribution only as a partner or through one |
| Kraken | Spot | No published market data licence found; feeds need no authentication | Unclear: ask before redistribution |
| Bitstamp | Spot | Terms of use do not publish a market data licence | Unclear: ask before redistribution |
| FRED (`DGS3MO`) | 3-month Treasury bill rate | Series from the U.S. Treasury, public domain; FRED terms only restrict third-party copyrighted series | **Allowed**, with citation |

## Consequences

1. Internal use on the desk (pricing and display to the desk's own traders) is the lightest case, but Deribit and Bybit still restrict it to personal or non-commercial use: a firm desk needs a data agreement with each venue it prices from.
2. Showing venue quotes to clients is redistribution. Until a licence covers it, the client site must not show venue bid, ask, sizes or venue names; it may show the desk's own executable prices and theoretical values (derived data still falls under Deribit's definition, which needs its licence).
3. The usual path is a licensed aggregator (Kaiko, Tardis.dev, Amberdata, CoinAPI) with a redistribution licence for the venues it covers, or direct agreements with Deribit, OKX and Bybit, which carry most of the option volume.
4. FRED needs no change: cite the source on the parameters view.

## Actions

| Action | Owner | Status |
|---|---|---|
| Counsel confirms this reading | Owner of the platform | Open |
| Choose direct venue agreements or one aggregator with redistribution rights | Owner | Open (needs budget) |
| Client site hides venue quotes until a licence covers redistribution (a client audience measure filter in the gateway, like the desk-only measures) | Engineering | Ready once decided |
| MSD (rate curves) and LPS connections | Owner | Waits for access to those systems |

Sources: [Deribit membership terms](https://support.deribit.com/hc/en-us/articles/25944532191645-Deribit-Exchange-Membership-Terms-Deribit-FZE), [Deribit terms update](https://insights.deribit.com/exchange-updates/deribit-updates-terms-of-service-as-of-29-january-2021/), [OKX API Agreement](https://www.okx.com/en-us/help/okx-api-agreement), [Bybit API Terms](https://bybit.nl/en/help-center/article/API-Terms), [Binance developer forum](https://dev.binance.vision/t/public-rest-api-for-commercial-use-case/23067), [Binance Vision terms](https://data.binance.vision/Binance_Vision-Terms_of_Use.pdf), [Coinbase Market Data Terms](https://www.coinbase.com/legal/market_data), [Coinbase market data partners](https://www.coinbase.com/institutional/market-data), [FRED API terms](https://fred.stlouisfed.org/docs/api/terms_of_use.html), [FRED legal notices](https://fred.stlouisfed.org/legal/terms_of_use.html).
