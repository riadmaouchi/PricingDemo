# Changelog

## [0.6.0](https://github.com/riadmaouchi/PricingDemo/compare/v0.5.0...v0.6.0) (2026-12-25)


### Features

* **ci:** the project pages become a site of the platform, its guides, decisions, rules and quality ([#442](https://github.com/riadmaouchi/PricingDemo/issues/442)) ([625c8bd](https://github.com/riadmaouchi/PricingDemo/commit/625c8bd69441c3420560a2abd062b889df91e62d))
* **deploy:** a read-only PostgreSQL client per database behind a chart switch ([#268](https://github.com/riadmaouchi/PricingDemo/issues/268)) ([4638f13](https://github.com/riadmaouchi/PricingDemo/commit/4638f134eebfd5141ef011b46fa4567e22e44d90))
* **deploy:** a simulated market for the whole platform behind one chart value ([#296](https://github.com/riadmaouchi/PricingDemo/issues/296)) ([7a9f121](https://github.com/riadmaouchi/PricingDemo/commit/7a9f121035ff6703d058a5fbab63e55574cb8c64))
* **deploy:** abort a canary whose service answers errors or slows down ([#279](https://github.com/riadmaouchi/PricingDemo/issues/279)) ([4554926](https://github.com/riadmaouchi/PricingDemo/commit/455492675f8ddcf1297391db860c33c93d5aaad3))
* **deploy:** admit only images signed by the release job ([#274](https://github.com/riadmaouchi/PricingDemo/issues/274)) ([de89d95](https://github.com/riadmaouchi/PricingDemo/commit/de89d9566fa990f921a696f1fc6a0125e63c5909))
* **deploy:** azure monitor keeps the metrics, traces and logs of the platform ([#537](https://github.com/riadmaouchi/PricingDemo/issues/537)) ([d2c4bf2](https://github.com/riadmaouchi/PricingDemo/commit/d2c4bf290668c0651182d596ebc82d0763b93c6e))
* **deploy:** front door and its firewall stand before the platform on azure ([#536](https://github.com/riadmaouchi/PricingDemo/issues/536)) ([3465120](https://github.com/riadmaouchi/PricingDemo/commit/34651200cc92b92b3dcb6fd0d0d14024c05afefe))
* **deploy:** give each messaging client the JetStream API of its own streams only ([#233](https://github.com/riadmaouchi/PricingDemo/issues/233)) ([30c7860](https://github.com/riadmaouchi/PricingDemo/commit/30c78603c0048f5789d1f8ba5bcacf40b5bc56fa))
* **deploy:** the azure foundations are declared and the platform can run on them ([#529](https://github.com/riadmaouchi/PricingDemo/issues/529)) ([bc24b77](https://github.com/riadmaouchi/PricingDemo/commit/bc24b77cce75c2323ea4dfc1de76c50b69a666c7))
* **deploy:** the backtester reaches the recorded requests, the listed chains and the parameters ([#602](https://github.com/riadmaouchi/PricingDemo/issues/602)) ([c77aecd](https://github.com/riadmaouchi/PricingDemo/commit/c77aecd9f44a826f1e46c0fb8c69a2dd0160f035))
* **deploy:** the feeders on premises publish to azure through a private link ([#539](https://github.com/riadmaouchi/PricingDemo/issues/539)) ([68fea49](https://github.com/riadmaouchi/PricingDemo/commit/68fea49a39b1f7613b9dab86800c3897bf4a863b))
* **deploy:** the market history keeps 30 days on the workstation and 400 elsewhere ([#497](https://github.com/riadmaouchi/PricingDemo/issues/497)) ([31321c3](https://github.com/riadmaouchi/PricingDemo/commit/31321c3bb5b87d225f2387c8646be4c361d6eb40))
* **deploy:** the market history recorder runs on the platform with its timescaledb database ([#485](https://github.com/riadmaouchi/PricingDemo/issues/485)) ([3ad8635](https://github.com/riadmaouchi/PricingDemo/commit/3ad863540fc1fb958f906ab5d2b05667c9121fe3))
* **deploy:** the pricing engine reads the market history over grpc on the platform ([#495](https://github.com/riadmaouchi/PricingDemo/issues/495)) ([509acde](https://github.com/riadmaouchi/PricingDemo/commit/509acde4b4308d95abdc5ca0cb6abd75dfd8398c))
* **deploy:** the workstation testing tools open both Valkeys and the Redpanda broker ([#280](https://github.com/riadmaouchi/PricingDemo/issues/280)) ([a4a3e7b](https://github.com/riadmaouchi/PricingDemo/commit/a4a3e7b229e53095784a1e5043b4f316bca8fdba))
* **deploy:** traders and clients sign in with entra id on azure ([#541](https://github.com/riadmaouchi/PricingDemo/issues/541)) ([068df95](https://github.com/riadmaouchi/PricingDemo/commit/068df95ccd585f2c50d0265a2ab8750d22021c93))
* **deploy:** verify every Argo CD sync with the readiness smoke test ([#270](https://github.com/riadmaouchi/PricingDemo/issues/270)) ([8298390](https://github.com/riadmaouchi/PricingDemo/commit/82983902a82d71efe44bde8894658bb099115967))
* **desk:** a chain opens centred on the strike at the money ([#407](https://github.com/riadmaouchi/PricingDemo/issues/407)) ([8547108](https://github.com/riadmaouchi/PricingDemo/commit/8547108ef5f64eb062a350f567354976d981be24))
* **desk:** a client asks for a price in words and the ticket opens on the option understood ([#452](https://github.com/riadmaouchi/PricingDemo/issues/452)) ([b359c1e](https://github.com/riadmaouchi/PricingDemo/commit/b359c1e90dcca9d28ee29a23407259a2dcde3166))
* **desk:** a client closes a position in one action from the portfolio ([#339](https://github.com/riadmaouchi/PricingDemo/issues/339)) ([a0289bd](https://github.com/riadmaouchi/PricingDemo/commit/a0289bdb5837c9b64c4beada14ba2d87cdd0d615))
* **desk:** a client holds the price button to trade, so a stray click never trades ([#369](https://github.com/riadmaouchi/PricingDemo/issues/369)) ([fce6ab6](https://github.com/riadmaouchi/PricingDemo/commit/fce6ab6a6afe87bd5f4cef9241f48a15507e257c))
* **desk:** a client is notified by the browser of its price, trade and request end while the tab is hidden ([#370](https://github.com/riadmaouchi/PricingDemo/issues/370)) ([9d96829](https://github.com/riadmaouchi/PricingDemo/commit/9d968292a24d0426c09d653ae695aea7435dccf0))
* **desk:** a client is warned the day before a position expires ([#382](https://github.com/riadmaouchi/PricingDemo/issues/382)) ([a8089b7](https://github.com/riadmaouchi/PricingDemo/commit/a8089b767a24cbc5965b39f7c09da8b6f6fc3df0))
* **desk:** a client rolls a position to the next expiry in one action from the portfolio ([#361](https://github.com/riadmaouchi/PricingDemo/issues/361)) ([5844e76](https://github.com/riadmaouchi/PricingDemo/commit/5844e764a25017a49af701e62772a73e6ffd6981))
* **desk:** a client sees the at-the-money volatility of the nearest expiries ([#420](https://github.com/riadmaouchi/PricingDemo/issues/420)) ([dae61e2](https://github.com/riadmaouchi/PricingDemo/commit/dae61e2fc0eec2a705306baf645a43942cb47707))
* **desk:** a client starts with a trade and a portfolio workspace ([#397](https://github.com/riadmaouchi/PricingDemo/issues/397)) ([0938c00](https://github.com/riadmaouchi/PricingDemo/commit/0938c006f5d54f8cc042b1586ac040eac21a209e))
* **desk:** a first-time client is guided through the trade page once, and a glossary explains the words of options ([#379](https://github.com/riadmaouchi/PricingDemo/issues/379)) ([175e1e5](https://github.com/riadmaouchi/PricingDemo/commit/175e1e5fff89d6bfbe89ff9b232579ca0f9706af))
* **desk:** a preset pass reason reaches the client in the client's language ([#368](https://github.com/riadmaouchi/PricingDemo/issues/368)) ([2760076](https://github.com/riadmaouchi/PricingDemo/commit/2760076577774ada803961f86b7a6e265139095e))
* **desk:** a request arriving while the cockpit is hidden raises a browser notification ([#346](https://github.com/riadmaouchi/PricingDemo/issues/346)) ([22d7335](https://github.com/riadmaouchi/PricingDemo/commit/22d733592b7c447acd942f92faabe9e7421d6e9d))
* **desk:** a request shows the exposure each side of the client would leave the desk with ([#243](https://github.com/riadmaouchi/PricingDemo/issues/243)) ([d7dd7bc](https://github.com/riadmaouchi/PricingDemo/commit/d7dd7bca05b16e514cc1baeb1031a470ba709ee6))
* **desk:** a risk strip shows the desk exposure against its limits above every view ([#240](https://github.com/riadmaouchi/PricingDemo/issues/240)) ([7567581](https://github.com/riadmaouchi/PricingDemo/commit/75675819f9cdde95ae04386ed461504df2e31902))
* **desk:** a smile widget in the workspaces ([#299](https://github.com/riadmaouchi/PricingDemo/issues/299)) ([b2d4745](https://github.com/riadmaouchi/PricingDemo/commit/b2d47458b9e11145b08bb4e9fd088163212d7df5))
* **desk:** a trader keeps a window of the desktop cockpit above the others ([c1b41b1](https://github.com/riadmaouchi/PricingDemo/commit/c1b41b1fdc770971dc28112766e4e91bc27e8dc9))
* **desk:** a trader puts a view beside the chain and keeps that layout ([#265](https://github.com/riadmaouchi/PricingDemo/issues/265)) ([4786829](https://github.com/riadmaouchi/PricingDemo/commit/4786829b645a4725b302786c7dec229863d5e0c8))
* **desk:** a trader puts any view in a window of its own ([c1b41b1](https://github.com/riadmaouchi/PricingDemo/commit/c1b41b1fdc770971dc28112766e4e91bc27e8dc9))
* **desk:** a trader works a hedge as a share of the traded volume from the risk strip ([#521](https://github.com/riadmaouchi/PricingDemo/issues/521)) ([88a719a](https://github.com/riadmaouchi/PricingDemo/commit/88a719a2b8e4673983cd858d6ef20e1720f7075e))
* **desk:** a workspace goes back to its starting layout in one click ([#400](https://github.com/riadmaouchi/PricingDemo/issues/400)) ([f8292cb](https://github.com/riadmaouchi/PricingDemo/commit/f8292cbb92c86b18474d32a796b2d9122fa43394))
* **desk:** a workspace takes the whole screen from its bar ([#417](https://github.com/riadmaouchi/PricingDemo/issues/417)) ([40a26bb](https://github.com/riadmaouchi/PricingDemo/commit/40a26bbf10129faf3a1e1d57b8af0eeaafe0a2a0))
* **desk:** an empty activity says what will appear and offers the next step ([#328](https://github.com/riadmaouchi/PricingDemo/issues/328)) ([c03bf25](https://github.com/riadmaouchi/PricingDemo/commit/c03bf255a59b75dbd6563194413509b79d63870d))
* **desk:** an option carries the same name in the blotter, the positions and the trades ([#322](https://github.com/riadmaouchi/PricingDemo/issues/322)) ([1457ea3](https://github.com/riadmaouchi/PricingDemo/commit/1457ea38cd3d8451c606ece37b955a1c4a1b5ae1))
* **desk:** clients arrange their own workspaces too ([#300](https://github.com/riadmaouchi/PricingDemo/issues/300)) ([6d2dc67](https://github.com/riadmaouchi/PricingDemo/commit/6d2dc67b2cb4f219d88040db6fcdd78d39fb92f7))
* **desk:** clients work an order over time and the cockpit steers every client's ([#512](https://github.com/riadmaouchi/PricingDemo/issues/512)) ([43a5b21](https://github.com/riadmaouchi/PricingDemo/commit/43a5b21a7c9f72ec718f540eac6159dcba65eb23))
* **desk:** cockpit headers carry no help sentence, the keys live in the ? sheet ([#443](https://github.com/riadmaouchi/PricingDemo/issues/443)) ([1b2d02c](https://github.com/riadmaouchi/PricingDemo/commit/1b2d02cfb458681328aeeaccb2711e920e53d98f))
* **desk:** each release carries the installers of the desktop cockpit ([#584](https://github.com/riadmaouchi/PricingDemo/issues/584)) ([dc4a9fb](https://github.com/riadmaouchi/PricingDemo/commit/dc4a9fb372f1ff4ec61858ab3809fb9e5244e78e))
* **desk:** each strategy preset shows the shape of its payoff ([#422](https://github.com/riadmaouchi/PricingDemo/issues/422)) ([bb41424](https://github.com/riadmaouchi/PricingDemo/commit/bb414248c0761173e5a20614df9030cd0ca1248f))
* **desk:** every spacing of the desk sits on a 4 px grid ([#434](https://github.com/riadmaouchi/PricingDemo/issues/434)) ([6c04014](https://github.com/riadmaouchi/PricingDemo/commit/6c04014f8097a5b477f21ecfd4fb631e019e63f3))
* **desk:** every user keeps their chain columns on the gateway ([#266](https://github.com/riadmaouchi/PricingDemo/issues/266)) ([6d6b4e8](https://github.com/riadmaouchi/PricingDemo/commit/6d6b4e8976dea5283ed8e83a1d8a9aef096024ec))
* **desk:** every view of the cockpit and the client site has its address ([#499](https://github.com/riadmaouchi/PricingDemo/issues/499)) ([302a8bf](https://github.com/riadmaouchi/PricingDemo/commit/302a8bf94402c203a59cf2345a02f1223bbaf8e6))
* **desk:** filter my trades by outcome and export them as CSV ([#227](https://github.com/riadmaouchi/PricingDemo/issues/227)) ([9a765aa](https://github.com/riadmaouchi/PricingDemo/commit/9a765aa22b5399230d7d44c372c2ec8f4ca886bc))
* **desk:** force the parameters of one expiry from the parameters view ([#224](https://github.com/riadmaouchi/PricingDemo/issues/224)) ([df1e37d](https://github.com/riadmaouchi/PricingDemo/commit/df1e37d814aaf601a824afa74e7e56dadc180c63))
* **desk:** give clients a light chain around the money instead of the trader grid ([#226](https://github.com/riadmaouchi/PricingDemo/issues/226)) ([12dafac](https://github.com/riadmaouchi/PricingDemo/commit/12dafac55dda665d9b97992d5a17c03e00d71074))
* **desk:** go to any cockpit view from a command palette ([#230](https://github.com/riadmaouchi/PricingDemo/issues/230)) ([c0a5181](https://github.com/riadmaouchi/PricingDemo/commit/c0a51818a3bd7e47a71c2d0cb5b50f6f73cf50f9))
* **desk:** halt and resume quoting from the risk strip ([#244](https://github.com/riadmaouchi/PricingDemo/issues/244)) ([2625791](https://github.com/riadmaouchi/PricingDemo/commit/26257913e3a309bd20e59fa74efe955493e6e705))
* **desk:** large amounts read compact and times of the activity read as how long ago ([#385](https://github.com/riadmaouchi/PricingDemo/issues/385)) ([bfb84dd](https://github.com/riadmaouchi/PricingDemo/commit/bfb84ddcd65067bec93485ada1131579b50acd41))
* **desk:** layout, chain columns and favourites follow from tab to tab ([#286](https://github.com/riadmaouchi/PricingDemo/issues/286)) ([beed79b](https://github.com/riadmaouchi/PricingDemo/commit/beed79b2b1d74f98451687d05146daa6d8ae70e0))
* **desk:** move between requests and pull a price from the keyboard ([#225](https://github.com/riadmaouchi/PricingDemo/issues/225)) ([1bfcdea](https://github.com/riadmaouchi/PricingDemo/commit/1bfcdea87faad942aad52f0c9d137824c35c0151))
* **desk:** named workspaces of freely placed widgets ([#289](https://github.com/riadmaouchi/PricingDemo/issues/289)) ([d6045a0](https://github.com/riadmaouchi/PricingDemo/commit/d6045a0d6506b11ecadb34cc4b0814ae5df4f1dc))
* **desk:** on a phone a workspace stacks its widgets in reading order ([#406](https://github.com/riadmaouchi/PricingDemo/issues/406)) ([1b54de8](https://github.com/riadmaouchi/PricingDemo/commit/1b54de86faaa9cb0a96de24742c17f884e86e77e))
* **desk:** on a phone the client ticket rises as a sheet the client may collapse ([#396](https://github.com/riadmaouchi/PricingDemo/issues/396)) ([fe8286e](https://github.com/riadmaouchi/PricingDemo/commit/fe8286e054c9bd771a51391aca117b5afaf8ee01))
* **desk:** positions and parameters say what is missing, why and what to do while empty, loading or unavailable ([#395](https://github.com/riadmaouchi/PricingDemo/issues/395)) ([622f31d](https://github.com/riadmaouchi/PricingDemo/commit/622f31d0513ecb77ff282e5269c1e10a15805e59))
* **desk:** price keys in the blotter ([#254](https://github.com/riadmaouchi/PricingDemo/issues/254)) ([f5c4692](https://github.com/riadmaouchi/PricingDemo/commit/f5c469275506e5381b2e586a111e887ed5f7608e))
* **desk:** pricing sheets and the reference data say when the gateway does not answer ([#424](https://github.com/riadmaouchi/PricingDemo/issues/424)) ([9bb4b3c](https://github.com/riadmaouchi/PricingDemo/commit/9bb4b3c9f59cd6cf1b9e01825a5d2b1dc085a71d))
* **desk:** radii and elevation come from tokens, and a disabled control is drawn in a measured colour ([#437](https://github.com/riadmaouchi/PricingDemo/issues/437)) ([b92d843](https://github.com/riadmaouchi/PricingDemo/commit/b92d8432afbfd4d6721f05655ee17207fa6d075f))
* **desk:** requests settled today wait in a collapsed section of the inbox, found by client, option or status ([#445](https://github.com/riadmaouchi/PricingDemo/issues/445)) ([fd1ab2c](https://github.com/riadmaouchi/PricingDemo/commit/fd1ab2c13374ef6751d0bcbb7129a244dca98201))
* **desk:** show a card of the client next to each request ([#214](https://github.com/riadmaouchi/PricingDemo/issues/214)) ([177a5b1](https://github.com/riadmaouchi/PricingDemo/commit/177a5b10560de6132039b0d3f7bed09208db3079))
* **desk:** suggest the skew that works the desk position off ([#228](https://github.com/riadmaouchi/PricingDemo/issues/228)) ([42eddc4](https://github.com/riadmaouchi/PricingDemo/commit/42eddc4a4b7af8b1c7d9acc2b15e4d47d08e64c9))
* **desk:** tabs share the option chain hub through a shared worker ([#269](https://github.com/riadmaouchi/PricingDemo/issues/269)) ([694b1f8](https://github.com/riadmaouchi/PricingDemo/commit/694b1f81958c773ff2e44d0c07f7e7539e516346))
* **desk:** tell the client when its price arrives and how its request ended ([#218](https://github.com/riadmaouchi/PricingDemo/issues/218)) ([d2706b1](https://github.com/riadmaouchi/PricingDemo/commit/d2706b14705f4a66743c0a6b8d1c2d9f11e42360))
* **desk:** the assistant reads the economic calendar and the announcements of the venues ([#564](https://github.com/riadmaouchi/PricingDemo/issues/564)) ([e6ef9ed](https://github.com/riadmaouchi/PricingDemo/commit/e6ef9ed0402adb0bb0e7989093e99f40b1c3465c))
* **desk:** the book risk ladder is read under a volatility shock the trader picks ([#364](https://github.com/riadmaouchi/PricingDemo/issues/364)) ([f17078e](https://github.com/riadmaouchi/PricingDemo/commit/f17078eee9f0cb4c0c4d330b5d9c6558391a5602))
* **desk:** the chain draws the forward line between the strikes that surround it ([#451](https://github.com/riadmaouchi/PricingDemo/issues/451)) ([9f9bbeb](https://github.com/riadmaouchi/PricingDemo/commit/9f9bbebf3d0e0463e8e74c745143bd17a8a8b3e9))
* **desk:** the chain groups its columns in market, model and greeks, each folding to its essential column ([#446](https://github.com/riadmaouchi/PricingDemo/issues/446)) ([e8a9083](https://github.com/riadmaouchi/PricingDemo/commit/e8a9083a0bfb8b10906e2138d244096fa599869a))
* **desk:** the chain starts at the top, its tickers in the top line and its toolbar in the grid header ([#459](https://github.com/riadmaouchi/PricingDemo/issues/459)) ([e506455](https://github.com/riadmaouchi/PricingDemo/commit/e506455a42b0f9e3007400bb5a8b6f330342af3a))
* **desk:** the client card shows the desk mark-out of the client over seven days ([#355](https://github.com/riadmaouchi/PricingDemo/issues/355)) ([ac2ff24](https://github.com/riadmaouchi/PricingDemo/commit/ac2ff24f541db068db2acc4b001fc0b64479b5c5))
* **desk:** the client chain shows one side at a time on demand, marks the forward and says when a strike has no price ([#373](https://github.com/riadmaouchi/PricingDemo/issues/373)) ([b708404](https://github.com/riadmaouchi/PricingDemo/commit/b70840478ea3b5a49e69451eaced01db538b1014))
* **desk:** the client chain shows the delta and theta of each side on demand ([#344](https://github.com/riadmaouchi/PricingDemo/issues/344)) ([3afdee2](https://github.com/riadmaouchi/PricingDemo/commit/3afdee2c0f39ee10cb2cb59d163938052a4dcfd0))
* **desk:** the client chain shows the implied volatility of each side ([#309](https://github.com/riadmaouchi/PricingDemo/issues/309)) ([e7b7e99](https://github.com/riadmaouchi/PricingDemo/commit/e7b7e990bd2cde6b356e49e2903245b9dbdb028d))
* **desk:** the client chain shows the mark of each side and filters its strikes by delta ([#367](https://github.com/riadmaouchi/PricingDemo/issues/367)) ([b47a474](https://github.com/riadmaouchi/PricingDemo/commit/b47a47428c4f06460aee446981cdc2227d148eb5))
* **desk:** the client header keeps language, theme and sign-out in one account menu ([#327](https://github.com/riadmaouchi/PricingDemo/issues/327)) ([ee2c8e6](https://github.com/riadmaouchi/PricingDemo/commit/ee2c8e62f5b5ee31e47e121d79ce150e3f241bc9))
* **desk:** the client keeps a notification centre of its requests, with browser notifications on its own click ([#453](https://github.com/riadmaouchi/PricingDemo/issues/453)) ([4a20c4c](https://github.com/riadmaouchi/PricingDemo/commit/4a20c4c0251af0d4b5177836b341f8c0e1d12fe0))
* **desk:** the client portfolio estimates its result of the day ([#419](https://github.com/riadmaouchi/PricingDemo/issues/419)) ([4f03887](https://github.com/riadmaouchi/PricingDemo/commit/4f0388756fe1081fd56c1322e6822086dcb6cb03))
* **desk:** the client portfolio is a page of its own ([#403](https://github.com/riadmaouchi/PricingDemo/issues/403)) ([f75fed8](https://github.com/riadmaouchi/PricingDemo/commit/f75fed845e41d14b750da0fe74825c6f0488db58))
* **desk:** the client portfolio is marked live with its value, profit, delta and vega ([#338](https://github.com/riadmaouchi/PricingDemo/issues/338)) ([3a93915](https://github.com/riadmaouchi/PricingDemo/commit/3a9391563ce45524f1673a88764beef57a2126dd))
* **desk:** the client portfolio lays its expiries on a timeline ([#418](https://github.com/riadmaouchi/PricingDemo/issues/418)) ([55bb20f](https://github.com/riadmaouchi/PricingDemo/commit/55bb20f150701c0857a586d89a5927c9044d0a04))
* **desk:** the client reads its activity as a timeline of stories and asks again in one click ([#388](https://github.com/riadmaouchi/PricingDemo/issues/388)) ([84b7304](https://github.com/riadmaouchi/PricingDemo/commit/84b7304f927f255dfbd04198b17aa4d5c35d19ca))
* **desk:** the client receipt tells the executed price against the price clicked ([#349](https://github.com/riadmaouchi/PricingDemo/issues/349)) ([3bb89cc](https://github.com/riadmaouchi/PricingDemo/commit/3bb89cc9586147336b42e0e5ddb93e6bd508c214))
* **desk:** the client sees each market as a card that opens its trade page ([#387](https://github.com/riadmaouchi/PricingDemo/issues/387)) ([4395724](https://github.com/riadmaouchi/PricingDemo/commit/43957246bd37b0f328dab3a060b31ec979ebbe23))
* **desk:** the client sees each position as a card with its payoff and days left ([#425](https://github.com/riadmaouchi/PricingDemo/issues/425)) ([18e9002](https://github.com/riadmaouchi/PricingDemo/commit/18e900277a9e1b3ffb8f9f40813bfce3055098c8))
* **desk:** the client sees the underlying as a hero card with its change over 24 hours, its last day drawn and the at-the-money volatility ([#376](https://github.com/riadmaouchi/PricingDemo/issues/376)) ([e389632](https://github.com/riadmaouchi/PricingDemo/commit/e3896326fdfdcf1983ad36fee53eea42a80661a6))
* **desk:** the client sees what its portfolio would make or lose for a spot and volatility move ([#348](https://github.com/riadmaouchi/PricingDemo/issues/348)) ([d18ccb1](https://github.com/riadmaouchi/PricingDemo/commit/d18ccb1d2f3083a71a930949d795af8144f9935d))
* **desk:** the client ticket says in words what moves the value of a strategy ([#277](https://github.com/riadmaouchi/PricingDemo/issues/277)) ([7dd2514](https://github.com/riadmaouchi/PricingDemo/commit/7dd251469f0cba66391ed9edc1b5271eb6fb908e))
* **desk:** the client trades with the market of the underlying in view ([#341](https://github.com/riadmaouchi/PricingDemo/issues/341)) ([90a7150](https://github.com/riadmaouchi/PricingDemo/commit/90a7150e4496b9847975de635a06e2a9ad35b53d))
* **desk:** the client what-if lets time pass by the theta of each position ([#363](https://github.com/riadmaouchi/PricingDemo/issues/363)) ([476b68f](https://github.com/riadmaouchi/PricingDemo/commit/476b68f07a501d1fe4941f07b88e76ef4e84c833))
* **desk:** the cockpit and the client site say when a closed index opens ([#576](https://github.com/riadmaouchi/PricingDemo/issues/576)) ([da436c1](https://github.com/riadmaouchi/PricingDemo/commit/da436c1f9021a1328d4f8b5ace06259be1ff2a92))
* **desk:** the cockpit reaches its views from a left rail and keeps language, theme and sign-out in one account menu ([#375](https://github.com/riadmaouchi/PricingDemo/issues/375)) ([c3cd67c](https://github.com/riadmaouchi/PricingDemo/commit/c3cd67cb51dcf2291cbee85a3d89dd62b7c0e2be))
* **desk:** the cockpit shares its instrument with the other applications of the desk ([c1b41b1](https://github.com/riadmaouchi/PricingDemo/commit/c1b41b1fdc770971dc28112766e4e91bc27e8dc9))
* **desk:** the component kit is shown at /kit in development ([#399](https://github.com/riadmaouchi/PricingDemo/issues/399)) ([9628b6b](https://github.com/riadmaouchi/PricingDemo/commit/9628b6b3e3181d020163955b39759b022196e09e))
* **desk:** the component kit lives in Storybook, each story tested by axe in every theme ([#428](https://github.com/riadmaouchi/PricingDemo/issues/428)) ([c3a7b46](https://github.com/riadmaouchi/PricingDemo/commit/c3a7b469afb38e350b06fd23ab2cc68c6817502a))
* **desk:** the designed cockpit and client pages are the first workspaces, widgets resize by their edges ([#468](https://github.com/riadmaouchi/PricingDemo/issues/468)) ([d440dce](https://github.com/riadmaouchi/PricingDemo/commit/d440dcee058413a9f97cda694677792badcc5a41))
* **desk:** the designed portfolio page is a widget of the client workspaces, its default portfolio workspace ([#447](https://github.com/riadmaouchi/PricingDemo/issues/447)) ([d78a3fa](https://github.com/riadmaouchi/PricingDemo/commit/d78a3faa1db976049a93b4522d3f62fcfd8d828d))
* **desk:** the desk and the client site read the expiry time of each product ([#571](https://github.com/riadmaouchi/PricingDemo/issues/571)) ([9d35afb](https://github.com/riadmaouchi/PricingDemo/commit/9d35afb3cf05b7cc7c0d09638313b084555c47da))
* **desk:** the desk enables a control only when the request allows its action ([#501](https://github.com/riadmaouchi/PricingDemo/issues/501)) ([df6b0c5](https://github.com/riadmaouchi/PricingDemo/commit/df6b0c5e0e29098e7d3ed202ba104c7b2a363ad5))
* **desk:** the desk moves only for readers who did not ask for less motion ([#405](https://github.com/riadmaouchi/PricingDemo/issues/405)) ([f66157f](https://github.com/riadmaouchi/PricingDemo/commit/f66157fabd4707dc19ec28bf19b6ad0dda6480c0))
* **desk:** the desktop cockpit finds its windows again on the screens they were on ([#586](https://github.com/riadmaouchi/PricingDemo/issues/586)) ([25eb8b5](https://github.com/riadmaouchi/PricingDemo/commit/25eb8b59cd3f74df0a66e63957ca37e310ad6f00))
* **desk:** the desktop cockpit starts as a tauri shell with tested rules ([#518](https://github.com/riadmaouchi/PricingDemo/issues/518)) ([1442759](https://github.com/riadmaouchi/PricingDemo/commit/1442759f198bd5c5ecb5d72928bd0d70523d5523))
* **desk:** the desktop cockpit updates itself when it is closed ([#585](https://github.com/riadmaouchi/PricingDemo/issues/585)) ([aa5bbe0](https://github.com/riadmaouchi/PricingDemo/commit/aa5bbe0cbf4c62045cc227ef3db47f454ab224a2))
* **desk:** the desktop shell opens the cockpit of its desk host with the rules it was given ([#519](https://github.com/riadmaouchi/PricingDemo/issues/519)) ([5fad03f](https://github.com/riadmaouchi/PricingDemo/commit/5fad03faeb33a01f8895f20b0e2be7676efa2042))
* **desk:** the inbox keys are shown on the workbench buttons and in the shortcut sheet ([#404](https://github.com/riadmaouchi/PricingDemo/issues/404)) ([6eaaf36](https://github.com/riadmaouchi/PricingDemo/commit/6eaaf364303f07b9e37fe75f0d1b9a435e71c85e))
* **desk:** the inbox keys pull, resume and skew at once and go back on a refusal, as clicks do ([#432](https://github.com/riadmaouchi/PricingDemo/issues/432)) ([0e9402a](https://github.com/riadmaouchi/PricingDemo/commit/0e9402a3333ae83874d744a382564f153fb7b599))
* **desk:** the inbox moves on to the next open request once its selection settles, and three plan targets are measured end to end ([#469](https://github.com/riadmaouchi/PricingDemo/issues/469)) ([aa70656](https://github.com/riadmaouchi/PricingDemo/commit/aa70656276fa3508d734c0da9205ae8042a895ab))
* **desk:** the inbox names the tier of each client and how often it trades ([#391](https://github.com/riadmaouchi/PricingDemo/issues/391)) ([fe2d159](https://github.com/riadmaouchi/PricingDemo/commit/fe2d159264ed381ee02aed98c1e6ee04bab0d758))
* **desk:** the installed desktop cockpit reads its desk address from a settings file ([#583](https://github.com/riadmaouchi/PricingDemo/issues/583)) ([376c551](https://github.com/riadmaouchi/PricingDemo/commit/376c551a6211b0b7cb8ca4c7916910a3ec51d87e))
* **desk:** the markets view says the engine does not answer and when it tries again ([#402](https://github.com/riadmaouchi/PricingDemo/issues/402)) ([5a93890](https://github.com/riadmaouchi/PricingDemo/commit/5a93890117da9f590d7436212187971a000451fd))
* **desk:** the palette lists the open requests and opens the one picked in the inbox ([#415](https://github.com/riadmaouchi/PricingDemo/issues/415)) ([5bdad50](https://github.com/riadmaouchi/PricingDemo/commit/5bdad5040e9a1eb0423951f9cb5426ceec262a0f))
* **desk:** the palette opens any trading expiry of the underlying on screen ([#401](https://github.com/riadmaouchi/PricingDemo/issues/401)) ([f5adc10](https://github.com/riadmaouchi/PricingDemo/commit/f5adc1027eba2d7acfe1984b8633baebcaa3ff95))
* **desk:** the positions view ladders the risk of the whole book of an underlying ([#347](https://github.com/riadmaouchi/PricingDemo/issues/347)) ([84fb3d9](https://github.com/riadmaouchi/PricingDemo/commit/84fb3d9c0e2c11e9b25e8cbcfd4a24545bf97139))
* **desk:** the quote request hub is shared by every tab through the worker ([#278](https://github.com/riadmaouchi/PricingDemo/issues/278)) ([d32a389](https://github.com/riadmaouchi/PricingDemo/commit/d32a38933b114230ee315a6b4ca24740c6ecd8dd))
* **desk:** the request inbox separates what to answer from what is settled ([#329](https://github.com/riadmaouchi/PricingDemo/issues/329)) ([b0e5b17](https://github.com/riadmaouchi/PricingDemo/commit/b0e5b1741ca88af6e00f7c5ffc319751e0b0d6f6))
* **desk:** the risk strip proposes the delta hedge of each underlying ([#343](https://github.com/riadmaouchi/PricingDemo/issues/343)) ([ae7e74b](https://github.com/riadmaouchi/PricingDemo/commit/ae7e74b8880a5c470c20da9d1b14ffbc0d11ec4c))
* **desk:** the risk strip works a hedge over time and follows the hedge orders ([#510](https://github.com/riadmaouchi/PricingDemo/issues/510)) ([cf157cc](https://github.com/riadmaouchi/PricingDemo/commit/cf157cc956867ce45b17f04098bdf71ba1cf7705))
* **desk:** the smile is framed on the marks and the model, not on a wide wing quote ([#332](https://github.com/riadmaouchi/PricingDemo/issues/332)) ([f9a3589](https://github.com/riadmaouchi/PricingDemo/commit/f9a35895a6f902bcaca8769d7556b1e421dc389b))
* **desk:** the term structure sets the desk marks beside the market and opens the chain of an expiry ([#449](https://github.com/riadmaouchi/PricingDemo/issues/449)) ([2700d58](https://github.com/riadmaouchi/PricingDemo/commit/2700d58cab5523b3ad8bc3d82d515d95ed8f2bb1))
* **desk:** the ticket tells in plain words what the client pays, the most it can lose and where it profits ([#392](https://github.com/riadmaouchi/PricingDemo/issues/392)) ([5e910cd](https://github.com/riadmaouchi/PricingDemo/commit/5e910cdbeaadec8d893e69db02945bb368be5980))
* **desk:** the trader agent reads the desk and answers within its limits ([#542](https://github.com/riadmaouchi/PricingDemo/issues/542)) ([14c2f97](https://github.com/riadmaouchi/PricingDemo/commit/14c2f978c7be9ff20f6d34dddd8a946c67df83b6))
* **desk:** the trader agent streams its answers over http ([#543](https://github.com/riadmaouchi/PricingDemo/issues/543)) ([4296c67](https://github.com/riadmaouchi/PricingDemo/commit/4296c6722930edfadac6d0f63e8a7a72a4171e45))
* **desk:** the trader drags or keys my bid and ask on the price scale, and reads the exposure after the trade as bars against its limits ([#450](https://github.com/riadmaouchi/PricingDemo/issues/450)) ([c75070e](https://github.com/riadmaouchi/PricingDemo/commit/c75070e3c3c95a0d096e0a59e00aaef5a52b55be))
* **desk:** the trader edits the auto-pricing rules from the cockpit ([#246](https://github.com/riadmaouchi/PricingDemo/issues/246)) ([4fc84fb](https://github.com/riadmaouchi/PricingDemo/commit/4fc84fbc381b6555eb6acada168db224acede39f))
* **desk:** the trader goes anywhere from the palette or with G and a letter, and ? lists the shortcuts ([#377](https://github.com/riadmaouchi/PricingDemo/issues/377)) ([0a8cadd](https://github.com/riadmaouchi/PricingDemo/commit/0a8cadd5961a4cbbf05a719bcd54a4bb151cbcb2))
* **desk:** the trader is warned of a request about to expire and may keep the desk quiet ([#381](https://github.com/riadmaouchi/PricingDemo/issues/381)) ([90b8cb5](https://github.com/riadmaouchi/PricingDemo/commit/90b8cb53bb7ad0c35e80f9d3dfa162ca4a5bd128))
* **desk:** the trader is warned when a desk limit rises past 80 percent or beyond ([#365](https://github.com/riadmaouchi/PricingDemo/issues/365)) ([42e0dc3](https://github.com/riadmaouchi/PricingDemo/commit/42e0dc30b51766b1078cfa106a85b37b20219f82))
* **desk:** the trader may hear a chime when a request arrives ([#371](https://github.com/riadmaouchi/PricingDemo/issues/371)) ([4954203](https://github.com/riadmaouchi/PricingDemo/commit/4954203edf3894e9312b47e911227b594fbf58d1))
* **desk:** the trader sees the expiries of the book and the P&L explain as a waterfall ([#378](https://github.com/riadmaouchi/PricingDemo/issues/378)) ([934cf49](https://github.com/riadmaouchi/PricingDemo/commit/934cf49bc56fa40da846a9243350131808589d1f))
* **desk:** the trader sees the screen, its own prices and the desk fair on one scale in ticks ([#398](https://github.com/riadmaouchi/PricingDemo/issues/398)) ([7a150e3](https://github.com/riadmaouchi/PricingDemo/commit/7a150e366ed38cd12a9d7b7354afd11de048c8dd))
* **desk:** the trader's spread, skew, volatility and pull show at once and go back on a refusal ([#426](https://github.com/riadmaouchi/PricingDemo/issues/426)) ([f3be701](https://github.com/riadmaouchi/PricingDemo/commit/f3be701547c8583e9a42fcf2bafc212004cea4f6))
* **desk:** traders ask the desk assistant from a panel beside the chain ([#553](https://github.com/riadmaouchi/PricingDemo/issues/553)) ([ea89dd5](https://github.com/riadmaouchi/PricingDemo/commit/ea89dd50b1ac5d495aaf7d4c9c5adce0e9c669ab))
* **desk:** traders compare hedge settings on the recorded market below the parameters ([#561](https://github.com/riadmaouchi/PricingDemo/issues/561)) ([eb7f3a6](https://github.com/riadmaouchi/PricingDemo/commit/eb7f3a6ad6a7abd7021b3f48c5f2c6e9815e2275))
* **desk:** traders explore the settled requests freely in an isolated frame ([c1b41b1](https://github.com/riadmaouchi/PricingDemo/commit/c1b41b1fdc770971dc28112766e4e91bc27e8dc9))
* **desk:** traders follow the economic calendar and the venue announcements ([66a8930](https://github.com/riadmaouchi/PricingDemo/commit/66a8930fd2dd9926e687b3e0bd37218d437e5e22))
* **desk:** traders group the settled requests by client, underlying, expiry, strategy or outcome ([c1b41b1](https://github.com/riadmaouchi/PricingDemo/commit/c1b41b1fdc770971dc28112766e4e91bc27e8dc9))
* **gateway:** keep the named workspaces of every user ([#288](https://github.com/riadmaouchi/PricingDemo/issues/288)) ([b940d97](https://github.com/riadmaouchi/PricingDemo/commit/b940d976ab445449b9fd031bd2ccbec2833a1c0e))
* **gateway:** run the client site with its own gateway under Aspire ([#231](https://github.com/riadmaouchi/PricingDemo/issues/231)) ([d7c0d41](https://github.com/riadmaouchi/PricingDemo/commit/d7c0d41acbdfc0b680190a522d371334f06f9db8))
* **gateway:** share the request limits of a trader across gateway pods ([#232](https://github.com/riadmaouchi/PricingDemo/issues/232)) ([634844d](https://github.com/riadmaouchi/PricingDemo/commit/634844d1366fc77a80b22fc2d71359227813a225))
* **gateway:** traders can sign in with an identity provider that puts roles in the identity token ([#532](https://github.com/riadmaouchi/PricingDemo/issues/532)) ([52534bc](https://github.com/riadmaouchi/PricingDemo/commit/52534bc4a1a80a1e71222e00c698709191fa2aaa))
* **instruments:** a simulated venue lists deterministic option chains ([#291](https://github.com/riadmaouchi/PricingDemo/issues/291)) ([1342724](https://github.com/riadmaouchi/PricingDemo/commit/13427247135e01525c2a3f98ffd315d5e4990334))
* **instruments:** s&p 500 options are listed from alpaca and calibrated on the vix ([#574](https://github.com/riadmaouchi/PricingDemo/issues/574)) ([f9ac6e7](https://github.com/riadmaouchi/PricingDemo/commit/f9ac6e7073117c0ed0f5542ab3262830c87a61da))
* **market-data:** feeders publish the traded volume of each venue second ([#515](https://github.com/riadmaouchi/PricingDemo/issues/515)) ([3ce9774](https://github.com/riadmaouchi/PricingDemo/commit/3ce977457ac562db0b97c522335e4e14910e8906))
* **market-data:** the economic calendar is read from free official sources ([#547](https://github.com/riadmaouchi/PricingDemo/issues/547)) ([bb30632](https://github.com/riadmaouchi/PricingDemo/commit/bb306325461e730bb7b5da6ca2e6f4334c8e3f77))
* **market-data:** the feeder reads s&p 500 options from alpaca once its key is given ([#573](https://github.com/riadmaouchi/PricingDemo/issues/573)) ([77ee09c](https://github.com/riadmaouchi/PricingDemo/commit/77ee09c2ed7230815c3cca7e269fb3899f51cb3c))
* **market-data:** the market news service is deployed and read by traders through the gateway ([66a8930](https://github.com/riadmaouchi/PricingDemo/commit/66a8930fd2dd9926e687b3e0bd37218d437e5e22))
* **market-data:** the market news service keeps the calendar and the announcements and serves them to the desk ([#549](https://github.com/riadmaouchi/PricingDemo/issues/549)) ([d146a2c](https://github.com/riadmaouchi/PricingDemo/commit/d146a2c6cdc6d72c57f663c6541354d13584b08d))
* **market-data:** the simulated market trades the s&p 500 on the hours of new york ([#572](https://github.com/riadmaouchi/PricingDemo/issues/572)) ([765511a](https://github.com/riadmaouchi/PricingDemo/commit/765511afe3bf7bd1ad8d01a1aa27b35df7b1847b))
* **market-data:** the simulated venue quotes every option it lists ([#294](https://github.com/riadmaouchi/PricingDemo/issues/294)) ([e9ec999](https://github.com/riadmaouchi/PricingDemo/commit/e9ec999c0f8f39beec676f3a2ed5a4a246b6aa0e))
* **market-data:** the traded volume counts the trades of bybit and kraken ([#523](https://github.com/riadmaouchi/PricingDemo/issues/523)) ([a45acba](https://github.com/riadmaouchi/PricingDemo/commit/a45acba10f878d686d162701471396910500db5b))
* **market-data:** venue announcements that touch trading are read from deribit, okx and bybit ([#548](https://github.com/riadmaouchi/PricingDemo/issues/548)) ([34673cf](https://github.com/riadmaouchi/PricingDemo/commit/34673cf6845127c1ff4cbad98a5e1ce7596327c2))
* **market-history:** a finished day of option samples is exported once in parquet ([#508](https://github.com/riadmaouchi/PricingDemo/issues/508)) ([0906b90](https://github.com/riadmaouchi/PricingDemo/commit/0906b90d7007b8e274774d461daf0ec9dc6968af))
* **market-history:** a finished day of spot ticks is exported once in parquet ([#505](https://github.com/riadmaouchi/PricingDemo/issues/505)) ([d7051c8](https://github.com/riadmaouchi/PricingDemo/commit/d7051c8e0096cbdff0174418d109f45cf47b30e4))
* **market-history:** a recorder host keeps every spot tick and option sample the feeders publish ([#484](https://github.com/riadmaouchi/PricingDemo/issues/484)) ([cf5b150](https://github.com/riadmaouchi/PricingDemo/commit/cf5b150c40c0588dc9b4eb6322fb37ea0ebff0dd))
* **market-history:** option samples keep the sizes shown and the forward of the venue ([#526](https://github.com/riadmaouchi/PricingDemo/issues/526)) ([92fc1e8](https://github.com/riadmaouchi/PricingDemo/commit/92fc1e89fe2c21ca1de660fd73acb2eb39c14d99))
* **market-history:** the archive keeps the traded volume of each finished day ([#524](https://github.com/riadmaouchi/PricingDemo/issues/524)) ([8e6be48](https://github.com/riadmaouchi/PricingDemo/commit/8e6be4872dd0a0b555f693344d7c0f3010697d31))
* **market-history:** the engine reads the recorded ticks and the time-weighted price of a period over grpc ([#488](https://github.com/riadmaouchi/PricingDemo/issues/488)) ([a22ad08](https://github.com/riadmaouchi/PricingDemo/commit/a22ad08dcc108b9f20113e2a040b2b22247e7424))
* **market-history:** the history keeps the configured number of days, applied with the migration ([#486](https://github.com/riadmaouchi/PricingDemo/issues/486)) ([9c43490](https://github.com/riadmaouchi/PricingDemo/commit/9c43490bdd6db6f594576a7c4b6a2783a957c303))
* **market-history:** the market is recorded as it came, spot ticks and option samples per venue and second ([#483](https://github.com/riadmaouchi/PricingDemo/issues/483)) ([6ce5d18](https://github.com/riadmaouchi/PricingDemo/commit/6ce5d18f6ce7dc09b271b1aa6e24ceb7e4ef6516))
* **market-history:** the recorded quotes of an option chain are read over grpc ([#596](https://github.com/riadmaouchi/PricingDemo/issues/596)) ([7c2884d](https://github.com/riadmaouchi/PricingDemo/commit/7c2884d2d865f3e90729172088b7a751d9bb7c5f))
* **market-history:** the recorder archives every finished day in Parquet each night ([#513](https://github.com/riadmaouchi/PricingDemo/issues/513)) ([a168c95](https://github.com/riadmaouchi/PricingDemo/commit/a168c9592f90e5f53c4f9fc74a025b107e358b48))
* **market-history:** the recorder keeps the traded volume of each venue second ([#520](https://github.com/riadmaouchi/PricingDemo/issues/520)) ([d4ca551](https://github.com/riadmaouchi/PricingDemo/commit/d4ca551c5a89e05afdea99fdc341f9bd2efc1bb8))
* **parameters:** force the volatility or the carry of one expiry ([#221](https://github.com/riadmaouchi/PricingDemo/issues/221)) ([4232e9a](https://github.com/riadmaouchi/PricingDemo/commit/4232e9a2e68b48e07ae673e8919373e9ac67f478))
* **platform:** optional testing tools on Aspire ([#267](https://github.com/riadmaouchi/PricingDemo/issues/267)) ([f8da183](https://github.com/riadmaouchi/PricingDemo/commit/f8da18368f21f9fb2dab39e55fb21ff89e3b8967))
* **platform:** run the whole platform on a simulated market ([#295](https://github.com/riadmaouchi/PricingDemo/issues/295)) ([4baf98b](https://github.com/riadmaouchi/PricingDemo/commit/4baf98b548dab4b322cf44b4a51db50340ba81cd))
* **platform:** service objectives of the money path with burn-rate alerts ([#281](https://github.com/riadmaouchi/PricingDemo/issues/281)) ([3de100c](https://github.com/riadmaouchi/PricingDemo/commit/3de100c873d593c77731b68f846833a659f98046))
* **positions:** index options settle at the official close of their index ([#578](https://github.com/riadmaouchi/PricingDemo/issues/578)) ([ff179f8](https://github.com/riadmaouchi/PricingDemo/commit/ff179f8b1162ff3197f7213f66e6d450f4be5033))
* **positions:** positions, desk exposure and the simulator follow the expiry time of the product ([#570](https://github.com/riadmaouchi/PricingDemo/issues/570)) ([3face07](https://github.com/riadmaouchi/PricingDemo/commit/3face07ad0a6df2d413c7d492e1a84ff5084239e))
* **positions:** results and desk amounts count the units of a contract ([c1b41b1](https://github.com/riadmaouchi/PricingDemo/commit/c1b41b1fdc770971dc28112766e4e91bc27e8dc9))
* **positions:** settle expired positions at the delivery price ([#219](https://github.com/riadmaouchi/PricingDemo/issues/219)) ([87fda03](https://github.com/riadmaouchi/PricingDemo/commit/87fda034adcef0e7eaa8a3481f4c4245b5104863))
* **pricing:** a recorded market is replayed through the live pricing code ([#525](https://github.com/riadmaouchi/PricingDemo/issues/525)) ([0effadd](https://github.com/riadmaouchi/PricingDemo/commit/0effaddbff231a16a86337d6bcfe997ce9b9bed0))
* **pricing:** a recorded option chain is valued again as it was listed then ([#598](https://github.com/riadmaouchi/PricingDemo/issues/598)) ([ac86991](https://github.com/riadmaouchi/PricingDemo/commit/ac86991b3d799054e3175194cc471d10dbf31ea3))
* **pricing:** an option expires at the time of its product ([#569](https://github.com/riadmaouchi/PricingDemo/issues/569)) ([59f661a](https://github.com/riadmaouchi/PricingDemo/commit/59f661acb4e9c3994ae066e239a47de2f3d63eec))
* **pricing:** convert tether venues to dollars at the tether basis in the composite spot ([#236](https://github.com/riadmaouchi/PricingDemo/issues/236)) ([38e2f54](https://github.com/riadmaouchi/PricingDemo/commit/38e2f540790b134fa297219013555244e2fe710c))
* **pricing:** the trader reads the term structure of the at-the-money volatility with the 25-delta risk reversal and butterfly ([#383](https://github.com/riadmaouchi/PricingDemo/issues/383)) ([5773430](https://github.com/riadmaouchi/PricingDemo/commit/577343085322a963e025672dc6f695895852d864))
* **pricing:** the underlying keeps the traded volume of each venue second ([#516](https://github.com/riadmaouchi/PricingDemo/issues/516)) ([fc4aea3](https://github.com/riadmaouchi/PricingDemo/commit/fc4aea3ff17938149acce2168641109995691ba0))
* **quoting:** a client hedges the delta of an option or a package with a leg on the underlying, recorded on the trade ([#414](https://github.com/riadmaouchi/PricingDemo/issues/414)) ([d7809c2](https://github.com/riadmaouchi/PricingDemo/commit/d7809c283527785c6e0b588bdd3f22dcf855ded3))
* **quoting:** a client parent order is worked by a grain, one request for stream at a time, hit within the client's limit ([#493](https://github.com/riadmaouchi/PricingDemo/issues/493)) ([be93133](https://github.com/riadmaouchi/PricingDemo/commit/be931339825cd30d493d5e5e39dc79ea239b6712))
* **quoting:** a client parent order works a quantity over a duration as one request for stream at a time ([#490](https://github.com/riadmaouchi/PricingDemo/issues/490)) ([81071ae](https://github.com/riadmaouchi/PricingDemo/commit/81071aef23a605b5021ae6ca5d5fdad9ebc80116))
* **quoting:** a hedge is worked over time by a parent order grain that slices it through the desk ([#479](https://github.com/riadmaouchi/PricingDemo/issues/479)) ([0c54711](https://github.com/riadmaouchi/PricingDemo/commit/0c547112c80a1af1775fa0f832c6a8eac389e67c))
* **quoting:** a hedge rests at a limit and fills only when the venues trade through it ([#522](https://github.com/riadmaouchi/PricingDemo/issues/522)) ([2806c56](https://github.com/riadmaouchi/PricingDemo/commit/2806c563651234e62a48177af6a45d1fc7c8fc96))
* **quoting:** a hedge slice rests at its limit and an iceberg shows part of its size ([#491](https://github.com/riadmaouchi/PricingDemo/issues/491)) ([1c10e05](https://github.com/riadmaouchi/PricingDemo/commit/1c10e057750042ecafdee00dc7e91e66c02ac860))
* **quoting:** a hedge worked over time has its slicing schedule, twap, vwap or pov, and its execution benchmarks ([#478](https://github.com/riadmaouchi/PricingDemo/issues/478)) ([8c47d3f](https://github.com/riadmaouchi/PricingDemo/commit/8c47d3fdcdb1ee14cb8d2abb2076770a2774fde7))
* **quoting:** a hedge worked over time is backtested on a market by the code of the live order ([#489](https://github.com/riadmaouchi/PricingDemo/issues/489)) ([6b22472](https://github.com/riadmaouchi/PricingDemo/commit/6b2247263ef37b02239beef30753949e74269158))
* **quoting:** a hedge worked over time is backtested on the recorded spot ([#504](https://github.com/riadmaouchi/PricingDemo/issues/504)) ([ef11d13](https://github.com/riadmaouchi/PricingDemo/commit/ef11d13cffabfd21881dd9264848b069096b413e))
* **quoting:** a hit refused for a desk limit offers the part the desk accepts, traded in one click ([#380](https://github.com/riadmaouchi/PricingDemo/issues/380)) ([1fbfeac](https://github.com/riadmaouchi/PricingDemo/commit/1fbfeaccd017248b8f7e9d30ea8c1ece46aed422))
* **quoting:** a pov hedge takes its share of what the venues traded since its last slice ([#517](https://github.com/riadmaouchi/PricingDemo/issues/517)) ([5ed9ede](https://github.com/riadmaouchi/PricingDemo/commit/5ed9edebc6c087231aaef40ae48e5f07cc9d7cc2))
* **quoting:** a pricing rule can widen its prices around an economic event ([#568](https://github.com/riadmaouchi/PricingDemo/issues/568)) ([494fd8a](https://github.com/riadmaouchi/PricingDemo/commit/494fd8a749e4f99fa01cfdc12bc8ef94d441b7b7))
* **quoting:** a request for stream carries what its client and the trader may do ([#500](https://github.com/riadmaouchi/PricingDemo/issues/500)) ([2a3f85c](https://github.com/riadmaouchi/PricingDemo/commit/2a3f85c3eed95275b82e06b134f72c6664917bbd))
* **quoting:** a trade keeps the screen market it was priced against and tells its price against the screen mid ([#350](https://github.com/riadmaouchi/PricingDemo/issues/350)) ([a94ee7e](https://github.com/riadmaouchi/PricingDemo/commit/a94ee7e90c6410e9e6ac567d24e7e8cef069a491))
* **quoting:** a traded request marks its trade out at 1 s, 10 s and 60 s and archives the points with its history ([#353](https://github.com/riadmaouchi/PricingDemo/issues/353)) ([124f3f2](https://github.com/riadmaouchi/PricingDemo/commit/124f3f21c2a6aca4799b0921d745ef6448a7a6ec))
* **quoting:** an auto-pricing rule keeps a minimum edge to the desk fair ([#242](https://github.com/riadmaouchi/PricingDemo/issues/242)) ([eac49ae](https://github.com/riadmaouchi/PricingDemo/commit/eac49aedc221b04a0c2d4616253d560b0e445196))
* **quoting:** an automatic pricing rule leans its skew against the desk delta up to a maximum it sets ([#352](https://github.com/riadmaouchi/PricingDemo/issues/352)) ([1267e4f](https://github.com/riadmaouchi/PricingDemo/commit/1267e4fff9b9b89760d016ced50d716d5cf44a79))
* **quoting:** auto-pricing rules by delta band, applied when the option is first valued ([#245](https://github.com/riadmaouchi/PricingDemo/issues/245)) ([ab7823b](https://github.com/riadmaouchi/PricingDemo/commit/ab7823b3e638b4ce33965c9c9d024b7b42cad3ae))
* **quoting:** automatic prices lean against the desk vega as they lean against its delta ([#416](https://github.com/riadmaouchi/PricingDemo/issues/416)) ([47027ab](https://github.com/riadmaouchi/PricingDemo/commit/47027ab6fce49c1e63ef39abec315889c846789e))
* **quoting:** automatic pricing rules per client tier, and the trader places each client in a tier ([#340](https://github.com/riadmaouchi/PricingDemo/issues/340)) ([1e68560](https://github.com/riadmaouchi/PricingDemo/commit/1e685601447c808659e3c61e6b5aead5ec19a008))
* **quoting:** client requests are replayed to compare pricing settings ([#527](https://github.com/riadmaouchi/PricingDemo/issues/527)) ([47c82cc](https://github.com/riadmaouchi/PricingDemo/commit/47c82cc93f69da814f0a1601bf6d18519d051f1c))
* **quoting:** clients start and follow parent orders and traders steer them through the gateway ([#511](https://github.com/riadmaouchi/PricingDemo/issues/511)) ([d723d04](https://github.com/riadmaouchi/PricingDemo/commit/d723d04bb23711daba88940685958d341600f4d4))
* **quoting:** hedge backtests follow the recorded traded volume ([#544](https://github.com/riadmaouchi/PricingDemo/issues/544)) ([7764590](https://github.com/riadmaouchi/PricingDemo/commit/7764590dfe51c6a8406083a639a0934cbe9ef647))
* **quoting:** hedge settings are compared on the recorded market by a service of their own ([#558](https://github.com/riadmaouchi/PricingDemo/issues/558)) ([825e7c4](https://github.com/riadmaouchi/PricingDemo/commit/825e7c41d1302288c38f921fb2d9e96083845e24))
* **quoting:** open requests already priced by rules per underlying and size ([#235](https://github.com/riadmaouchi/PricingDemo/issues/235)) ([5f4a095](https://github.com/riadmaouchi/PricingDemo/commit/5f4a095c0b2cf9b291ace8316d639724643797e4))
* **quoting:** quoting backtests replay packages, partial fills and the open requests of a client ([#550](https://github.com/riadmaouchi/PricingDemo/issues/550)) ([e6d39c1](https://github.com/riadmaouchi/PricingDemo/commit/e6d39c10bac598108c75d720eb32c7a8dae48965))
* **quoting:** quoting backtests replay the rules, tiers, inventory lean and limits of the desk ([#545](https://github.com/riadmaouchi/PricingDemo/issues/545)) ([bd6eb04](https://github.com/riadmaouchi/PricingDemo/commit/bd6eb04efd2783b35c293bf152f1eae7fb576105))
* **quoting:** record the refresh delay of every request ([#259](https://github.com/riadmaouchi/PricingDemo/issues/259)) ([cfa4361](https://github.com/riadmaouchi/PricingDemo/commit/cfa4361dc26268fc7dee837449a80d37eb72d4e9))
* **quoting:** risk limits and the desk exposure count the units of a contract ([#579](https://github.com/riadmaouchi/PricingDemo/issues/579)) ([e427a80](https://github.com/riadmaouchi/PricingDemo/commit/e427a80204827934e4cc75541adc0a545fade537))
* **quoting:** the backtester is deployed and traders reach it through the gateway ([#559](https://github.com/riadmaouchi/PricingDemo/issues/559)) ([8ae2cee](https://github.com/riadmaouchi/PricingDemo/commit/8ae2cee6e8e8c46e6e20219cb8fd048fd0892a0b))
* **quoting:** the benchmark of a hedge order is the time-weighted price of the recorded market ([#494](https://github.com/riadmaouchi/PricingDemo/issues/494)) ([ce5d498](https://github.com/riadmaouchi/PricingDemo/commit/ce5d4980cfd330fd0c6a5e9ab61d20b85216f232))
* **quoting:** the desk halts itself when no trader is in front of the cockpit for a configurable time ([#372](https://github.com/riadmaouchi/PricingDemo/issues/372)) ([721a30e](https://github.com/riadmaouchi/PricingDemo/commit/721a30e129adcbd754027f0a87e546f907df0c4a))
* **quoting:** the desk sees the name a client signed in with on each request ([#334](https://github.com/riadmaouchi/PricingDemo/issues/334)) ([98cd69d](https://github.com/riadmaouchi/PricingDemo/commit/98cd69d2220a55936324905aa40fbf918fdaff73))
* **quoting:** the traded requests of a day are replayed under several pricing rules ([#601](https://github.com/riadmaouchi/PricingDemo/issues/601)) ([07bfd45](https://github.com/riadmaouchi/PricingDemo/commit/07bfd45df6b63b8730bf33652bab560814f7ecef))
* **quoting:** the trader prices a package leg by leg ([#430](https://github.com/riadmaouchi/PricingDemo/issues/430)) ([005276f](https://github.com/riadmaouchi/PricingDemo/commit/005276fff6cd757de079ab0f0190ad41269c9274))
* **quoting:** the trader reads the last-look rule of a request and the decision taken on every hit ([#455](https://github.com/riadmaouchi/PricingDemo/issues/455)) ([903dee0](https://github.com/riadmaouchi/PricingDemo/commit/903dee0b10333ea594391d731413701b0e6947fd))
* **quoting:** the trader sends the proposed delta hedge to a simulated venue and the desk books it ([#384](https://github.com/riadmaouchi/PricingDemo/issues/384)) ([1b87478](https://github.com/riadmaouchi/PricingDemo/commit/1b874784a63f1957628b40a6e7ccb4b187508a0f))
* **quoting:** traders start, pause, resume, cancel and list hedge orders through the gateway ([#509](https://github.com/riadmaouchi/PricingDemo/issues/509)) ([15c6317](https://github.com/riadmaouchi/PricingDemo/commit/15c6317cadd3844e117c7f1bf0ad8f497f52c589))
* **quoting:** vwap hedges follow the volume recorded on the days before ([#546](https://github.com/riadmaouchi/PricingDemo/issues/546)) ([848e421](https://github.com/riadmaouchi/PricingDemo/commit/848e4214c561b5fb8f54d092f2dbac0485c8bb5d))
* **quoting:** what a client or a trader may do with a request is decided once, from the request and the desk ([#482](https://github.com/riadmaouchi/PricingDemo/issues/482)) ([4b808a9](https://github.com/riadmaouchi/PricingDemo/commit/4b808a962a92ba535fd7430e3b23787ec4c07c2c))
* **request-history:** a client reads the quality of its executions against the screen, where the site is licensed for it ([#423](https://github.com/riadmaouchi/PricingDemo/issues/423)) ([18e3682](https://github.com/riadmaouchi/PricingDemo/commit/18e3682db5708283dba887cf9c000ebcd1b33f6d))
* **request-history:** export the decisions of a period for an audit ([#284](https://github.com/riadmaouchi/PricingDemo/issues/284)) ([50a4f0b](https://github.com/riadmaouchi/PricingDemo/commit/50a4f0be4b7e0dcbea8ecf281cd718ac9ba0994a))
* **request-history:** the history keeps the mark-out of each trade and sums it per client and horizon ([#354](https://github.com/riadmaouchi/PricingDemo/issues/354)) ([4a07c2c](https://github.com/riadmaouchi/PricingDemo/commit/4a07c2c03272dc2baf7d2285624e55fccdadc066))
* **request-history:** the settled requests of an underlying are read over grpc ([#597](https://github.com/riadmaouchi/PricingDemo/issues/597)) ([a925454](https://github.com/riadmaouchi/PricingDemo/commit/a92545424d6ece709069f534616faec689a9bf48))
* **workstation:** deliver a commit from its own checkout ([#234](https://github.com/riadmaouchi/PricingDemo/issues/234)) ([9290b1e](https://github.com/riadmaouchi/PricingDemo/commit/9290b1e92a677a8c26b3fea08a8cc0e3692e06dd))
* **workstation:** every delivery ends by watching an option chain stream ([#271](https://github.com/riadmaouchi/PricingDemo/issues/271)) ([7600997](https://github.com/riadmaouchi/PricingDemo/commit/7600997f8d7d93af5b9cc77bb89db8de06863b7b))


### Fixes

* **ci:** the platform cluster runs on embedded etcd, whose watch does not stall ([#411](https://github.com/riadmaouchi/PricingDemo/issues/411)) ([d1f1cf6](https://github.com/riadmaouchi/PricingDemo/commit/d1f1cf683f794712518c5c1b722c91fe47d050c0))
* **ci:** the platform installs only once its cluster answers ([#538](https://github.com/riadmaouchi/PricingDemo/issues/538)) ([67daf08](https://github.com/riadmaouchi/PricingDemo/commit/67daf085f7a4255ebaf2170d6e1c3c14a153e6e2))
* **deploy:** keycloak waits for its database before it starts ([#600](https://github.com/riadmaouchi/PricingDemo/issues/600)) ([4dd17cd](https://github.com/riadmaouchi/PricingDemo/commit/4dd17cd745667e4686e0851616fc532f9b8b31cf))
* **deploy:** the keycloak reconciliation runs again when the client site changes ([#323](https://github.com/riadmaouchi/PricingDemo/issues/323)) ([9055b8b](https://github.com/riadmaouchi/PricingDemo/commit/9055b8be342d934c546ca91944cd6de3fa21e009))
* **deploy:** the smoke test and monitoring reach the health endpoint of every service ([#330](https://github.com/riadmaouchi/PricingDemo/issues/330)) ([36e1f4a](https://github.com/riadmaouchi/PricingDemo/commit/36e1f4a5eee257982e5d308e296ff72a59d3acee))
* **desk:** a client without the screen sees the indicative prices of the desk instead of empty columns ([#356](https://github.com/riadmaouchi/PricingDemo/issues/356)) ([865ccd9](https://github.com/riadmaouchi/PricingDemo/commit/865ccd98467422cc891bbaa22c19280415a1b474))
* **desk:** a layout changed before the saved one arrives is kept ([#590](https://github.com/riadmaouchi/PricingDemo/issues/590)) ([454fdf4](https://github.com/riadmaouchi/PricingDemo/commit/454fdf4b2623523ea286122c302aaf1ae3516439))
* **desk:** a preset pass reads in words in the client export and the trader's history, never as its code ([#433](https://github.com/riadmaouchi/PricingDemo/issues/433)) ([2ac80e7](https://github.com/riadmaouchi/PricingDemo/commit/2ac80e7d04b5c71c28220c72b2df05fb64227b54))
* **desk:** a price whose tick is converted from the underlying reads to a hundredth of its tick ([#463](https://github.com/riadmaouchi/PricingDemo/issues/463)) ([a1604c3](https://github.com/riadmaouchi/PricingDemo/commit/a1604c33014fe6be356e2a6e166f908b71fe5c54))
* **desk:** a view following no chain says so instead of offline, and every view tab fits a 1600 pixel screen ([#360](https://github.com/riadmaouchi/PricingDemo/issues/360)) ([3e279c8](https://github.com/riadmaouchi/PricingDemo/commit/3e279c8932cfef8641841d1c07b11f9563508dca))
* **desk:** buttons take their own text colour again, and a halt for an absent trader reads in words ([#456](https://github.com/riadmaouchi/PricingDemo/issues/456)) ([524de5f](https://github.com/riadmaouchi/PricingDemo/commit/524de5fa6643ebd3bd9c8832315f1e0289358fd6))
* **desk:** end-to-end tests wait for content, resume quoting, follow today's desk, and two client accessibility faults are fixed ([#471](https://github.com/riadmaouchi/PricingDemo/issues/471)) ([f12d0ac](https://github.com/riadmaouchi/PricingDemo/commit/f12d0acda1ea3e9857d0725e0f5cd064da0be0df))
* **desk:** favourites and columns changed before the saved ones arrive are kept ([#592](https://github.com/riadmaouchi/PricingDemo/issues/592)) ([f3c29e1](https://github.com/riadmaouchi/PricingDemo/commit/f3c29e16750418666f0da68b04a0e5a4dcb00fe6))
* **desk:** price columns of the chain are wide enough for the longest price ([#333](https://github.com/riadmaouchi/PricingDemo/issues/333)) ([7c94efd](https://github.com/riadmaouchi/PricingDemo/commit/7c94efd2b2819c866d64b4db06f13ab0b4763f4c))
* **desk:** readable selected states in every theme and a top bar that fits ([#319](https://github.com/riadmaouchi/PricingDemo/issues/319)) ([2621929](https://github.com/riadmaouchi/PricingDemo/commit/2621929c0394a45b86069255a2b0fb5ddb4a0c51))
* **desk:** show and send prices with the precision of their tick ([#239](https://github.com/riadmaouchi/PricingDemo/issues/239)) ([d9ee36c](https://github.com/riadmaouchi/PricingDemo/commit/d9ee36c8f5ece0b01d7b25f42bf7bc964d338490))
* **desk:** tabs share hubs through the shared worker only in chromium, where the end-to-end tests prove it ([#474](https://github.com/riadmaouchi/PricingDemo/issues/474)) ([73563de](https://github.com/riadmaouchi/PricingDemo/commit/73563dea1cff8b66d7d6858b96bbe1552f5a92c3))
* **desk:** the client portfolio and trades read the traded outcome the request history sends ([#357](https://github.com/riadmaouchi/PricingDemo/issues/357)) ([ab29b31](https://github.com/riadmaouchi/PricingDemo/commit/ab29b3177c74a5714fa455f60ee120a1db1b1f78))
* **desk:** the client site connects to its hubs directly, without the shared worker ([#335](https://github.com/riadmaouchi/PricingDemo/issues/335)) ([37a4c1d](https://github.com/riadmaouchi/PricingDemo/commit/37a4c1db2aade823e0af36abecfc5e953edc7ac7))
* **desk:** the cockpit grid never grows wider than the window ([#336](https://github.com/riadmaouchi/PricingDemo/issues/336)) ([df90533](https://github.com/riadmaouchi/PricingDemo/commit/df905336bde6b1fd8d893c7eb102a3833d9e0a7f))
* **desk:** the expiry strip shows again, the chain centres on the money, and client buttons are named ([#439](https://github.com/riadmaouchi/PricingDemo/issues/439)) ([7b37d51](https://github.com/riadmaouchi/PricingDemo/commit/7b37d513d8268850433682eb038edd22bac8868c))
* **desk:** the first chain opens on the strike at the money, and rfs no longer selects the row ([#552](https://github.com/riadmaouchi/PricingDemo/issues/552)) ([6d19d7b](https://github.com/riadmaouchi/PricingDemo/commit/6d19d7bcb067cbc4c0c6b1f6e64df3216651e874))
* **desk:** the profit and loss explain and the what-if of the positions view are styled ([#358](https://github.com/riadmaouchi/PricingDemo/issues/358)) ([40a43b2](https://github.com/riadmaouchi/PricingDemo/commit/40a43b2d8bddeb7fce9d5506aa0b28f56a019efa))
* **desk:** the shared hub worker is created on the first use of a hub, after Trusted Types is in place ([#457](https://github.com/riadmaouchi/PricingDemo/issues/457)) ([cf0a2b5](https://github.com/riadmaouchi/PricingDemo/commit/cf0a2b5c755fbd6c52f483cfe173d7a9106b49ea))
* **desk:** the side panel picker is styled before any panel opens ([#331](https://github.com/riadmaouchi/PricingDemo/issues/331)) ([c3af4f4](https://github.com/riadmaouchi/PricingDemo/commit/c3af4f4c48c2805eeb63f581d972d404b7f9d524))
* **market-data:** a simulated market never runs beside the live venues, and the workstation is back on the live market ([#438](https://github.com/riadmaouchi/PricingDemo/issues/438)) ([5e1de57](https://github.com/riadmaouchi/PricingDemo/commit/5e1de57c2c8626f9c8985a64e4be070a2963ecb3))
* **market-history:** the archived traded second is declared once ([#533](https://github.com/riadmaouchi/PricingDemo/issues/533)) ([00ccb2a](https://github.com/riadmaouchi/PricingDemo/commit/00ccb2a9aa8e44cf0a3b455887d81576b19627e0))
* **platform:** clear the security findings that turned the main gate red ([#264](https://github.com/riadmaouchi/PricingDemo/issues/264)) ([9370a00](https://github.com/riadmaouchi/PricingDemo/commit/9370a00376c9d869e0249af3c753d13db35b0e82))
* **pricing:** deliver market data per underlying so a slow grain never delays another ([#229](https://github.com/riadmaouchi/PricingDemo/issues/229)) ([620f5bf](https://github.com/riadmaouchi/PricingDemo/commit/620f5bf1ee2a077f37d98234b6dffe526a30dc1e))
* **quoting:** a pov hedge past its deadline keeps to its share and expires ([#528](https://github.com/riadmaouchi/PricingDemo/issues/528)) ([c8544a9](https://github.com/riadmaouchi/PricingDemo/commit/c8544a9b21422482b34e6128bfbada4d05e85b25))
* **quoting:** the desk forgets no request it follows when its grain comes back ([#565](https://github.com/riadmaouchi/PricingDemo/issues/565)) ([039e310](https://github.com/riadmaouchi/PricingDemo/commit/039e310b786580f589d491f09e3d1c4a7bb69d49))
* **workstation:** deliver only a commit that git itself lists ([#282](https://github.com/riadmaouchi/PricingDemo/issues/282)) ([3f74fc5](https://github.com/riadmaouchi/PricingDemo/commit/3f74fc58595a364fffaf2b5c34dcd664d474a900))
* **workstation:** set the machine clock from the mac when no time server answers ([#325](https://github.com/riadmaouchi/PricingDemo/issues/325)) ([b362f26](https://github.com/riadmaouchi/PricingDemo/commit/b362f26db882420cd6b0d51f69b8aaeac350cbab))
* **workstation:** the delivery check trusts the development certificate of a local platform ([#317](https://github.com/riadmaouchi/PricingDemo/issues/317)) ([852d9a5](https://github.com/riadmaouchi/PricingDemo/commit/852d9a50dd37905c6a49d2ac57322355214750bc))


### Performance

* **desk:** header popovers and parameter notices load when used ([#462](https://github.com/riadmaouchi/PricingDemo/issues/462)) ([71f8061](https://github.com/riadmaouchi/PricingDemo/commit/71f80616a055ac07ee85263e434fb508ff6e6aac))
* **desk:** load pickers, markets and notifications on demand ([#255](https://github.com/riadmaouchi/PricingDemo/issues/255)) ([5def84d](https://github.com/riadmaouchi/PricingDemo/commit/5def84d6a7e2665cea4bccb0013b6c65731f96a8))
* **desk:** signalr loads with the first hub connection, not at startup ([#305](https://github.com/riadmaouchi/PricingDemo/issues/305)) ([cf5a7f4](https://github.com/riadmaouchi/PricingDemo/commit/cf5a7f43e41508abced7b6731066d88547cade1b))
* **desk:** the chain board menus load on demand ([#287](https://github.com/riadmaouchi/PricingDemo/issues/287)) ([1734a82](https://github.com/riadmaouchi/PricingDemo/commit/1734a82d99b79eaca277178bfe5e313407401c54))
* **desk:** the cockpit no longer loads an unused tooltip provider ([#301](https://github.com/riadmaouchi/PricingDemo/issues/301)) ([ffeb9a7](https://github.com/riadmaouchi/PricingDemo/commit/ffeb9a7fead409cb263cfbadc45ef41c4fe9596c))
* **desk:** the expired expiries menu loads on demand ([#256](https://github.com/riadmaouchi/PricingDemo/issues/256)) ([608f6f3](https://github.com/riadmaouchi/PricingDemo/commit/608f6f3c899c943d88cc40e56823a9aa6b3a3338))
* **desk:** the signed-in client site loads beside the sign-in page ([#308](https://github.com/riadmaouchi/PricingDemo/issues/308)) ([bc72e22](https://github.com/riadmaouchi/PricingDemo/commit/bc72e2263a68c87886707c17e6cecad45df4112f))
* **desk:** the texts of requests for a price load with the components that use them ([#374](https://github.com/riadmaouchi/PricingDemo/issues/374)) ([d5e2b10](https://github.com/riadmaouchi/PricingDemo/commit/d5e2b106ae2ac3132a457c3fd304401dd43c8913))
* **desk:** the texts of the cockpit views opened on demand load with those views ([#362](https://github.com/riadmaouchi/PricingDemo/issues/362)) ([3a49a10](https://github.com/riadmaouchi/PricingDemo/commit/3a49a10fa5a6d05c59c2897e1fcf91c116606a77))
* **desk:** the texts of the signed-in client site load with it, not with the sign-in page ([#342](https://github.com/riadmaouchi/PricingDemo/issues/342)) ([dd8e7db](https://github.com/riadmaouchi/PricingDemo/commit/dd8e7dbdfc089d1da5f09f5d0acb32ec42c93674))
* **market-history:** the spot of a long replay is reduced to one tick per second by the database ([#560](https://github.com/riadmaouchi/PricingDemo/issues/560)) ([efcdefd](https://github.com/riadmaouchi/PricingDemo/commit/efcdefd3b0de39fa01016142ab4797f39d6a952c))
* **quoting:** a request watches only the options of its legs ([#237](https://github.com/riadmaouchi/PricingDemo/issues/237)) ([75e4f5c](https://github.com/riadmaouchi/PricingDemo/commit/75e4f5c0a1ee81f1e03a1f90ba761f82c7139abc))
* **quoting:** measure the refresh delay of requests during a revaluation storm ([#261](https://github.com/riadmaouchi/PricingDemo/issues/261)) ([30693ed](https://github.com/riadmaouchi/PricingDemo/commit/30693ed3bd1376b9609b5bf71035bc0ebfcab200))
* **quoting:** the blotter sends each trader only the requests that changed ([#238](https://github.com/riadmaouchi/PricingDemo/issues/238)) ([6e49b5c](https://github.com/riadmaouchi/PricingDemo/commit/6e49b5c3b1fa8eeff9653747ca987b987c32f60f))


### Dependencies

* **platform:** pin YamlDotNet 18.1.2 and upgrade sqlite-libs in the Keycloak image ([#436](https://github.com/riadmaouchi/PricingDemo/issues/436)) ([5169193](https://github.com/riadmaouchi/PricingDemo/commit/5169193c9e04d21fef792936604c3fece8dcb249))
* the svg optimiser of the site moves to css-select 7 and domutils 4.1 ([#487](https://github.com/riadmaouchi/PricingDemo/issues/487)) ([fffcbd7](https://github.com/riadmaouchi/PricingDemo/commit/fffcbd7961a59abb306bf6a370dd017cb11ae985))

## [0.5.0](https://github.com/riadmaouchi/PricingDemo/compare/v0.4.0...v0.5.0) (2026-12-18)


### Features

* **desk:** count down the live price and show a receipt once traded ([#208](https://github.com/riadmaouchi/PricingDemo/issues/208)) ([683a936](https://github.com/riadmaouchi/PricingDemo/commit/683a93667735adaa9de94513df2a801fd35f5552))
* **desk:** fill manual prices from the market or the desk fair in one click ([#213](https://github.com/riadmaouchi/PricingDemo/issues/213)) ([7d97772](https://github.com/riadmaouchi/PricingDemo/commit/7d977724a8d300d6b31fbb3e0b3c3bca16740ee5))
* **desk:** let clients choose their theme and language like traders ([#203](https://github.com/riadmaouchi/PricingDemo/issues/203)) ([4c4b56d](https://github.com/riadmaouchi/PricingDemo/commit/4c4b56d5ccf06856ab00ebc99779657bfb453b1b))
* **desk:** open the cockpit on its request inbox, priced against the market ([#201](https://github.com/riadmaouchi/PricingDemo/issues/201)) ([5f165c5](https://github.com/riadmaouchi/PricingDemo/commit/5f165c53261566ed357f97845c92c02e7a59cba5))
* **desk:** pass on a request in one click and announce new requests ([#207](https://github.com/riadmaouchi/PricingDemo/issues/207)) ([0952183](https://github.com/riadmaouchi/PricingDemo/commit/0952183c4441fd54c3c0af9a741a7db5a6d22906))
* **desk:** say a board is frozen once no valuation arrived for a minute ([#211](https://github.com/riadmaouchi/PricingDemo/issues/211)) ([45f9956](https://github.com/riadmaouchi/PricingDemo/commit/45f9956502215a7ee45f3ba140f1094dfd6c82f7))
* **desk:** show the client its portfolio from its trades ([#216](https://github.com/riadmaouchi/PricingDemo/issues/216)) ([4c4d0af](https://github.com/riadmaouchi/PricingDemo/commit/4c4d0afea6abcd95cd0633d9f4d3c074f89242d3))
* **desk:** show the payoff at expiry of what a client asks a price for ([#204](https://github.com/riadmaouchi/PricingDemo/issues/204)) ([603751f](https://github.com/riadmaouchi/PricingDemo/commit/603751f55ef5d16cbf7cc753f2b79ca873956754))
* **desk:** show the steps of a request for stream to the client ([#215](https://github.com/riadmaouchi/PricingDemo/issues/215)) ([a1f245d](https://github.com/riadmaouchi/PricingDemo/commit/a1f245d6a935223f790df17853dfae0bdd4768ba))
* **positions:** keep the request, client and quote version of every booked trade ([#197](https://github.com/riadmaouchi/PricingDemo/issues/197)) ([265d2cb](https://github.com/riadmaouchi/PricingDemo/commit/265d2cb578e9d873bb44c65e86a71ad91759793d))
* **quoting:** publish the legs of a trade after a silo crash with a reminder ([#198](https://github.com/riadmaouchi/PricingDemo/issues/198)) ([e9f455e](https://github.com/riadmaouchi/PricingDemo/commit/e9f455e9e607bd153f2863c163cbec605d6c7f7b))


### Fixes

* **messaging:** drop a Kafka acknowledgement that arrives after its subscription ended ([#186](https://github.com/riadmaouchi/PricingDemo/issues/186)) ([a40a3ee](https://github.com/riadmaouchi/PricingDemo/commit/a40a3ee4549a4bac065406223edf5eda910b5d6f))

## [0.4.0](https://github.com/riadmaouchi/PricingDemo/compare/v0.3.0...v0.4.0) (2026-12-17)


### Features

* **desk:** give the client app its own shell: markets, trade and activity ([#200](https://github.com/riadmaouchi/PricingDemo/issues/200)) ([22e7b45](https://github.com/riadmaouchi/PricingDemo/commit/22e7b45e8d38bd3d8522c5431233f5ab7ab66a2c))
* **gateway:** keep the venues' market from clients until a licence covers redistribution ([#182](https://github.com/riadmaouchi/PricingDemo/issues/182)) ([8144b99](https://github.com/riadmaouchi/PricingDemo/commit/8144b992a1ff254cf76b258b615f3469ff390cdd))


### Fixes

* **gateway:** build main again after two merges met on ToClientMessage ([#189](https://github.com/riadmaouchi/PricingDemo/issues/189)) ([e701880](https://github.com/riadmaouchi/PricingDemo/commit/e701880a40e0210fabb67c7f05c5fb8a31cff4da))

## [0.3.0](https://github.com/riadmaouchi/PricingDemo/compare/v0.2.0...v0.3.0) (2026-12-17)


### Features

* **deploy:** scale durable consumers on their consumer group lag with Redpanda and Event Hubs ([#169](https://github.com/riadmaouchi/PricingDemo/issues/169)) ([6a0204c](https://github.com/riadmaouchi/PricingDemo/commit/6a0204c36fa8d38a6aa6a818c38a02c517c1322d))
* **deploy:** serve the client site on its own host through the client gateway ([#166](https://github.com/riadmaouchi/PricingDemo/issues/166)) ([86da0dd](https://github.com/riadmaouchi/PricingDemo/commit/86da0dd4c912d35f5d03edfb05565abb5233bdc6))
* **deploy:** turn the client site on in staging and production ([#170](https://github.com/riadmaouchi/PricingDemo/issues/170)) ([00e3eaa](https://github.com/riadmaouchi/PricingDemo/commit/00e3eaa7d77b1d27cb9f6a95c99d1687bcc952e7))
* **desk:** build the client site and the trader cockpit as two pages and keep desk code out of the client ([#161](https://github.com/riadmaouchi/PricingDemo/issues/161)) ([286cc51](https://github.com/riadmaouchi/PricingDemo/commit/286cc513b3d153126388bcd62864f5579e72ca22))
* **desk:** keep each trader's pricing sheets on the gateway ([#173](https://github.com/riadmaouchi/PricingDemo/issues/173)) ([cfb338b](https://github.com/riadmaouchi/PricingDemo/commit/cfb338b28dc84560024b2ac152e11954c58b78ca))
* **desk:** parameters and marks view with back to the market ([#157](https://github.com/riadmaouchi/PricingDemo/issues/157)) ([6589e24](https://github.com/riadmaouchi/PricingDemo/commit/6589e240f6c679fd6d29f43d4d713f34e1d366aa))
* **desk:** pricing sheet in the cockpit, rows typed in the last line and valued by the engine ([#172](https://github.com/riadmaouchi/PricingDemo/issues/172)) ([97cebad](https://github.com/riadmaouchi/PricingDemo/commit/97cebad921f2947815bdf20194b1d77c09226ce0))
* **desk:** show a client its own trades on the client site ([#176](https://github.com/riadmaouchi/PricingDemo/issues/176)) ([d2a14db](https://github.com/riadmaouchi/PricingDemo/commit/d2a14dba135a36090b488d32033084c7a6b34aff))
* **gateway:** serve the cockpit or the client site, the client audience holding no desk method ([#164](https://github.com/riadmaouchi/PricingDemo/issues/164)) ([74ff5d9](https://github.com/riadmaouchi/PricingDemo/commit/74ff5d9e5fe867f74f8ded253eaeb49f5cb017ed))
* **gateway:** value the rows of a pricing sheet, listed on their chain and unlisted on the surface ([#171](https://github.com/riadmaouchi/PricingDemo/issues/171)) ([a089ce1](https://github.com/riadmaouchi/PricingDemo/commit/a089ce11bdf4d3db0fe7378351992ffb19d9b94c))
* **pricing:** value unlisted options on the volatility surface for the desk ([#158](https://github.com/riadmaouchi/PricingDemo/issues/158)) ([f310ecc](https://github.com/riadmaouchi/PricingDemo/commit/f310ecc7977b8bebfe6c933337d90159378670b9))
* **request-history:** let a client read its own settled requests without the desk's decisions ([#168](https://github.com/riadmaouchi/PricingDemo/issues/168)) ([ef72fc7](https://github.com/riadmaouchi/PricingDemo/commit/ef72fc736714abc85fe097d32cbbc7cc6b5655e2))


### Fixes

* **workstation:** give the gateway its address back and keep the Mac awake during live checks ([#163](https://github.com/riadmaouchi/PricingDemo/issues/163)) ([07e060d](https://github.com/riadmaouchi/PricingDemo/commit/07e060dedff3117ad6abdd73f4b2dfadb96893d1))


### Performance

* **desk:** load the cockpit texts on the cockpit page only ([#174](https://github.com/riadmaouchi/PricingDemo/issues/174)) ([476c7ea](https://github.com/riadmaouchi/PricingDemo/commit/476c7eabe6453581054b9607dcafca2e96224000))
* **desk:** load the side panels and web vitals on demand ([#178](https://github.com/riadmaouchi/PricingDemo/issues/178)) ([b3c0c5f](https://github.com/riadmaouchi/PricingDemo/commit/b3c0c5fa2ecf50720bff1fae1f86beac973c88d1))

## [0.2.0](https://github.com/riadmaouchi/PricingDemo/compare/v0.1.3...v0.2.0) (2026-12-17)


### Features

* **desk:** offer the desk fair columns to traders only ([#152](https://github.com/riadmaouchi/PricingDemo/issues/152)) ([eb4eac2](https://github.com/riadmaouchi/PricingDemo/commit/eb4eac2ba8b6e5edf1dbf165675192a6fb4131fb))
* **desk:** personal what-if scenario on the desk positions ([#154](https://github.com/riadmaouchi/PricingDemo/issues/154)) ([568482d](https://github.com/riadmaouchi/PricingDemo/commit/568482d5ce57d9a441b908f03d8b665f695d6c65))
* **parameters:** guard trader changes of the pricing parameters with a reason and a maximum change ([#141](https://github.com/riadmaouchi/PricingDemo/issues/141)) ([716f56c](https://github.com/riadmaouchi/PricingDemo/commit/716f56c215dcdb58292658d5d0109fea8126b9ea))
* **positions:** mark desk positions at the market and the desk fair and explain their profit and loss ([#142](https://github.com/riadmaouchi/PricingDemo/issues/142)) ([70d6692](https://github.com/riadmaouchi/PricingDemo/commit/70d6692fb5dd61b5637be87bff6ae11be64708e5))
* **pricing:** guard the desk marks with a reason, a maximum change and a lifetime ([#140](https://github.com/riadmaouchi/PricingDemo/issues/140)) ([c6f8704](https://github.com/riadmaouchi/PricingDemo/commit/c6f87047227ff93ad5a20e54582fe6c1492f3d8a))
* **pricing:** smooth the futures carry of short expiries ([#145](https://github.com/riadmaouchi/PricingDemo/issues/145)) ([7762462](https://github.com/riadmaouchi/PricingDemo/commit/7762462592df9e3de39434d9fd94884acf97ced6))
* **quoting:** refuse trades beyond the net delta and vega of the desk ([#139](https://github.com/riadmaouchi/PricingDemo/issues/139)) ([39f40db](https://github.com/riadmaouchi/PricingDemo/commit/39f40dba5fda1ef7efbb8943df8c40e9dfc2c769))
* **quoting:** value a shifted request exactly with the engine ([#143](https://github.com/riadmaouchi/PricingDemo/issues/143)) ([0a2e591](https://github.com/riadmaouchi/PricingDemo/commit/0a2e5911123f9cb4ea88499dc8e8da1e974486e0))


### Performance

* **pricing:** benchmark the desk fair with active marks and hold its allocations to a budget ([#146](https://github.com/riadmaouchi/PricingDemo/issues/146)) ([fbcf566](https://github.com/riadmaouchi/PricingDemo/commit/fbcf5662c2bedcec3472f4d2ca5b88f1f5aa5392))


### Dependencies

* **images:** move keycloak to 26.8.3 and patch its OpenTelemetry API ([#148](https://github.com/riadmaouchi/PricingDemo/issues/148)) ([0f87b35](https://github.com/riadmaouchi/PricingDemo/commit/0f87b3563ad2acf3327b8c2d34bb1f3fcef29674))

## [0.1.3](https://github.com/riadmaouchi/PricingDemo/compare/v0.1.2...v0.1.3) (2026-12-16)


### Fixes

* **ci:** clear the Sonar findings of the tooling, the pipeline planner and the image builds ([#133](https://github.com/riadmaouchi/PricingDemo/issues/133)) ([0986f5e](https://github.com/riadmaouchi/PricingDemo/commit/0986f5e54d44d54cc524315d1b1ac42f21021bd1))
* **ci:** name the analysed revision and the caught errors of the pipeline module ([#136](https://github.com/riadmaouchi/PricingDemo/issues/136)) ([cb973e9](https://github.com/riadmaouchi/PricingDemo/commit/cb973e9d8e08ba54798abb47b283ec27d38e5613))
* **desk:** clear the mechanical Sonar findings of the desk ([#121](https://github.com/riadmaouchi/PricingDemo/issues/121)) ([67e8119](https://github.com/riadmaouchi/PricingDemo/commit/67e8119bd9c92ae273d3d8fb75a9f843e928f5cd))
* **desk:** name the nested decisions of the desk and split its largest components ([#122](https://github.com/riadmaouchi/PricingDemo/issues/122)) ([ec42056](https://github.com/riadmaouchi/PricingDemo/commit/ec420565378774b7e27d5e72e72ded6abdae0221))
* **platform:** name the nested decisions of the .NET code and split its long methods ([#124](https://github.com/riadmaouchi/PricingDemo/issues/124)) ([5919c69](https://github.com/riadmaouchi/PricingDemo/commit/5919c692342cfcab0c1951651e209ab11b1d6a02))

## [0.1.2](https://github.com/riadmaouchi/PricingDemo/compare/v0.1.1...v0.1.2) (2026-12-16)


### Fixes

* **platform:** clear the mechanical Sonar findings of the .NET code ([#123](https://github.com/riadmaouchi/PricingDemo/issues/123)) ([3d2d929](https://github.com/riadmaouchi/PricingDemo/commit/3d2d929151e00d2373beb9dfb1ed5fe54f77093c))

## [0.1.1](https://github.com/riadmaouchi/PricingDemo/compare/v0.1.0...v0.1.1) (2026-12-15)


### Fixes

* **release:** analyse with Sonar only on main and pull requests, so a release tag can publish ([#117](https://github.com/riadmaouchi/PricingDemo/issues/117)) ([8b84dc7](https://github.com/riadmaouchi/PricingDemo/commit/8b84dc7c5471f55b17dc49012168d81375074bfa))

## 0.1.0 (2026-12-15)


### Features

* **deploy:** run staging and production on released versions from the GitHub Container Registry ([#106](https://github.com/riadmaouchi/PricingDemo/issues/106)) ([3830cc2](https://github.com/riadmaouchi/PricingDemo/commit/3830cc26f397ebda1dfd458b42d58a95251d46f7))
* **platform:** carry the platform version in every build, its telemetry, its liveness answer and the desk ([#102](https://github.com/riadmaouchi/PricingDemo/issues/102)) ([65d0182](https://github.com/riadmaouchi/PricingDemo/commit/65d0182f3b8d730dcee0362b94a1f111dcd2e20c))


### Performance

* **market-data:** compare venue markets without copying every quote ([#109](https://github.com/riadmaouchi/PricingDemo/issues/109)) ([de9f604](https://github.com/riadmaouchi/PricingDemo/commit/de9f604bfa823ba40b43116de47640d4757a511f))
