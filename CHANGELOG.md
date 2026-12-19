# Changelog

## [0.6.0](https://github.com/riadmaouchi/PricingDemo/compare/v0.5.0...v0.6.0) (2026-12-19)


### Features

* **deploy:** give each messaging client the JetStream API of its own streams only ([#233](https://github.com/riadmaouchi/PricingDemo/issues/233)) ([30c7860](https://github.com/riadmaouchi/PricingDemo/commit/30c78603c0048f5789d1f8ba5bcacf40b5bc56fa))
* **desk:** filter my trades by outcome and export them as CSV ([#227](https://github.com/riadmaouchi/PricingDemo/issues/227)) ([9a765aa](https://github.com/riadmaouchi/PricingDemo/commit/9a765aa22b5399230d7d44c372c2ec8f4ca886bc))
* **desk:** force the parameters of one expiry from the parameters view ([#224](https://github.com/riadmaouchi/PricingDemo/issues/224)) ([df1e37d](https://github.com/riadmaouchi/PricingDemo/commit/df1e37d814aaf601a824afa74e7e56dadc180c63))
* **desk:** give clients a light chain around the money instead of the trader grid ([#226](https://github.com/riadmaouchi/PricingDemo/issues/226)) ([12dafac](https://github.com/riadmaouchi/PricingDemo/commit/12dafac55dda665d9b97992d5a17c03e00d71074))
* **desk:** go to any cockpit view from a command palette ([#230](https://github.com/riadmaouchi/PricingDemo/issues/230)) ([c0a5181](https://github.com/riadmaouchi/PricingDemo/commit/c0a51818a3bd7e47a71c2d0cb5b50f6f73cf50f9))
* **desk:** move between requests and pull a price from the keyboard ([#225](https://github.com/riadmaouchi/PricingDemo/issues/225)) ([1bfcdea](https://github.com/riadmaouchi/PricingDemo/commit/1bfcdea87faad942aad52f0c9d137824c35c0151))
* **desk:** show a card of the client next to each request ([#214](https://github.com/riadmaouchi/PricingDemo/issues/214)) ([177a5b1](https://github.com/riadmaouchi/PricingDemo/commit/177a5b10560de6132039b0d3f7bed09208db3079))
* **desk:** suggest the skew that works the desk position off ([#228](https://github.com/riadmaouchi/PricingDemo/issues/228)) ([42eddc4](https://github.com/riadmaouchi/PricingDemo/commit/42eddc4a4b7af8b1c7d9acc2b15e4d47d08e64c9))
* **desk:** tell the client when its price arrives and how its request ended ([#218](https://github.com/riadmaouchi/PricingDemo/issues/218)) ([d2706b1](https://github.com/riadmaouchi/PricingDemo/commit/d2706b14705f4a66743c0a6b8d1c2d9f11e42360))
* **gateway:** run the client site with its own gateway under Aspire ([#231](https://github.com/riadmaouchi/PricingDemo/issues/231)) ([d7c0d41](https://github.com/riadmaouchi/PricingDemo/commit/d7c0d41acbdfc0b680190a522d371334f06f9db8))
* **gateway:** share the request limits of a trader across gateway pods ([#232](https://github.com/riadmaouchi/PricingDemo/issues/232)) ([634844d](https://github.com/riadmaouchi/PricingDemo/commit/634844d1366fc77a80b22fc2d71359227813a225))
* **parameters:** force the volatility or the carry of one expiry ([#221](https://github.com/riadmaouchi/PricingDemo/issues/221)) ([4232e9a](https://github.com/riadmaouchi/PricingDemo/commit/4232e9a2e68b48e07ae673e8919373e9ac67f478))
* **positions:** settle expired positions at the delivery price ([#219](https://github.com/riadmaouchi/PricingDemo/issues/219)) ([87fda03](https://github.com/riadmaouchi/PricingDemo/commit/87fda034adcef0e7eaa8a3481f4c4245b5104863))
* **pricing:** convert tether venues to dollars at the tether basis in the composite spot ([#236](https://github.com/riadmaouchi/PricingDemo/issues/236)) ([38e2f54](https://github.com/riadmaouchi/PricingDemo/commit/38e2f540790b134fa297219013555244e2fe710c))
* **quoting:** open requests already priced by rules per underlying and size ([#235](https://github.com/riadmaouchi/PricingDemo/issues/235)) ([5f4a095](https://github.com/riadmaouchi/PricingDemo/commit/5f4a095c0b2cf9b291ace8316d639724643797e4))
* **workstation:** deliver a commit from its own checkout ([#234](https://github.com/riadmaouchi/PricingDemo/issues/234)) ([9290b1e](https://github.com/riadmaouchi/PricingDemo/commit/9290b1e92a677a8c26b3fea08a8cc0e3692e06dd))


### Fixes

* **pricing:** deliver market data per underlying so a slow grain never delays another ([#229](https://github.com/riadmaouchi/PricingDemo/issues/229)) ([620f5bf](https://github.com/riadmaouchi/PricingDemo/commit/620f5bf1ee2a077f37d98234b6dffe526a30dc1e))


### Performance

* **quoting:** a request watches only the options of its legs ([#237](https://github.com/riadmaouchi/PricingDemo/issues/237)) ([75e4f5c](https://github.com/riadmaouchi/PricingDemo/commit/75e4f5c0a1ee81f1e03a1f90ba761f82c7139abc))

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
