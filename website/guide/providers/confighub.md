---
description: Cocoar.Configuration.ConfigHub provider — authenticated snapshots, ETag validation, SSE invalidation, reconnect reconciliation, polling fallback, dynamic endpoints, and reported dimensions with warning handling
---

# ConfigHub Provider

`Cocoar.Configuration.ConfigHub` connects an application to a ConfigHub delivery endpoint. It is a ConfigHub-specific integration; use the [generic HTTP provider](/guide/providers/http-polling) for other HTTP configuration services.

```shell
dotnet add package Cocoar.Configuration.ConfigHub
```

```csharp
using Cocoar.Configuration.ConfigHub;

builder.AddCocoarConfiguration(configuration => configuration
    .UseConfiguration(rule =>
    [
        rule.For<AppSettings>().FromFile("appsettings.json"),
        rule.For<AppSettings>().FromConfigHub(
            "https://config.example/api/config/my-product/my-app",
            Environment.GetEnvironmentVariable("CONFIGHUB_DELIVERY_TOKEN")!),
    ]));
```

The delivery URL is the one ConfigHub shows for an access: `/api/config/{product-slug}/{access-slug}`. The provider treats it as opaque and only appends `/capabilities`, `/schema` and `/encryption-key` for registration.

The local file supplies defaults. The later ConfigHub layer overrides the properties present in its snapshot and participates in the normal atomic merge and notification pipeline.

## Configuration Classes

Each typed rule requests one root object using `typeof(T).Name`. For
`AppSettings`, ConfigHub stores a document such as:

```json
{
  "AppSettings": { "Message": "Hello" },
  "MailSettings": { "Host": "smtp.example" }
}
```

ConfigHub merges the product, dimension and access documents first, then returns
only `AppSettings` to the rule. A missing class returns `{}`, preserving lower
layer defaults. Use an alias when the external name should stay independent of
the .NET type name:

```csharp
rule.For<AppSettings>().FromConfigHub(deliveryUrl, deliveryToken, alias: "Application")
// Or: new ConfigHubRuleOptions(deliveryUrl, deliveryToken, alias: "Application")
```

The alias is one literal root property, including when it contains punctuation.
Delivery and automatic schema registration use the same key. Two different types
with the same simple name at one endpoint need different aliases.

`FromConfigHub` returns the same rule builder as every other provider, so
`Required`, `When`, `Named`, `Select` and `MountAt` behave as usual. The class
key decides which object ConfigHub returns; `Select` and `MountAt` then apply to
that object on the client:

```csharp
// The settings lie below "Mail" inside the class "Shared".
rule.For<MailSettings>().FromConfigHub(deliveryUrl, deliveryToken, alias: "Shared").Select("Mail")

// The class "Storage" is delivered on its own, but binds to AppSettings.Storage.
rule.For<AppSettings>().FromConfigHub(deliveryUrl, deliveryToken, alias: "Storage").MountAt("Storage")
```

Most rules need neither: one class per type is the simple case.

## Server-Owned Contract

ConfigHub owns the language-neutral HTTP/SSE contract. Use the
[Provider API Git entry point](https://github.com/cocoar-dev/ConfigHub/blob/develop/docs/api/index.md)
for the normative protocol, OpenAPI document, current integration branches and
review instructions. The Configuration team owns this provider and its optional
manager extension; server and NuGet versions evolve independently.

## Delivery Protocol

The provider treats the JSON snapshot as the only authoritative configuration:

1. It fetches the endpoint with `Accept: application/json`, `Authorization: Bearer <delivery-token>` and `ConfigHub-Class: <URL-escaped class name or alias>`.
2. It stores the response ETag and opens the same endpoint with `Accept: text/event-stream`.
3. An SSE event containing a `data` field invalidates the snapshot; the event payload itself is never parsed as configuration.
4. The provider conditionally refetches with `If-None-Match`. A `304 Not Modified` produces no configuration update.
5. Every SSE reconnect starts with a conditional refetch, closing the gap for events missed while disconnected.

SSE reconnects use exponential backoff. A periodic conditional poll can run alongside it as an additional safety net.

Invalidations are access-wide and carry no class, so all rules reading from one delivery URL share a
single SSE connection, however many classes they request. An invalidation, and every reconnect, makes
each of those rules refetch its own class conditionally. The connection carries only the bearer token;
class and dimensions stay on the snapshot requests, and snapshot ETags include the selected class. The
connection closes when the last rule using the URL is gone or the manager is disposed.

Three different delivery URLs mean three connections. Rules that use one URL with different tokens
never share a connection; that combination is logged as a warning, because it is usually a mistake.

The low-level `ConfigHubProviderQueryOptions` can omit `classKey` for legacy full-document
delivery; typed rules always set it.

## Options

| Option | Default | Description |
|---|---|---|
| `url` | Required | Absolute HTTP or HTTPS ConfigHub delivery URL |
| `deliveryToken` | Required | Bearer token for the delivery endpoint |
| `alias` | `typeof(T).Name` | Optional root property key used for delivery and registration |
| `fallbackPollInterval` | `null` | Optional conditional poll running alongside SSE |
| `sseReadIdleTimeout` | `null` | Reconnect if neither events nor keep-alive lines arrive in this interval |
| `handler` | `null` | Optional caller-owned `HttpMessageHandler`, useful for custom transport or tests |
| `dimensions` | none | Key/value pairs the client reports with every request (see [Reported Dimensions](#reported-dimensions)) |
| `warningMode` | `Warn` | `Warn` or `Fail` — how warnings about the reported dimensions are treated |
| `onWarnings` | `null` | Callback invoked when the warnings returned by ConfigHub change |

Intervals must be greater than zero. The provider never disposes a supplied handler.

## Required Configuration

Mark the ConfigHub layer required when the application must not start without a successful initial snapshot:

```csharp
rule.For<AppSettings>()
    .FromConfigHub(deliveryUrl, deliveryToken)
    .Required()
```

This makes endpoint, authentication, and initial download failures fail startup through Cocoar.Configuration's normal required-rule behavior. Without `.Required()`, lower layers can continue to provide defaults according to the optional-rule policy.

## Dynamic Endpoints and Token Rotation

Endpoint and token can depend on configuration established by earlier rules:

```csharp
rule =>
[
    rule.For<DeploymentSettings>().FromEnvironment("DEPLOYMENT_"),
    rule.For<AppSettings>().FromConfigHub(accessor =>
    {
        var deployment = accessor.GetConfig<DeploymentSettings>()!;
        return new ConfigHubRuleOptions(
            $"https://config.example/api/config/{deployment.Product}/{deployment.Access}",
            deployment.DeliveryToken,
            fallbackPollInterval: TimeSpan.FromMinutes(5));
    }),
]
```

When the endpoint or token changes, Cocoar.Configuration rebuilds the query and its live subscription. The delivery token is excluded from serialized rule identity and provider diagnostics; a SHA-256 fingerprint provides change identity without serializing the credential itself.

## Reported Dimensions

A ConfigHub product can let the client report the value of some dimensions — typically
where the process actually runs, such as the server — while others (for example the
customer) are defined centrally by the access. Report them as key/value pairs; not every
product needs the same ones:

```csharp
rule.For<AppSettings>().FromConfigHub(
    new ConfigHubRuleOptions(deliveryUrl, deliveryToken)
        .WithDimension("server", Environment.MachineName))
```

Values that depend on other configuration use the config-aware overload:

```csharp
rule.For<AppSettings>().FromConfigHub(accessor =>
    new ConfigHubRuleOptions(deliveryUrl, deliveryToken)
        .WithDimension("server", Environment.MachineName)
        .WithDimension("region", accessor.GetConfig<HostInfo>()!.Region))
```

The provider sends them with every snapshot request as
`ConfigHub-Dimension: region=eu, server=APPDEV01` (values URL-escaped). They are part of
the query identity: when a config-aware rule computes different values, the
subscription is rebuilt. An empty value removes the dimension.

### Client Identity

Every snapshot and stream request also says which process is asking:

| Header | Default | Shown in ConfigHub |
|---|---|---|
| `ConfigHub-Instance` | `Environment.MachineName` | One entry per instance of the access: last seen, reported dimensions, delivered ETag, online while its stream is open |
| `ConfigHub-Client-Version` | The entry assembly's version (as schema registration reports it) | "runs on X, schema from Y" on the access's connection |

Both are informative: they never change what is delivered. In containers, name the pod
instead of the machine (a null argument keeps the default); an empty string stops sending a value:

```csharp
rule.For<AppSettings>().FromConfigHub(
    new ConfigHubRuleOptions(deliveryUrl, deliveryToken)
        .WithClientIdentity(instance: Environment.GetEnvironmentVariable("POD_NAME"), clientVersion: "2026.12.1"))
```

Both values belong to the provider's connection options (`ConfigHubProviderOptions.Instance`,
`ClientVersion`): rules with different values do not share a provider. Values must be printable
ASCII, at most 100 (instance) or 80 (version) characters; others are rejected. A default that
does not fit (for example a non-ASCII machine name) is not sent.

### Warnings

ConfigHub still delivers when a reported dimension is missing, unknown or not allowed for
the access — without the affected layer — and says so in the `ConfigHub-Warning`
response header, for example `missing=server` or `unknown=server:APPTEST03`. The response
body remains the plain configuration.

What a warning means is the application's decision:

| Mode | Behavior |
|---|---|
| `ConfigHubWarningMode.Warn` (default) | Log the warnings (once per change), invoke `onWarnings`, keep the delivered configuration. |
| `ConfigHubWarningMode.Fail` | Treat the fetch as failed. With `.Required()` startup fails; an optional rule is reported as failed and configuration health becomes degraded. Later fetches with warnings are retried like other delivery errors. |

```csharp
rule.For<AppSettings>().FromConfigHub(
        new ConfigHubRuleOptions(deliveryUrl, deliveryToken)
            .WithDimension("server", Environment.MachineName)
            .WithWarnings(ConfigHubWarningMode.Fail))
    .Required()
```

## Schema and Secrets Registration

Besides fetching, a client can tell ConfigHub two things about itself, so ConfigHub renders a typed
form and can address [secrets](../secrets/overview.md) to it:

- **the JSON Schema** of the settings it binds, and
- **the public key** it opens secrets with.

Opt in once; both are derived from what the configuration already declares:

```csharp
builder.AddCocoarConfiguration(c => c
    .UseConfiguration(rules =>
    [
        rules.For<StorageSettings>().FromConfigHub(
            new ConfigHubRuleOptions(deliveryUrl, deliveryToken, alias: "Storage")),
        rules.For<MailSettings>().FromConfigHub(deliveryUrl, deliveryToken),
    ])
    .UseSecretsSetup(s => s.UseCertificateFromFile("certs/secrets.pfx"))
    .UseConfigHubRegistration(clientName: "MyApp"));
```

`UseConfigHubRegistration()` is an optional extension in the ConfigHub package,
not part of the core manager or individual rules. Name and version default to the
entry assembly. Destinations, bearer tokens and custom transports are taken from
active `FromConfigHub` rules; there is no second endpoint configuration.

After the manager is built, a background worker groups those rules by endpoint
and credential and requests `GET {deliveryUrl}/capabilities` using that credential.
Protocol version 1 advertises `Features` such as `schema` and `encryption-key`.
Only advertised functions are used. Missing discovery endpoints (`404`/`501`) or
unknown protocol versions enable no upstream functions; normal delivery still works.
The current ConfigHub server accepts all implemented functions, without licensing.
A future server can restrict both discovery and receiving endpoints independently
of configuration delivery. Telemetry and feature-flag reports are not implemented
or advertised yet.

When `schema` is available, each active rule contributes its type under the same
class key used for delivery. Inactive rules and other providers contribute nothing.
The schema is always the full type named in `For<T>()`; `Select` and `MountAt`
do not change what is registered.
When `encryption-key` is available and secrets are configured, only the public key
is reported. Successful unchanged reports are suppressed for this manager lifetime;
capabilities, active rules, endpoint/token changes and key changes are rediscovered
every five minutes. Failed reports are retried; each target fails independently.
Disposing the manager cancels the worker and in-flight requests. Async disposal waits
for it to stop. Caller-owned transports are never disposed by registration.

```csharp
.UseConfigHubRegistration(new ConfigHubRegistrationOptions
{
    ClientName = "MyApp",
    ClientVersion = "1.0.0",
    RefreshInterval = TimeSpan.FromMinutes(5),
    RequestTimeout = TimeSpan.FromSeconds(15),
})
```

Registration never makes configuration required and does not delay startup.
Omit the extension for configuration delivery alone.

The schema root contains only nonnullable class objects, never direct scalar
settings. Local `$ref` paths from exported types are rebased under their class
keys. Nested properties retain their own nullability and secret metadata.

### What the Schema Describes

The schema is derived from the configuration types alone, and lists what can be bound, written the
way every source writes it:

- **Enums** are string enums with their member names (`"enum": ["InMemory", "Smtp", "Postmark"]`),
  also as list items and dictionary values. A nullable enum is `anyOf` of those names and `null`.
- **Computed properties** without a setter are left out; constructor-bound properties of records stay.
- **`required` members** are listed as `required`.

### Secrets in the Schema

`Secret<T>` properties appear in the schema as the schema of `T`, marked with
`"x-cocoar-secret": true` (`SecretJsonSchema`), so ConfigHub encrypts what is entered and stores only
the `cocoar.secret` envelope.

::: warning Plain-string secrets are reported as plain text fields
The type decides: only `Secret<T>` is marked. A password, token or connection string that is still a
`string` is reported as an ordinary text field, so an editor shows and stores it in the clear. Move
such settings to `Secret<T>` before enabling registration.
:::

The key is never created implicitly — generate it once per instance with
`cocoar-secrets generate-cert -o certs/secrets.pfx` ([CLI](../secrets/cli.md)). Without a key, no key
is reported and secrets stay closed.

For full control, the same calls are available directly: `ConfigHubRegistration.BuildSchema`,
`RegisterSchemaAsync`, `ReportEncryptionKeyAsync`, and `ConfigManager.GetCurrentEncryptionKey()`.

## Transport Customization

Pass a caller-owned handler for mutual TLS, proxy settings, or a custom `DelegatingHandler` chain:

```csharp
var handler = new HttpClientHandler();
handler.ClientCertificates.Add(clientCertificate);

rule.For<AppSettings>().FromConfigHub(
    deliveryUrl,
    deliveryToken,
    handler: handler)
```

Rules that pass the same handler object share one provider, and with it one SSE connection per delivery URL. A different handler object gets its own provider, so unrelated rules never share transport state.
