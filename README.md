[![Build and Test](https://github.com/launchdarkly/openfeature-dotnet-server/actions/workflows/ci.yml/badge.svg)](https://github.com/launchdarkly/openfeature-dotnet-server/actions/workflows/ci.yml)

# LaunchDarkly OpenFeature provider for the Server-Side SDK for .NET

This provider allows for using LaunchDarkly with the OpenFeature SDK for .NET.

This provider is designed primarily for use in multi-user systems such as web servers and applications. It follows the server-side LaunchDarkly model for multi-user contexts. It is not intended for use in desktop and embedded systems applications.

# LaunchDarkly overview

[LaunchDarkly](https://www.launchdarkly.com) is a feature management platform that serves trillions of feature flags daily to help teams build better software, faster. [Get started](https://docs.launchdarkly.com/home/getting-started) using LaunchDarkly today!

[![Twitter Follow](https://img.shields.io/twitter/follow/launchdarkly.svg?style=social&label=Follow&maxAge=2592000)](https://twitter.com/intent/follow?screen_name=launchdarkly)

## Supported .NET versions

This version of the SDK is built for the following targets:
* .NET 6.0: runs on .NET 6.0 and above.
* .NET Framework 4.7.1: runs on .NET Framework 4.7.1 and above.
* .NET Standard 2.0: runs in any project that is targeted to .NET Standard 2.x rather than to a specific runtime platform.

While these are the minimum supported versions, you should use the latest patched version of a supported .NET release.

## Feature matrix

This matrix mirrors the [feature matrix of the OpenFeature SDK for .NET](https://github.com/open-feature/dotnet-sdk#-features) and describes what this provider supports. Rows which are not supported state whether the limitation comes from the OpenFeature .NET SDK or from the provider.

| Status | Feature                             | Notes                                                                                                                                                                                                                     |
|--------|-------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| ✅      | Providers                           | Evaluates boolean, string, integer, double, and structure values through the LaunchDarkly .NET SDK.                                                                                                                       |
| ✅      | Targeting                           | The `EvaluationContext` is converted to a LaunchDarkly single or multi-context. See [OpenFeature Specific Considerations](#openfeature-specific-considerations).                                                           |
| ✅      | Hooks                               | Hooks are registered on the OpenFeature API and client; the provider requires no additional support and its results are visible to hooks, including [flag metadata](#flag-metadata).                                       |
| ✅      | Tracking                            | `Track` sends a LaunchDarkly custom event for the evaluation context, with the tracking event value and remaining details attached.                                                                                         |
| ✅      | Logging                             | The provider logs through the logging configuration of the `Configuration` it is given.                                                                                                                                   |
| ✅      | Domains                             | Domains bind clients to providers in the OpenFeature SDK; a separate provider instance may be registered per domain.                                                                                                       |
| ✅      | Eventing                            | LaunchDarkly data source status changes are emitted as `PROVIDER_READY`, `PROVIDER_STALE`, and `PROVIDER_ERROR`. Flag changes are emitted as `PROVIDER_CONFIGURATION_CHANGED` with the changed flag key.                    |
| ✅      | Initialization                      | By default, the configured start wait applies only to client construction. OpenFeature initialization continues waiting for readiness or permanent failure. Pass an explicit start wait to `Provider(Configuration, TimeSpan)` to bound initialization. OpenFeature 2.10.0+ supports canceling the wait with a token passed to `SetProviderAsync`. |
| ✅      | Shutdown                            | `ShutdownAsync` closes the LaunchDarkly client. A closed client cannot be restarted, so a new provider instance is required afterward.                                                                                     |
| ✅      | Transaction Context Propagation     | Provided by the OpenFeature SDK, which merges the transaction context into the evaluation context before the provider is called; no provider support is required.                                                          |
| ✅      | Extending                           | The underlying LaunchDarkly client is available through `GetClient()` for functionality with no OpenFeature equivalent.                                                                                                    |
| ✅      | Multi-Provider (experimental)      | Provided by the OpenFeature SDK; no provider support is required.                                                                                                                                                          |
| ⚠️      | DependencyInjection (experimental) | Not yet supported by this provider: [#48](https://github.com/launchdarkly/openfeature-dotnet-server/issues/48), [#49](https://github.com/launchdarkly/openfeature-dotnet-server/pull/49).                              |
| ✅      | Flag metadata                       | LaunchDarkly evaluation reason details are returned as OpenFeature flag metadata. See [Flag Metadata](#flag-metadata).                                                                                                     |

<sub>Supported: ✅ | Partially supported: ⚠️ | Not supported: ❌</sub>

## Getting started

### Installation

```bash
dotnet add package LaunchDarkly.ServerSdk
dotnet add package LaunchDarkly.OpenFeature.ServerProvider
dotnet add package OpenFeature
```

### Usage
```csharp
using LaunchDarkly.OpenFeature.ServerProvider;
using LaunchDarkly.Sdk.Server;

var config = Configuration.Builder("my-sdk-key")
    .StartWaitTime(TimeSpan.FromSeconds(10))
    .Build();

var provider = new Provider(config);

// If you need access to the LdClient, then you can use GetClient().
// This can be used for use-cases that are not supported by OpenFeature such as migration flags and track events.
var ldClient = provider.GetClient()

await OpenFeature.Api.Instance.SetProviderAsync(provider);
```

Refer to the [SDK reference guide](https://docs.launchdarkly.com/sdk/server-side/dotnet) for instructions on getting started with using the SDK.

For information on using the OpenFeature client please refer to the [OpenFeature Documentation](https://docs.openfeature.dev/docs/reference/concepts/evaluation-api/).

## OpenFeature Specific Considerations

LaunchDarkly evaluates contexts, and it can either evaluate a single-context, or a multi-context. When using OpenFeature both single and multi-contexts must be encoded into a single `EvaluationContext`. This is accomplished by looking for an attribute named `kind` in the `EvaluationContext`.

There are 4 different scenarios related to the `kind`:
1. There is no `kind` attribute. In this case the provider will treat the context as a single context containing a "user" kind.
2. There is a `kind` attribute, and the value of that attribute is "multi". This will indicate to the provider that the context is a multi-context.
3. There is a `kind` attribute, and the value of that attribute is a string other than "multi". This will indicate to the provider a single context of the kind specified.
4. There is a `kind` attribute, and the attribute is not a string. In this case the value of the attribute will be discarded, and the context will be treated as a "user". An error message will be logged.

The `kind` attribute should be a string containing only contain ASCII letters, numbers, `.`, `_` or `-`.

The OpenFeature specification allows for an optional targeting key, but LaunchDarkly requires a key for evaluation. A targeting key must be specified for each context being evaluated. It may be specified using either `targetingKey`, as it is in the OpenFeature specification, or `key`, which is the typical LaunchDarkly identifier for the targeting key. If a `targetingKey` and a `key` are specified, then the `targetingKey` will take precedence.

The targeting key may also be specified using `SetTargetingKey`. Currently, if `SetTargetingKey` is used, and a `targetingKey` attribute exists, then the attribute will be used instead.

There are several other attributes which have special functionality within a single or multi-context. 
- A key of `privateAttributes`. Must be an array of string values. [Equivalent to the 'Private' builder method in the SDK.](https://launchdarkly.github.io/dotnet-server-sdk/api/LaunchDarkly.Sdk.ContextBuilder.html#LaunchDarkly_Sdk_ContextBuilder_Private_System_String___)
- A key of `anonymous`. Must be a boolean value.  [Equivalent to the 'Anonymous' builder method in the SDK.](https://launchdarkly.github.io/dotnet-server-sdk/api/LaunchDarkly.Sdk.Context.html#LaunchDarkly_Sdk_Context_Anonymous)
- A key of `name`. Must be a string. [Equivalent to the 'Name' builder method in the SDK.](https://launchdarkly.github.io/dotnet-server-sdk/api/LaunchDarkly.Sdk.ContextBuilder.html#LaunchDarkly_Sdk_ContextBuilder_Name_System_String_)

### Examples

#### A single user context

```csharp
var evaluationContext = EvaluationContext.Builder()
  .Set("targetingKey", "my-user-key") // Could also use "key" instead of "targetingKey".
  .Build();
```

#### A single context of kind "organization"

```csharp
var evaluationContext = EvaluationContext.Builder()
  .Set("kind", "organization")
  .Set("targetingKey", "my-org-key") // Could also use "key" instead of "targetingKey".
  .Build();
```

#### A multi-context containing a "user" and an "organization"

```csharp
var evaluationContext = EvaluationContext.Builder()
  .Set("kind", "multi") // Lets the provider know this is a multi-context
  // Every other top level attribute should be a structure representing
  // individual contexts of the multi-context.
  // (non-conforming attributes will be ignored and a warning logged).
  .Set("organization", new Structure(new Dictionary<string, Value>
  {
    {"targetingKey", new Value("my-org-key")},
    {"name", new Value("the-org-name")},
    {"myCustomAttribute", new Value("myAttributeValue")}
  }))
  .Set("user", new Structure(new Dictionary<string, Value> {
    {"targetingKey", new Value("my-user-key")},
  }))
  .Build();
```

#### Setting private attributes in a single context

```csharp
var evaluationContext = EvaluationContext.Builder()
  .Set("kind", "organization")
  .Set("name", "the-org-name")
  .Set("targetingKey", "my-org-key")
  .Set("anonymous", true)
  .Set("myCustomAttribute", "myCustomValue")
  .Set("privateAttributes", new Value(new List<Value>{new Value("myCustomAttribute")}))
  .Build();
```

#### Setting private attributes in a multi-context

```csharp
var evaluationContext = EvaluationContext.Builder()
  .Set("kind", "multi")
  .Set("organization", new Structure(new Dictionary<string, Value>
  {
    {"targetingKey", new Value("my-org-key")},
    {"name", new Value("the-org-name")},
    // This will ONLY apply to the "organization" attributes.
    {"privateAttributes", new Value(new List<Value>{new Value("myCustomAttribute")})}
    // This attribute will be private.
    {"myCustomAttribute", new Value("myAttributeValue")},
  }))
  .Set("user", new Structure(new Dictionary<string, Value> {
    {"targetingKey", new Value("my-user-key")},
    {"anonymous", new Value(true)},
    // This attribute will not be private.
    {"myCustomAttribute", new Value("myAttributeValue")},
  }))
  .Build();
```

### Flag Metadata

Evaluations include flag metadata for the LaunchDarkly specific parts of the evaluation result which have no OpenFeature equivalent. Each entry is absent when it does not apply to the evaluation.

| Key                 | Type    | Description                                                            |
|---------------------|---------|------------------------------------------------------------------------|
| `variationIndex`    | integer | The index of the returned variation. Absent for default values.         |
| `inExperiment`      | boolean | Present, and `true`, when the evaluation was part of an experiment.     |
| `ruleIndex`         | integer | The index of the rule that matched.                                    |
| `ruleId`            | string  | The identifier of the rule that matched.                               |
| `prerequisiteKey`   | string  | The key of the prerequisite flag that failed.                           |
| `bigSegmentsStatus` | string  | The status of the Big Segments query made during the evaluation.        |

```csharp
var details = await client.GetBooleanDetailsAsync("my-flag", false, evaluationContext);
var inExperiment = details.FlagMetadata.GetBool("inExperiment") ?? false;
```

### Advanced Usage

#### Asynchronous Initialization

With `new Provider(config)` or `new Provider(sdkKey)`, the LaunchDarkly SDK waits during construction (up to 10 seconds by default). If the client is still starting, `SetProviderAsync` continues waiting until the data source becomes valid, fails permanently, or the provider is shut down. To skip the construction wait but still await readiness with `SetProviderAsync`, set `StartWaitTime(TimeSpan.Zero)` on the configuration and use `new Provider(config)`.

To bound initialization, opt in with `new Provider(config, startWait)`. A finite start wait overrides the configuration, and the provider does not wait again after construction. If the client is not ready when the provider initializes, `SetProviderAsync` completes without throwing; OpenFeature sets the provider status to `ERROR` and emits `PROVIDER_ERROR`. The provider emits `PROVIDER_READY` if the client becomes ready later.

```csharp
var provider = new Provider(config, startWait: TimeSpan.FromSeconds(5));
await OpenFeature.Api.Instance.SetProviderAsync(provider);
```

Pass `TimeSpan.Zero` to this overload to skip both waits:

```csharp
var provider = new Provider(config, TimeSpan.Zero);
```

Passing `Timeout.InfiniteTimeSpan` to this overload skips the construction wait and moves the indefinite wait to `SetProviderAsync`:

```csharp
var provider = new Provider(config, Timeout.InfiniteTimeSpan);
await OpenFeature.Api.Instance.SetProviderAsync(provider);
```

**Do not wait indefinitely for initialization.** A network outage or a rejected SDK key can hold up application startup or provider replacement indefinitely. Starting with LaunchDarkly .NET SDK 8.17.0, a rejected key is retried rather than failing permanently. A finite timeout lets your application start with fallback values while the [LaunchDarkly SDK continues trying to connect in the background](https://launchdarkly.github.io/dotnet-core/pkgs/sdk/server/api/LaunchDarkly.Sdk.Server.LdClient.html#LaunchDarkly_Sdk_Server_LdClient__ctor_LaunchDarkly_Sdk_Server_Configuration__remarks). If you need to bound just the asynchronous wait, OpenFeature 2.10.0 and later let you pass a cancellation token with a deadline to `SetProviderAsync`. On earlier versions, use the explicit constructor overload with a finite start wait.

OpenFeature records the initialization outcome separately from data source events. If the data source changes state at the same time, the initialization outcome can overwrite the newer status. This can leave OpenFeature reporting `ERROR` after the data source becomes valid, or `READY` after it becomes interrupted or goes off, until a later status event updates it.

#### Provider Shutdown

This provider cannot be re-initialized after being shutdown. This will not impact typical usage, as the LaunchDarkly provider will be set once and used throughout the execution of the application. If you remove the LaunchDarkly Provider, by replacing the default provider or any named providers aliased to the LaunchDarkly provider, then you must create a new provider instance.

```csharp
var ldProvider = new Provider(config);

await OpenFeature.Api.Instance.SetProviderAsync(ldProvider);
await OpenFeature.Api.Instance.SetProviderAsync(new SomeOtherProvider());
// The LaunchDarkly provider will be shut down and SomeOtherProvider will start handling requests.

// This provider has been shut down and cannot be initialized again.
await OpenFeature.Api.Instance.SetProviderAsync(ldProvider);

// Instead you should create a new provider.
var ldProvider2 = new Provider(config);
await OpenFeature.Api.Instance.SetProviderAsync(ldProvider2);

```


## Learn more

Read our [documentation](http://docs.launchdarkly.com) for in-depth instructions on configuring and using LaunchDarkly. You can also head straight to the [complete reference guide for this SDK](https://docs.launchdarkly.com/sdk/server-side/dotnet).

The authoritative description of all properties and methods is in the [dotnet documentation](https://launchdarkly.github.io/dotnet-server-sdk/).

## Contributing

We encourage pull requests and other contributions from the community. Check out our [contributing guidelines](CONTRIBUTING.md) for instructions on how to contribute to this SDK.

## About LaunchDarkly

* LaunchDarkly is a continuous delivery platform that provides feature flags as a service and allows developers to iterate quickly and safely. We allow you to easily flag your features and manage them from the LaunchDarkly dashboard.  With LaunchDarkly, you can:
    * Roll out a new feature to a subset of your users (like a group of users who opt-in to a beta tester group), gathering feedback and bug reports from real-world use cases.
    * Gradually roll out a feature to an increasing percentage of users, and track the effect that the feature has on key metrics (for instance, how likely is a user to complete a purchase if they have feature A versus feature B?).
    * Turn off a feature that you realize is causing performance problems in production, without needing to re-deploy, or even restart the application with a changed configuration file.
    * Grant access to certain features based on user attributes, like payment plan (eg: users on the ‘gold’ plan get access to more features than users in the ‘silver’ plan). Disable parts of your application to facilitate maintenance, without taking everything offline.
* LaunchDarkly provides feature flag SDKs for a wide variety of languages and technologies. Read [our documentation](https://docs.launchdarkly.com/sdk) for a complete list.
* Explore LaunchDarkly
    * [launchdarkly.com](https://www.launchdarkly.com/ "LaunchDarkly Main Website") for more information
    * [docs.launchdarkly.com](https://docs.launchdarkly.com/  "LaunchDarkly Documentation") for our documentation and SDK reference guides
    * [apidocs.launchdarkly.com](https://apidocs.launchdarkly.com/  "LaunchDarkly API Documentation") for our API documentation
    * [blog.launchdarkly.com](https://blog.launchdarkly.com/  "LaunchDarkly Blog Documentation") for the latest product updates
