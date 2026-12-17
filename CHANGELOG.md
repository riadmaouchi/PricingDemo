# Changelog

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
