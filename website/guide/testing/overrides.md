---
description: CocoarTestConfiguration with AsyncLocal isolation, ReplaceConfiguration vs AppendConfiguration, independent ReplaceSecretsSetup with AllowPlaintext for parallel-safe tests
---

# Test Overrides

`CocoarTestConfiguration` lets you replace or extend configuration in tests without touching real files, environment variables, or HTTP endpoints. It uses `AsyncLocal<T>` for isolation — each test gets its own configuration context, parallel-safe.

## Replace vs Append

### ReplaceConfiguration

Skips all original rules. Only your test rules execute:

```csharp
using var _ = CocoarTestConfiguration.ReplaceConfiguration(rule => [
    rule.For<DbConfig>().FromStatic(_ => new DbConfig
    {
        ConnectionString = "Server=localhost;Database=test"
    })
]);

// ConfigManager now uses only the test rule
```

Use this when:
- Original providers would fail in the test environment (missing files, unreachable URLs)
- You want complete isolation from real configuration

### AppendConfiguration

Original rules execute first, then your test rules overlay on top (last-write-wins merge):

```csharp
using var _ = CocoarTestConfiguration.AppendConfiguration(rule => [
    rule.For<AppSettings>().FromStatic(_ => new AppSettings
    {
        MaxRetries = 999
    })
]);

// Original AppSettings rules run first, then test values merge over them
```

Use this when:
- You only need to override specific values
- You want the rest of the configuration to behave normally

## Secrets Override

Secrets setup is overridden independently from rules. You can combine it with either mode:

```csharp
// Replace rules + allow plaintext secrets
using var _ = CocoarTestConfiguration
    .ReplaceConfiguration(rule => [...])
    .ReplaceSecretsSetup(s => s.AllowPlaintext());

// Only override secrets, keep original rules
using var _ = CocoarTestConfiguration
    .ReplaceSecretsSetup(s => s.AllowPlaintext());
```

`AllowPlaintext()` is the most common test override — it skips encryption so you can use plain JSON values in test configuration.

## Setup Override <Badge type="info" text="ADV" />

You can also override the setup (DI registration customization) alongside rules:

```csharp
using var _ = CocoarTestConfiguration.ReplaceConfiguration(
    rules: rule => [
        rule.For<AppSettings>().FromStatic(_ => new AppSettings { LogLevel = "Debug" })
    ],
    setup: setup => [
        setup.ConcreteType<AppSettings>().AsSingleton()
    ]);
```

## Disposal

The `using` pattern ensures cleanup. Disposing the scope makes the context active again that was active before it — or none, if there was none — even on exception:

```csharp
[Fact]
public async Task MyTest()
{
    using var _ = CocoarTestConfiguration.ReplaceConfiguration(rule => [...]);

    // Test code — configuration is overridden here
    // ...

} // No test context is active again here
```

### Nested scopes

Scopes nest. An inner override is used on its own — it is not merged with the outer one — and when it is disposed, the outer one is active again:

```csharp
using var outer = CocoarTestConfiguration.Apply(fixture.TestContext);

using (CocoarTestConfiguration.ReplaceConfiguration(rule => [...]))
{
    // Only the inner override is active here
}

// fixture.TestContext is active again
```

This applies to every way of activating a context: `Apply`, `ReplaceConfiguration`, `AppendConfiguration` and `ReplaceSecretsSetup`. Chained calls on one builder (`.ReplaceConfiguration(...).ReplaceSecretsSetup(...)`) count as one activation: disposing the builder restores the context from before its first call. A `new TestOverrideBuilder()` never activates anything, so disposing it changes nothing.

Dispose scopes in the reverse order of their activation, as `using` does. A scope that is no longer the active one does nothing when disposed: if an outer scope is disposed while an inner one is active, the inner one stays active, and disposing it then restores the outer context. Disposing a scope twice is harmless.

`CocoarTestConfiguration.Clear()` is a hard reset: it removes every active context at once, and scopes disposed afterwards restore nothing.

## How It Works

1. `CocoarTestConfiguration` stores a `TestConfigurationContext` in an `AsyncLocal<T>`
2. The context flows through `async`/`await` chains automatically
3. When `ConfigManager` initializes, it checks `CocoarTestConfiguration.IsActive`
4. If active, it uses the test rules (Replace or Append mode) instead of or in addition to the configured rules
5. Each test's `AsyncLocal` is isolated — parallel tests don't interfere
