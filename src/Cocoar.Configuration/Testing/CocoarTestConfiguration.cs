using System.Text.Json;
using Cocoar.Configuration.Configure;
using Cocoar.Configuration.Fluent;
using Cocoar.Configuration.Rules;

namespace Cocoar.Configuration.Testing;

/// <summary>
/// Provides test-friendly configuration overrides using AsyncLocal for isolated test contexts.
/// Use this in integration tests to override configuration rules without modifying application code.
/// </summary>
/// <remarks>
/// <para>
/// <b>AsyncLocal Context Behavior:</b> AsyncLocal flows automatically through async/await within the same
/// async context. However, xUnit creates separate async contexts for fixture setup vs test methods.
/// Configuration set in a fixture's <c>InitializeAsync()</c> will NOT be visible in test methods.
/// </para>
/// <para>
/// <b>Solution:</b> For fixture-based patterns, store the <see cref="TestConfigurationContext"/> in the fixture,
/// then call <see cref="Apply"/> in each test class constructor to bridge the context gap.
/// See <see cref="TestConfigurationContext.Replace"/> and <see cref="TestConfigurationContext.Append"/>
/// for convenient factory methods.
/// </para>
/// <para>
/// <b>Nesting:</b> Activations nest. Disposing the scope or builder of an activation makes the context
/// active again that was active before it, so an inner override can be used briefly inside an outer one.
/// Dispose in reverse order of activation; <see cref="Clear"/> discards every activation at once.
/// </para>
/// </remarks>
public static class CocoarTestConfiguration
{
    private static readonly AsyncLocal<Activation?> s_activation = new();

    /// <summary>
    /// Replaces all configured rules with test-specific rules.
    /// Original rules are completely skipped — ideal when providers would fail in test environment.
    /// Returns a <see cref="TestOverrideBuilder"/> that can be further composed (e.g. chaining
    /// <c>.ReplaceSecretsSetup(...)</c>) and acts as a disposable scope.
    /// </summary>
    /// <param name="rules">Function to build test rules using the fluent API.</param>
    /// <param name="setup">Optional function to build test setup using the fluent API.</param>
    /// <returns>An auto-activating builder / disposable scope.</returns>
    /// <example>
    /// <code>
    /// using var _ = CocoarTestConfiguration.ReplaceConfiguration(
    ///     rule => [
    ///         rule.For&lt;DbConfig&gt;().FromStatic(_ => new DbConfig { Connection = testDb })
    ///     ]);
    /// </code>
    /// </example>
    public static TestOverrideBuilder ReplaceConfiguration(
        Func<RulesBuilder, ConfigRule[]> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
        => new TestOverrideBuilder(autoActivate: true).ReplaceConfiguration(rules, setup);

    /// <summary>
    /// Appends test rules to the end of configured rules (last-write-wins).
    /// Original rules execute first, then test rules override specific values.
    /// Returns a <see cref="TestOverrideBuilder"/> that can be further composed and acts as a disposable scope.
    /// </summary>
    /// <param name="rules">Function to build test rules using the fluent API.</param>
    /// <param name="setup">Optional function to build test setup using the fluent API.</param>
    /// <returns>An auto-activating builder / disposable scope.</returns>
    /// <example>
    /// <code>
    /// using var _ = CocoarTestConfiguration.AppendConfiguration(
    ///     rule => [
    ///         rule.For&lt;DbConfig&gt;().FromStatic(_ => new DbConfig { Connection = testDb })
    ///     ]);
    /// </code>
    /// </example>
    public static TestOverrideBuilder AppendConfiguration(
        Func<RulesBuilder, ConfigRule[]> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
        => new TestOverrideBuilder(autoActivate: true).AppendConfiguration(rules, setup);

    /// <summary>
    /// Replaces the secrets setup used during ConfigManager initialization.
    /// Returns a <see cref="TestOverrideBuilder"/> that can be further composed and acts as a disposable scope.
    /// </summary>
    /// <param name="configure">Raw delegate that receives a SecretsBuilder (typed by Secrets package extension).</param>
    /// <returns>An auto-activating builder / disposable scope.</returns>
    public static TestOverrideBuilder ReplaceSecretsSetup(Delegate configure)
        => new TestOverrideBuilder(autoActivate: true).ReplaceSecretsSetupCore(configure);

    /// <summary>
    /// Applies an existing <see cref="TestConfigurationContext"/> to the current async context.
    /// Use this in test class constructors to bridge the AsyncLocal gap between fixtures and test methods.
    /// </summary>
    /// <param name="context">The test configuration context to apply.</param>
    /// <returns>A scope that, when disposed, makes the previously active context active again.</returns>
    /// <example>
    /// <code>
    /// public class MyTests : IClassFixture&lt;IntegrationTestFixture&gt;, IDisposable
    /// {
    ///     public MyTests(IntegrationTestFixture fixture)
    ///     {
    ///         CocoarTestConfiguration.Apply(fixture.TestContext);
    ///     }
    ///
    ///     public void Dispose() => CocoarTestConfiguration.Clear();
    /// }
    /// </code>
    /// </example>
    public static TestConfigurationScope Apply(TestConfigurationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new TestConfigurationScope(Activate(context, owner: null));
    }

    /// <summary>
    /// Clears the test configuration context, restoring normal configuration behavior.
    /// This is a hard reset: every activation is discarded, and scopes or builders disposed
    /// afterwards restore nothing.
    /// </summary>
    public static void Clear()
    {
        s_activation.Value = null;
    }

    /// <summary>
    /// Gets the current test configuration context, if any.
    /// </summary>
    public static TestConfigurationContext? Current => s_activation.Value?.Context;

    /// <summary>
    /// Checks if test configuration is active in the current async context.
    /// </summary>
    public static bool IsActive => s_activation.Value != null;

    /// <summary>
    /// Makes <paramref name="context"/> active on top of the current activation. When the current
    /// activation belongs to <paramref name="owner"/>, it is replaced instead, keeping its predecessor,
    /// so a builder's chained calls stay one level deep.
    /// </summary>
    internal static Activation Activate(TestConfigurationContext context, object? owner)
    {
        var current = s_activation.Value;
        var previous = IsOwnedBy(current, owner) ? current!.Previous : current;
        var activation = new Activation(context, previous, owner);
        s_activation.Value = activation;
        return activation;
    }

    /// <summary>
    /// Makes the predecessor of <paramref name="activation"/> active again, but only while
    /// <paramref name="activation"/> is still the current one: a repeated, out-of-order or post-<see cref="Clear"/>
    /// dispose must not undo activations made after it.
    /// </summary>
    internal static void Deactivate(Activation? activation)
    {
        if (activation is not null && ReferenceEquals(s_activation.Value, activation))
            s_activation.Value = activation.Previous;
    }

    /// <summary>
    /// Makes the predecessor of the current activation active again, but only while that activation
    /// belongs to <paramref name="owner"/>; otherwise does nothing, for the same reasons as
    /// <see cref="Deactivate"/>.
    /// </summary>
    internal static void DeactivateOwnedBy(object owner)
    {
        var current = s_activation.Value;
        if (IsOwnedBy(current, owner))
            s_activation.Value = current!.Previous;
    }

    private static bool IsOwnedBy(Activation? activation, object? owner) =>
        owner is not null && activation is not null && ReferenceEquals(activation.Owner, owner);

    /// <summary>
    /// One activation of a context. Immutable, and a new instance per activation, so execution contexts
    /// that inherited the same chain never share mutable state, and two activations of the same context
    /// instance stay distinguishable. <see cref="Owner"/> is the auto-activating builder that made it,
    /// or <c>null</c> for <see cref="Apply"/>.
    /// </summary>
    internal sealed class Activation(TestConfigurationContext context, Activation? previous, object? owner)
    {
        public TestConfigurationContext Context { get; } = context;
        public Activation? Previous { get; } = previous;
        public object? Owner { get; } = owner;
    }
}

/// <summary>
/// Represents the mode for test configuration override.
/// </summary>
public enum TestConfigurationMode
{
    /// <summary>
    /// Replace all configured rules with test rules (original rules are skipped).
    /// </summary>
    Replace,

    /// <summary>
    /// Append test rules to the end of configured rules (last-write-wins merging).
    /// </summary>
    Append
}

/// <summary>
/// Holds the test configuration context stored in AsyncLocal.
/// </summary>
/// <remarks>
/// Store instances of this class in test fixtures and use <see cref="CocoarTestConfiguration.Apply"/>
/// in test class constructors to bridge the async context gap between fixture setup and test methods.
/// Use <see cref="TestConfigurationContext.Replace"/> or <see cref="TestConfigurationContext.Append"/>
/// as convenient factory methods, or build via <see cref="TestOverrideBuilder"/> for the fixture pattern.
/// </remarks>
public sealed class TestConfigurationContext
{
    /// <summary>
    /// Gets the rules builder function for this test configuration, or null if no rules override is set.
    /// </summary>
    public Func<RulesBuilder, ConfigRule[]>? Rules { get; }

    /// <summary>
    /// Gets the mode for this test configuration (Replace or Append), or null if no rules override is set.
    /// </summary>
    public TestConfigurationMode? ConfigurationMode { get; }

    /// <summary>
    /// Gets the optional setup builder function for this test configuration.
    /// </summary>
    public Func<SetupBuilder, SetupDefinition[]>? Setup { get; }

    /// <summary>
    /// Optional custom serializer options for this test configuration context.
    /// </summary>
    public JsonSerializerOptions? SerializerOptions { get; set; }

    /// <summary>
    /// Raw secrets setup override delegate. Typed as <see cref="Delegate"/> to avoid a hard dependency
    /// on the Secrets package from the core library. The Secrets package casts this to the correct type.
    /// </summary>
    internal Delegate? SecretsSetupOverride { get; init; }

    internal TestConfigurationContext(
        Func<RulesBuilder, ConfigRule[]>? rules = null,
        Func<SetupBuilder, SetupDefinition[]>? setup = null,
        TestConfigurationMode? configurationMode = null,
        Delegate? secretsSetupOverride = null)
    {
        Rules = rules;
        Setup = setup;
        ConfigurationMode = configurationMode;
        SecretsSetupOverride = secretsSetupOverride;
    }

    /// <summary>
    /// Creates a test configuration context that replaces all configured rules.
    /// Original rules are completely skipped — ideal when providers would fail in the test environment.
    /// </summary>
    /// <param name="rules">Function to build test rules using the fluent API.</param>
    /// <param name="setup">Optional function to build test setup using the fluent API.</param>
    /// <returns>A new test configuration context in Replace mode.</returns>
    /// <example>
    /// <code>
    /// public class IntegrationTestFixture
    /// {
    ///     public TestConfigurationContext TestContext { get; } =
    ///         TestConfigurationContext.Replace(
    ///             rule => [
    ///                 rule.For&lt;DbConfig&gt;().FromStatic(_ => new DbConfig { Connection = "test-db" })
    ///             ]);
    /// }
    /// </code>
    /// </example>
    public static TestConfigurationContext Replace(
        Func<RulesBuilder, ConfigRule[]> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return new(rules, setup, TestConfigurationMode.Replace);
    }

    /// <summary>
    /// Creates a test configuration context that appends test rules to configured rules.
    /// Original rules execute first, then test rules override specific values (last-write-wins).
    /// </summary>
    /// <param name="rules">Function to build test rules using the fluent API.</param>
    /// <param name="setup">Optional function to build test setup using the fluent API.</param>
    /// <returns>A new test configuration context in Append mode.</returns>
    /// <example>
    /// <code>
    /// public class IntegrationTestFixture
    /// {
    ///     public TestConfigurationContext TestContext { get; } =
    ///         TestConfigurationContext.Append(
    ///             rule => [
    ///                 rule.For&lt;DbConfig&gt;().FromStatic(_ => new DbConfig { MaxConnections = 5 })
    ///             ]);
    /// }
    /// </code>
    /// </example>
    public static TestConfigurationContext Append(
        Func<RulesBuilder, ConfigRule[]> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return new(rules, setup, TestConfigurationMode.Append);
    }
}

/// <summary>
/// Fluent builder for composing test configuration overrides.
/// Returned by <see cref="CocoarTestConfiguration.ReplaceConfiguration"/>,
/// <see cref="CocoarTestConfiguration.AppendConfiguration"/>, and
/// <see cref="CocoarTestConfiguration.ReplaceSecretsSetup"/>.
/// When constructed via those static methods (auto-activate mode) each chained call immediately
/// activates the accumulated context in the current async scope. While the builder's own activation is
/// the current one there, the call replaces it rather than stacking on it.
/// Use <c>new TestOverrideBuilder()</c> (no-arg) for the fixture pattern — context is only activated
/// when you later call <see cref="CocoarTestConfiguration.Apply"/>.
/// Disposing a builder created in auto-activate mode makes the context active again that was active
/// before the builder's first activation.
/// </summary>
public sealed class TestOverrideBuilder : IDisposable
{
    private readonly bool _autoActivate;
    private Func<RulesBuilder, ConfigRule[]>? _rules;
    private Func<SetupBuilder, SetupDefinition[]>? _setup;
    private TestConfigurationMode? _configurationMode;
    private Delegate? _secretsSetupOverride;

    /// <summary>
    /// Creates a builder for the fixture pattern. Does NOT auto-activate.
    /// Call <see cref="Build"/> and then pass the result to <see cref="CocoarTestConfiguration.Apply"/>.
    /// </summary>
    public TestOverrideBuilder() { }

    internal TestOverrideBuilder(bool autoActivate) => _autoActivate = autoActivate;

    /// <summary>
    /// Sets the rules override to Replace mode (original rules are skipped).
    /// </summary>
    public TestOverrideBuilder ReplaceConfiguration(
        Func<RulesBuilder, ConfigRule[]> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules;
        _setup = setup ?? _setup;
        _configurationMode = TestConfigurationMode.Replace;
        ActivateIfAuto();
        return this;
    }

    /// <summary>
    /// Sets the rules override to Append mode (test rules follow original rules, last-write-wins).
    /// </summary>
    public TestOverrideBuilder AppendConfiguration(
        Func<RulesBuilder, ConfigRule[]> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules;
        _setup = setup ?? _setup;
        _configurationMode = TestConfigurationMode.Append;
        ActivateIfAuto();
        return this;
    }

    /// <summary>
    /// Sets a raw secrets setup override delegate (used internally and by the Secrets package extension).
    /// </summary>
    internal TestOverrideBuilder ReplaceSecretsSetupCore(Delegate configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _secretsSetupOverride = configure;
        ActivateIfAuto();
        return this;
    }

    /// <summary>
    /// Called by the Secrets package extension to store a strongly-typed override.
    /// </summary>
    public void SetSecretsSetupOverride(Delegate configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _secretsSetupOverride = configure;
        ActivateIfAuto();
    }

    /// <summary>
    /// Builds a snapshot <see cref="TestConfigurationContext"/> without activating it.
    /// </summary>
    public TestConfigurationContext Build() =>
        new(_rules, _setup, _configurationMode, _secretsSetupOverride);

    /// <summary>
    /// In auto-activate mode, makes the context active again that was active before this builder's first
    /// activation, provided the current activation in this async context is the builder's. Otherwise, and
    /// for a builder created with <c>new TestOverrideBuilder()</c>, which never activates, does nothing.
    /// </summary>
    public void Dispose() => CocoarTestConfiguration.DeactivateOwnedBy(this);

    // The builder keeps no reference to its activation: the current activation belongs to the execution
    // context, and a builder may be chained or disposed in another one (an awaited helper). Finding its
    // activation by owner in the current context keeps each context's chain consistent.
    private void ActivateIfAuto()
    {
        if (_autoActivate) CocoarTestConfiguration.Activate(Build(), owner: this);
    }
}

/// <summary>
/// A disposable scope that, when disposed, makes the context active again that was active before
/// the scope's <see cref="CocoarTestConfiguration.Apply"/>.
/// Use with <c>using</c> statements for exception-safe cleanup.
/// </summary>
/// <example>
/// <code>
/// using var _ = CocoarTestConfiguration.Apply(context);
/// // Test runs here
/// // The previous context (or none) is active again when the scope is disposed
/// </code>
/// </example>
public readonly struct TestConfigurationScope : IDisposable
{
    private readonly CocoarTestConfiguration.Activation? _activation;

    internal TestConfigurationScope(CocoarTestConfiguration.Activation activation) => _activation = activation;

    /// <summary>
    /// Gets whether test configuration is currently active.
    /// </summary>
#pragma warning disable CA1822 // Member does not access instance data - intentional instance property for API convenience
    public bool IsActive => CocoarTestConfiguration.IsActive;
#pragma warning restore CA1822

    /// <summary>
    /// Makes the previously active context active again, provided this scope's activation is still the
    /// current one; otherwise does nothing. A <c>default</c> scope does nothing.
    /// </summary>
    public void Dispose() => CocoarTestConfiguration.Deactivate(_activation);
}
