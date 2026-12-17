# Changelog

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
