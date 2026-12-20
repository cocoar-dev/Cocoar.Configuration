using Cocoar.Configuration.Configure;
using Cocoar.Configuration.Fluent;
using Cocoar.Configuration.Health;
using Cocoar.Configuration.Providers.Abstractions;
using Cocoar.Configuration.Rules;
using Microsoft.Extensions.Logging;

namespace Cocoar.Configuration.Core;

public sealed class ConfigManagerBuilder
{
    private readonly ConfigManager _manager;

    private Func<RulesBuilder, ConfigRule[]>? _rules;
    private IEnumerable<ConfigRule>? _prebuiltRules;
    private Func<SetupBuilder, SetupDefinition[]>? _setup;

    // Kept apart from the base above so a later UseConfiguration replaces only the base: features add their
    // contributions independently of where the host calls UseConfiguration.
    private readonly List<ConfigurationContribution> _contributions = new();

    private ILogger? _logger;
    private int _debounceMilliseconds = 300;
    private Func<Type, IProviderConfiguration, ConfigurationProvider>? _providerFactory;
    private IFlagsHealthSource? _flagsHealthSource;

    private readonly List<Action<ConfigManager>> _afterBuildActions = new();

    // Service-backed (Layer-2, ADR-006) rules contributed by the DI package's UseServiceBackedConfiguration.
    // They are appended AFTER the Layer-1 rules (later precedence) and, when sp-gated, stay dormant until the
    // container is built. Kept separate from _rules so Layer 1 stays eager and byte-identical.
    private readonly List<ConfigRule> _serviceBackedRules = new();

    internal ConfigManagerBuilder(ConfigManager manager)
    {
        _manager = manager;
    }

    /// <summary>
    /// Gets the CapabilityScope of the ConfigManager being built.
    /// Used by satellite libraries to configure capabilities directly on the scope.
    /// </summary>
    public static ConfigManagerCapabilityScope GetCapabilityScope(ConfigManagerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder._manager.CapabilityScope;
    }

    /// <summary>
    /// Gets the <see cref="ConfigManager"/> being built.
    /// Used by same-assembly extensions (e.g. Flags, Secrets) to set data directly on the manager.
    /// </summary>
    internal static ConfigManager GetManager(ConfigManagerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder._manager;
    }

    /// <summary>
    /// Configures the rules that define how configuration is loaded and mapped to types.
    /// A later call replaces these base rules and setup; contributions from
    /// <see cref="AddConfiguration"/> stay and follow the base.
    /// </summary>
    /// <param name="rules">A function that builds the configuration rules using the fluent API.</param>
    /// <param name="setup">An optional function to configure DI bindings and type exposure.</param>
    /// <returns>This builder for chaining.</returns>
    /// <example>
    /// <code>
    /// builder.UseConfiguration(
    ///     rules => [
    ///         rules.For&lt;AppSettings&gt;().FromFile("appsettings.json"),
    ///         rules.For&lt;DbSettings&gt;().FromFile("database.json")
    ///     ],
    ///     setup => [
    ///         setup.ConcreteType&lt;AppSettings&gt;()
    ///     ]);
    /// </code>
    /// </example>
    public ConfigManagerBuilder UseConfiguration(
        Func<RulesBuilder, ConfigRule[]> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
    {
        _rules = rules;
        _prebuiltRules = null;
        _setup = setup;
        return this;
    }

    /// <summary>
    /// Configures the rules using a pre-built collection of <see cref="ConfigRule"/> instances.
    /// Use this overload when rules are constructed programmatically rather than via the fluent builder.
    /// A later call replaces these base rules and setup; contributions from
    /// <see cref="AddConfiguration"/> stay and follow the base.
    /// </summary>
    /// <param name="rules">A pre-built collection of configuration rules.</param>
    /// <param name="setup">An optional function to configure DI bindings and type exposure.</param>
    /// <returns>This builder for chaining.</returns>
    public ConfigManagerBuilder UseConfiguration(
        IEnumerable<ConfigRule> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
    {
        _prebuiltRules = rules;
        _rules = null;
        _setup = setup;
        return this;
    }

    /// <summary>
    /// Adds a contribution of rules and setup, so that each feature can register its own configuration
    /// instead of the host collecting everything in one <see cref="UseConfiguration(Func{RulesBuilder, ConfigRule[]}, Func{SetupBuilder, SetupDefinition[]}?)"/>.
    /// The contributions are evaluated once when the manager is built: their rules follow the base rules of
    /// <c>UseConfiguration</c> in call order, so a later contribution wins per property for the same type,
    /// and their setup follows the base setup, so a later exposure of the same interface wins.
    /// </summary>
    /// <param name="rules">A function that builds the rules of this contribution using the fluent API.</param>
    /// <param name="setup">An optional function to configure DI bindings and type exposure for this contribution.</param>
    /// <returns>This builder for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
    /// <example>
    /// <code>
    /// builder
    ///     .AddConfiguration(MailConfiguration.Rules, MailConfiguration.Setup)
    ///     .AddConfiguration(ImportConfiguration.Rules);
    ///
    /// internal static class MailConfiguration
    /// {
    ///     public static ConfigRule[] Rules(RulesBuilder rules) =>
    ///     [
    ///         rules.For&lt;MailOptions&gt;().FromFile("appsettings.json").Select("Mail")
    ///     ];
    ///
    ///     public static SetupDefinition[] Setup(SetupBuilder setup) =>
    ///     [
    ///         setup.ConcreteType&lt;MailOptions&gt;().ExposeAs&lt;IMailSettings&gt;()
    ///     ];
    /// }
    /// </code>
    /// </example>
    public ConfigManagerBuilder AddConfiguration(
        Func<RulesBuilder, ConfigRule[]> rules,
        Func<SetupBuilder, SetupDefinition[]>? setup = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _contributions.Add(new ConfigurationContribution(rules, setup));
        return this;
    }

    /// <summary>
    /// Configures the logger used by the configuration system for diagnostics and error reporting.
    /// </summary>
    /// <param name="logger">The logger instance to use.</param>
    /// <returns>This builder for chaining.</returns>
    public ConfigManagerBuilder UseLogger(ILogger logger)
    {
        _logger = logger;
        return this;
    }

    /// <summary>
    /// Sets the debounce interval for coalescing rapid configuration changes.
    /// When multiple changes occur within this window, only one recompute is triggered.
    /// Default is 300ms.
    /// </summary>
    /// <param name="milliseconds">The debounce interval in milliseconds.</param>
    /// <returns>This builder for chaining.</returns>
    public ConfigManagerBuilder UseDebounce(int milliseconds)
    {
        _debounceMilliseconds = milliseconds;
        return this;
    }

    /// <summary>
    /// Overrides the default provider factory used to instantiate configuration providers.
    /// Intended for testing and advanced scenarios where provider construction needs to be intercepted.
    /// </summary>
    /// <param name="factory">A factory function receiving the provider type and its configuration, returning the provider instance.</param>
    /// <returns>This builder for chaining.</returns>
    public ConfigManagerBuilder UseProviderFactory(
        Func<Type, IProviderConfiguration, ConfigurationProvider> factory)
    {
        _providerFactory = factory;
        return this;
    }

    /// <summary>
    /// Sets the flags health source used by the health reporter to include
    /// expired feature flags in health snapshots.
    /// Called by <c>UseFeatureFlags</c> in <c>Cocoar.Configuration.Flags</c>.
    /// </summary>
    internal ConfigManagerBuilder SetFlagsHealthSource(IFlagsHealthSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _flagsHealthSource = source;
        return this;
    }

    /// <summary>
    /// Registers an action that runs after ConfigManager is fully initialized.
    /// Used by satellite libraries to perform post-init work
    /// (e.g., constructing feature flags).
    /// </summary>
    internal ConfigManagerBuilder AfterBuild(Action<ConfigManager> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _afterBuildActions.Add(action);
        return this;
    }

    /// <summary>
    /// Internal seam used by the DI package's <c>UseServiceBackedConfiguration</c> to append satellite-supplied
    /// service-backed (Layer-2, ADR-006) rules. They are placed AFTER the Layer-1 rules (later precedence). The
    /// sp-gated ones are dormant during the eager build and activate on a post-container recompute.
    /// </summary>
    internal ConfigManagerBuilder AddServiceBackedRules(IEnumerable<ConfigRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _serviceBackedRules.AddRange(rules);
        return this;
    }

    /// <summary>
    /// Combines the Layer-1 rules with any appended service-backed (Layer-2) rules and records the Layer-2
    /// start index on the manager (the boundary the activation recompute restores the prefix below).
    /// </summary>
    private ConfigRule[] CombineWithServiceBackedRules(ConfigRule[] layer1Rules)
    {
        if (_serviceBackedRules.Count == 0)
        {
            return layer1Rules;
        }

        _manager.ServiceBackedLayerStartIndex = layer1Rules.Length;
        return layer1Rules.Concat(_serviceBackedRules).ToArray();
    }

    internal ConfigManager Build()
    {
        ConfigureManager();
        _manager.Initialize();
        RunAfterBuildActions();
        return _manager;
    }

    internal async Task<ConfigManager> BuildAsync(CancellationToken cancellationToken = default)
    {
        ConfigureManager();
        await _manager.InitializeAsync(cancellationToken).ConfigureAwait(false);
        RunAfterBuildActions();
        return _manager;
    }

    private void ConfigureManager()
    {
        var configuredRules = CombineWithServiceBackedRules(BuildLayer1Rules());

        _manager.Configure(
            configuredRules,
            CombineSetup(),
            _logger,
            _providerFactory,
            _debounceMilliseconds,
            _flagsHealthSource);
    }

    private ConfigRule[] BuildLayer1Rules()
    {
        var rulesBuilder = new RulesBuilder();
        var baseRules = _prebuiltRules?.ToArray() ?? (_rules ?? (_ => []))(rulesBuilder);

        if (_contributions.Count == 0)
        {
            return baseRules;
        }

        return baseRules
            .Concat(_contributions.SelectMany(contribution => contribution.Rules(rulesBuilder)))
            .ToArray();
    }

    private Func<SetupBuilder, SetupDefinition[]>? CombineSetup()
    {
        if (_contributions.Count == 0)
        {
            return _setup;
        }

        var baseSetup = _setup;
        var contributedSetups = _contributions
            .Select(contribution => contribution.Setup)
            .OfType<Func<SetupBuilder, SetupDefinition[]>>()
            .ToArray();

        return builder => (baseSetup?.Invoke(builder) ?? [])
            .Concat(contributedSetups.SelectMany(setup => setup(builder)))
            .ToArray();
    }

    private void RunAfterBuildActions()
    {
        foreach (var action in _afterBuildActions)
            action(_manager);
    }

    private sealed record ConfigurationContribution(
        Func<RulesBuilder, ConfigRule[]> Rules,
        Func<SetupBuilder, SetupDefinition[]>? Setup);
}
