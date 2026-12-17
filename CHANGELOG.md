# Change log

All notable changes to the LaunchDarkly OpenFeature provider for the Server-Side SDK for .NET will be documented in this file. This project adheres to [Semantic Versioning](http://semver.org).

## [3.1.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/3.0.0...3.1.0) (2026-12-17)


### Features

* Add a start wait time option for initialization ([4ad7763](https://github.com/launchdarkly/openfeature-dotnet-server/commit/4ad7763ff53fa73482c70877902a3b81070a1bf1))


### Bug Fixes

* Keep the previous initialization behavior for Provider(Configuration) ([#95](https://github.com/launchdarkly/openfeature-dotnet-server/issues/95)) ([6e6765a](https://github.com/launchdarkly/openfeature-dotnet-server/commit/6e6765a0d9eded7f97fcec97787ab9587ea3caf1))

## [3.0.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.3.3...3.0.0) (2026-11-30)


### ⚠ BREAKING CHANGES

* Disabled and directly targeted evaluations now return `DISABLED` and `TARGETING_MATCH` in `ResolutionDetails.Reason` instead of `OFF` and `TARGET_MATCH`. Applications and hooks comparing the previous strings must update their comparisons.

### Bug Fixes

* Align evaluation reason and error mappings with OFP ([#79](https://github.com/launchdarkly/openfeature-dotnet-server/issues/79)) ([6b9e003](https://github.com/launchdarkly/openfeature-dotnet-server/commit/6b9e0038f1c4f38baefebd390bb0c4e7ddef99c7))

## [2.3.3](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.3.2...2.3.3) (2026-11-18)


### Bug Fixes

* Ignore nested kind attributes in multi-kind contexts ([#84](https://github.com/launchdarkly/openfeature-dotnet-server/issues/84)) ([e1715b5](https://github.com/launchdarkly/openfeature-dotnet-server/commit/e1715b5ad50f9dc2309a4cfed896b53026bfcd39))
* Log invalid context kinds at error level ([#81](https://github.com/launchdarkly/openfeature-dotnet-server/issues/81)) ([43e1f94](https://github.com/launchdarkly/openfeature-dotnet-server/commit/43e1f948c0a920464c8de61215867d2ab940ccdb))
* Preserve UTC instants when converting date values ([#80](https://github.com/launchdarkly/openfeature-dotnet-server/issues/80)) ([7592102](https://github.com/launchdarkly/openfeature-dotnet-server/commit/75921027db7f6835616dcd9b8a2e8e6b4a0b4245))

## [2.3.2](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.3.1...2.3.2) (2026-10-23)


### Bug Fixes

* Honor the cancellation token when waiting for initialization ([#72](https://github.com/launchdarkly/openfeature-dotnet-server/issues/72)) ([0e6432d](https://github.com/launchdarkly/openfeature-dotnet-server/commit/0e6432dc53adb9a91b471932d4c640d34587267c))
* Include an error type in provider error events ([#73](https://github.com/launchdarkly/openfeature-dotnet-server/issues/73)) ([4f64d9c](https://github.com/launchdarkly/openfeature-dotnet-server/commit/4f64d9cfcef5ee373682460c695eb34b89962a97))
* Include the last data source error in provider error and stale events ([#74](https://github.com/launchdarkly/openfeature-dotnet-server/issues/74)) ([8c23f97](https://github.com/launchdarkly/openfeature-dotnet-server/commit/8c23f973c9bf21838b3ce6a2d101e1c5019a8738))

## [2.3.1](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.3.0...2.3.1) (2026-10-02)


### Bug Fixes

* Ignore non-string and empty keys in evaluation context conversion ([#69](https://github.com/launchdarkly/openfeature-dotnet-server/issues/69)) ([3623bff](https://github.com/launchdarkly/openfeature-dotnet-server/commit/3623bffa0d645008220815c378edf4dd3c8ab226))

## [2.3.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.2.0...2.3.0) (2026-08-25)


### Features

* Populate OpenFeature flag metadata from the evaluation reason ([#61](https://github.com/launchdarkly/openfeature-dotnet-server/issues/61)) ([1081b79](https://github.com/launchdarkly/openfeature-dotnet-server/commit/1081b791a06e18a2dbe09bd6ea8dcf99aa0fabe9))

## [2.2.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.1.2...2.2.0) (2026-08-20)


### Features

* Stop waiting for initialization after the configured start wait time ([#60](https://github.com/launchdarkly/openfeature-dotnet-server/issues/60)) ([86e3d27](https://github.com/launchdarkly/openfeature-dotnet-server/commit/86e3d2720790dc0d9efa2971ab9e742d7cea75cd))


### Bug Fixes

* Do not report a permanent data source failure as fatal ([#59](https://github.com/launchdarkly/openfeature-dotnet-server/issues/59)) ([ed29935](https://github.com/launchdarkly/openfeature-dotnet-server/commit/ed2993513380a06043cb1d32554266c54ed26720))

## [2.1.2](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.1.1...2.1.2) (2026-01-08)


### Bug Fixes

* Remove direct dependency on LaunchDarkly.InternalSdk ([#51](https://github.com/launchdarkly/openfeature-dotnet-server/issues/51)) ([ec6a02a](https://github.com/launchdarkly/openfeature-dotnet-server/commit/ec6a02a3d3757192ffb8ebeca6aca5bd95c1779b))

## [2.1.1](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.1.0...2.1.1) (2025-05-13)


### Bug Fixes

* Enable all build targets in Nuget package ([#45](https://github.com/launchdarkly/openfeature-dotnet-server/issues/45)) ([b552adb](https://github.com/launchdarkly/openfeature-dotnet-server/commit/b552adbdf060aebcaad1083cd0e003b5f61312b2))

## [2.1.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/2.0.0...2.1.0) (2025-04-01)


### Features

* Add support for Tracking API  ([a6278a4](https://github.com/launchdarkly/openfeature-dotnet-server/commit/a6278a40f262538c5a4bc18ccc6cf6bd35054a11))
* Bump minimum OpenFeature SDK version to 2.2. ([a6278a4](https://github.com/launchdarkly/openfeature-dotnet-server/commit/a6278a40f262538c5a4bc18ccc6cf6bd35054a11))

## [2.0.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/1.0.0...2.0.0) (2024-08-26)


### ⚠ BREAKING CHANGES

* Support version 2.0 of the OpenFeature SDK. ([#38](https://github.com/launchdarkly/openfeature-dotnet-server/issues/38))

### Features

* Support version 2.0 of the OpenFeature SDK. ([#38](https://github.com/launchdarkly/openfeature-dotnet-server/issues/38)) ([1ebe21c](https://github.com/launchdarkly/openfeature-dotnet-server/commit/1ebe21c8f85aa53f6af45e2331d7a77ca7b089d3))

## [1.0.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/0.8.0...1.0.0) (2024-06-07)


### ⚠ BREAKING CHANGES

* 1.0.0 release. ([#35](https://github.com/launchdarkly/openfeature-dotnet-server/issues/35))

### Features

* 1.0.0 release. ([#35](https://github.com/launchdarkly/openfeature-dotnet-server/issues/35)) ([0440673](https://github.com/launchdarkly/openfeature-dotnet-server/commit/0440673e5640a863832918d2441fb5ad6de3c727))

## [0.8.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/0.7.0...0.8.0) (2024-06-04)


### Features

* Add support for the TargetingKey field and setter. ([#32](https://github.com/launchdarkly/openfeature-dotnet-server/issues/32)) ([c9e6a83](https://github.com/launchdarkly/openfeature-dotnet-server/commit/c9e6a8373e87ce15bca9638bca3d674d355b6be6))

## [0.7.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/0.6.0...0.7.0) (2024-04-08)


### Features

* Require OpenFeature SDK 1.5 or greater. ([#31](https://github.com/launchdarkly/openfeature-dotnet-server/issues/31)) ([2515fcd](https://github.com/launchdarkly/openfeature-dotnet-server/commit/2515fcd4ee21aabedbc79d591949ff57561d569b))
* Update to SDK 8.1.0. Support wrapper headers. ([#29](https://github.com/launchdarkly/openfeature-dotnet-server/issues/29)) ([08c1fa5](https://github.com/launchdarkly/openfeature-dotnet-server/commit/08c1fa5ed97ebaa38c67803563da50c950934452))

## [0.6.0](https://github.com/launchdarkly/openfeature-dotnet-server/compare/0.5.0...0.6.0) (2024-02-23)


### Features

* Add support for configuration changed event. ([#27](https://github.com/launchdarkly/openfeature-dotnet-server/issues/27)) ([3e61faa](https://github.com/launchdarkly/openfeature-dotnet-server/commit/3e61faa8bc0d4f270e88853264dc3dd644c242e2))
* Add support for initialization, shutdown, and provider status events. ([#26](https://github.com/launchdarkly/openfeature-dotnet-server/issues/26)) ([fe8db98](https://github.com/launchdarkly/openfeature-dotnet-server/commit/fe8db9883b2f8ad84dc71c9f8b24e3c61abc9c6d))
* Support the LaunchDarkly for .NET Server-Side 8.x SDK. ([#22](https://github.com/launchdarkly/openfeature-dotnet-server/issues/22)) ([da4a264](https://github.com/launchdarkly/openfeature-dotnet-server/commit/da4a264399825dc4b7ac282b781cc7a3a82fed7c))

## [0.5.0] - 2023-02-14
This version adds support for contexts. For a detailed explanation of contexts please refer to the [LaunchDarkly.ServerSdk 7.0.0 release notes.](https://github.com/launchdarkly/dotnet-server-sdk/releases/tag/7.0.0) The README contains a number of examples demonstrating how to use contexts.

### Changed:
- Upgraded to the `LaunchDarkly.ServerSdk` version `7.0.0`.

## [0.4.0] - 2022-10-28
### Changed:
- Updated to OpenFeature `dotnet-sdk` version `1.0.0`.
- Updated usage instructions in the readme.

## [0.3.0] - 2022-10-17
### Changed:
- Updated to the OpenFeature dotnet-sdk version 0.5.0. (Thanks, [@toddbaert](https://github.com/launchdarkly/openfeature-dotnet-server/pull/13)!)

## [0.2.0] - 2022-10-14
### Changed:
- Updated to the OpenFeature `dotnet-sdk` version `0.4.0`.

## [0.1.0] - 2022-10-07
Initial beta release of the LaunchDarkly OpenFeature provider for the Server-Side SDK for .NET.
