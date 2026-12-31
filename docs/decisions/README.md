# Architecture decisions

One decision per file: the context, the decision, what it costs. A superseded decision stays, marked "superseded by".

| No. | Decision | Status |
|---|---|---|
| [0001](0001-keep-argo-cd.md) | Keep Argo CD to deliver the workstation and the environments | Accepted |
| [0002](0002-positions-in-a-dedicated-service.md) | Desk positions in a dedicated context and service | Accepted |
| [0003](0003-monitoring-on-demand-on-the-workstation.md) | Monitoring off by default on the workstation, on demand | Accepted |
| [0004](0004-request-for-stream-state-in-valkey.md) | Request for stream state in Orleans grain storage on Valkey | Accepted |
| [0005](0005-rate-limits-per-pod.md) | Gateway rate limits held per pod | Accepted |
| [0006](0006-black-76-through-the-market-carry.md) | Black-76 through the market carry, without a second model | Accepted |
| [0007](0007-dagger-integration-tests-on-the-workstation.md) | Dagger integration tests on the workstation through a temporary Podman TCP API | Accepted |
| [0008](0008-podman-machine-at-12-gb.md) | Podman machine at 12 GB on a 16 GB Mac | Accepted |
| [0009](0009-messagepack-for-market-data-topics.md) | MessagePack for market data topics, JSON for business events | Accepted |
| [0010](0010-request-for-stream-journal.md) | Requests for stream journaled with Orleans Journaling on Valkey | Accepted |
| [0011](0011-desk-model-context-in-the-gateway.md) | Read-only Model Context Protocol endpoint in the gateway | Accepted |
| [0012](0012-feeder-pairs-share-venue-feeds.md) | Feeder pairs share the venue feeds, the first to finish its round takes | Accepted |
| [0013](0013-market-data-edge-before-the-datacenter-link.md) | Feeder pairs forward one copy across the datacenter link, each covering the other | Accepted |
| [0014](0014-event-hubs-through-its-kafka-endpoint.md) | Event Hubs is a transport, reached through its Kafka endpoint | Accepted |
| [0015](0015-native-aot-feeder.md) | The market data feeder is compiled with Native AOT | Accepted |
| [0016](0016-volatility-surface-in-shadow.md) | An arbitrage-free volatility surface, computed in shadow before it values | Accepted |
| [0017](0017-vex-states-never-suppresses.md) | VEX states what we know of each vulnerability; it never silences a scan | Accepted |
| [0018](0018-continuous-profiling-on-demand.md) | Continuous profiling with Pyroscope, on demand | Accepted |
| [0019](0019-desk-forces-pricing-parameters.md) | The market supplies volatility and carry unless the desk forces its parameters | Accepted |
| [0020](0020-quotes-carry-their-pricing-and-a-volatility-shift.md) | Every executable quote carries what it was priced with; a trader shifts the volatility of one request | Accepted |
| [0021](0021-forward-curve-from-venue-futures.md) | Forward curve from the futures the venues quote with their options | Accepted |
| [0022](0022-desk-fair-price-from-volatility-marks.md) | The desk fair price is the market smile shifted by the desk's volatility marks | Accepted |
| [0023](0023-ci-matrix-within-free-minutes.md) | CI runs one job per check group, only for what a change can break | Accepted |
| [0024](0024-service-images-on-our-own-chiseled-base.md) | Service images run on a chiseled base we build ourselves | Accepted |
| [0025](0025-semantic-versions-released-by-release-please.md) | One semantic version for the platform, released by release-please | Accepted |
| [0026](0026-windows-runs-the-linux-workstation-in-wsl.md) | Windows runs the Linux workstation inside WSL 2 | Accepted |
| [0027](0027-desk-greek-limits-on-the-booked-exposure.md) | The desk refuses trades beyond its net delta and vega, measured on what it booked | Accepted |
| [0028](0028-the-engine-values-a-shifted-request-exactly.md) | The engine values a shifted request exactly | Accepted |
| [0029](0029-exit-plan-from-alpha-orleans-journaling.md) | Exit plan from the alpha Orleans Journaling package | Accepted |
| [0030](0030-client-site-and-trader-cockpit.md) | A client site and a trader cockpit | Accepted |
| [0031](0031-unlisted-options-valued-on-the-surface.md) | Unlisted options valued on the surface, for the desk only | Accepted |
| [0032](0032-azure-target-aks-declared-like-the-workstation.md) | Azure target: AKS declared like the workstation, managed data, feeders on premises | Accepted |
| [0033](0033-one-trader-agent-per-trader-in-our-own-host.md) | One trader agent per trader, run in our own host | Accepted |
| [0034](0034-quoting-runs-in-the-pricing-silo.md) | Quoting runs in the pricing silo until a measurement says otherwise | Accepted |
| [0035](0035-expired-positions-settle-at-the-deribit-delivery-price.md) | Expired positions settle at the Deribit delivery price | Accepted |
| [0036](0036-the-listed-chain-event-stays-without-a-consumer.md) | The listed chain event stays, without a consumer | Accepted |
| [0037](0037-workspaces-of-free-widgets-per-user.md) | Named workspaces of freely placed widgets, per user | Accepted |
| [0038](0038-mark-out-sampled-by-the-request-and-kept-in-the-history.md) | Mark-out sampled by the request, kept in the request history | Accepted |
| [0039](0039-inventory-skew-applied-by-the-rules-off-by-default.md) | Inventory skew applied by the automatic pricing rules, off by default | Accepted |
| [0040](0040-the-desk-halts-when-no-trader-is-present.md) | The desk halts when no trader is present | Accepted |
| [0041](0041-a-refused-hit-offers-the-part-the-desk-accepts.md) | A refused hit offers the part the desk accepts | Accepted |
| [0042](0042-desk-hedges-go-to-a-simulated-venue.md) | Desk hedges go to a simulated venue | Accepted |
| [0043](0043-main-runs-the-tests-the-night-runs-the-rest.md) | Main runs the tests after a merge, the night runs the rest | Accepted |
| [0044](0044-platform-images-reused-by-their-content.md) | The platform check reuses images by their content | Accepted |
| [0045](0045-a-package-hedges-its-delta-on-the-trade.md) | A package hedges its delta on the trade, never on a venue | Accepted |
| [0046](0046-execution-quality-against-the-screen-for-licensed-sites.md) | Execution quality against the screen, shown to licensed sites only | Accepted |
| [0047](0047-the-component-kit-lives-in-storybook.md) | The component kit lives in Storybook | Accepted |
| [0048](0048-the-project-site-is-astro-starlight.md) | The project site is Astro Starlight, built from the docs and the CI reports | Accepted |
| [0049](0049-end-to-end-scenarios-run-on-a-simulated-market-that-is-a-function-of-time.md) | End-to-end scenarios run on a simulated market that is a function of time | Accepted |
| [0050](0050-the-desk-is-three-npm-workspaces-built-as-one.md) | The desk is three npm workspaces, built as one | Accepted |
| [0051](0051-views-and-chains-have-addresses-through-wouter.md) | Views and chains have addresses, through wouter | Accepted |
| [0052](0052-a-hedge-worked-over-time-is-a-parent-order-grain.md) | A hedge worked over time is a parent order grain beside the desk | Accepted |
| [0053](0053-the-market-is-kept-in-a-market-history-context-on-timescaledb.md) | The market is kept, in a market history context on TimescaleDB | Accepted |
| [0054](0054-the-market-history-is-archived-in-parquet.md) | The market history is archived and replayed in Parquet | Accepted |
| [0055](0055-venue-trades-are-published-as-traded-volume-per-second.md) | Venue trades are published as traded volume per second | Accepted |
| [0056](0056-the-desktop-cockpit-is-a-tauri-shell-around-the-web-cockpit.md) | The desktop cockpit is a Tauri shell around the web cockpit | Accepted |
| [0057](0057-a-recorded-day-is-replayed-through-the-pricing-entities.md) | A recorded day is replayed through the pricing entities, not through the grains | Accepted |
| [0058](0058-the-desk-follows-the-news-in-a-market-news-context.md) | The desk follows the news in a market news context | Accepted |
| [0059](0059-backtests-run-in-a-service-of-their-own.md) | Backtests run in a stateless service of their own, not in a replay silo | Proposed |
| [0060](0060-an-option-expires-at-the-time-of-its-product.md) | An option expires at the time of its product | Accepted |
| [0061](0061-index-options-are-read-from-alpaca-for-personal-use.md) | Index options are read from Alpaca, for personal use, once a key is given | Accepted |
| [0062](0062-desk-analysis-groups-with-tanstack-table.md) | The desk groups its analysis with TanStack Table, not Perspective | Accepted |
| [0063](0063-perspective-explores-in-an-isolated-frame.md) | Perspective explores freely in an isolated frame | Accepted |
| [0064](0064-a-backtest-replays-the-chain-in-its-own-process.md) | A backtest replays the chain in its own process, through a port of Pricing | Proposed |
| [0065](0065-several-days-of-pricing-rules-are-studied-in-the-background.md) | Several days of pricing rules are studied in the background, a day at a time | Proposed |
| [0066](0066-the-desk-is-revalued-under-market-shocks.md) | The desk is revalued under market shocks, not only measured by its greeks | Accepted |
| [0067](0067-the-desk-limits-its-worst-stress-loss.md) | The desk refuses a trade that takes its worst stress loss beyond a limit | Accepted |
| [0068](0068-the-desk-is-proposed-the-hedge-that-reduces-its-worst-loss.md) | The desk is proposed the hedge that reduces its worst stress loss the most | Accepted |
| [0069](0069-the-value-at-risk-replays-the-days-the-market-had.md) | The value at risk replays the days the market really had | Accepted |
| [0070](0070-the-desk-replays-past-crises.md) | The desk replays past crises on the book of today | Accepted |
| [0071](0071-the-vega-of-each-expiry-is-limited.md) | The vega of each expiry is limited | Accepted |
| [0072](0072-a-near-expiry-that-a-delta-hedge-cannot-cover-is-flagged.md) | A near expiry that a delta hedge cannot cover is flagged | Accepted |
| [0073](0073-the-product-is-named-mint.md) | The product is named MINT | Accepted |
| [0074](0074-a-hedge-is-filled-on-the-public-order-books.md) | A hedge is filled on the public order books, its fees shown apart | Accepted |
| [0075](0075-the-profit-of-a-client-counts-the-market-and-the-hedge.md) | The profit of a client counts the market and the hedge | Accepted |
| [0076](0076-the-result-of-the-desk-is-computed-from-its-trades-and-the-market-history.md) | The result of the desk is computed from its trades and the market history | Accepted |
| [0077](0077-a-client-program-trades-through-an-api-of-the-client-gateway.md) | A client program trades through an API of the client gateway | Accepted |
| [0078](0078-the-decision-log-is-archived-where-nobody-can-change-it.md) | The decision log is archived where nobody can change it | Proposed |
| [0079](0079-two-traders-raise-a-limit-until-the-end-of-the-day.md) | Two traders raise a limit of the desk until the end of the day | Accepted |
| [0080](0080-the-gateway-image-reconciles-the-desk-identity-in-keycloak.md) | The gateway image reconciles the desk identity in Keycloak | Accepted |
| [0081](0081-the-desk-watches-the-pegs-of-the-stablecoins.md) | The desk watches the pegs of the stablecoins | Accepted |
| [0082](0082-a-ledger-of-a-simulated-dollar-token.md) | A ledger of a simulated dollar token | Accepted |
| [0083](0083-an-option-is-delivered-against-its-premium.md) | An option is delivered against its premium, in one transaction | Accepted |
| [0084](0084-the-result-of-an-expired-option-is-paid-in-tokens.md) | The result of an expired option is paid in tokens | Accepted |
| [0085](0085-nothing-settles-while-the-reference-stablecoin-is-off-its-peg.md) | Nothing settles while the reference stablecoin is off its peg | Accepted |
| [0086](0086-a-client-who-sells-options-pledges-tokens.md) | A client who sells options pledges tokens | Accepted |
| [0087](0087-two-people-issue-tokens-and-one-freezes-an-account.md) | Two people issue tokens, one is enough to freeze an account | Accepted |
| [0088](0088-a-hedge-is-routed-over-six-venues-tether-in-dollars.md) | A hedge is routed over six venues, tether counted in dollars | Accepted |
| [0089](0089-a-hedge-follows-the-order-it-sends-to-each-venue.md) | A hedge follows the order it sends to each venue | Accepted |
| [0090](0090-a-resting-hedge-is-split-over-the-venues.md) | A resting hedge is split over the venues and pays maker fees | Accepted |
| [0091](0091-an-option-is-routed-over-the-venues-that-list-it.md) | An option is routed over the venues that list it | Accepted |
| [0092](0092-the-desk-sees-what-the-router-did.md) | The desk sees what the router did | Accepted |
| [0093](0093-a-simulated-market-has-simulated-order-books.md) | A simulated market has simulated order books | Accepted |
| [0094](0094-the-dollar-tick-of-an-option-keeps-still.md) | The dollar tick of an option keeps still while the spot barely moves | Accepted |
| [0095](0095-the-result-of-the-day-counts-the-hedges.md) | The result of the day counts the hedges | Accepted |
| [0096](0096-programs-trade-packages-and-have-orders-worked-over-time.md) | Programs trade packages and have orders worked over time | Accepted |
| [0097](0097-rabbitmq-is-one-more-transport.md) | RabbitMQ is one more transport | Accepted |
| [0098](0098-callers-from-outside-the-platform-join-the-mesh.md) | Callers from outside the platform join the mesh | Accepted |
| [0099](0099-quoting-may-have-its-own-silos.md) | Quoting may have its own silos | Accepted |
| [0100](0100-the-token-is-copied-on-a-test-network.md) | The token is copied on a test network | Accepted |
| [0101](0101-kargo-proposes-production-what-staging-has-proven.md) | Kargo proposes to production what staging has proven | Accepted |
| [0102](0102-the-desk-stays-one-grain.md) | The desk stays one grain | Accepted |
| [0103](0103-one-trading-station-and-a-client-site-around-a-curve.md) | One trading station, and a client site around a curve | Accepted |
| [0104](0104-sloth-writes-the-rules-of-the-objectives.md) | Sloth writes the rules of the service objectives | Accepted, on trial |
