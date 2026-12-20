using System.Reactive.Subjects;
using System.Text.Json;
using Cocoar.Configuration.Configure;
using Cocoar.Configuration.Core.Tests.Helpers;
using Cocoar.Configuration.Core.Tests.TestUtilities;
using Cocoar.Configuration.Fluent;
using Cocoar.Configuration.Providers;
using Cocoar.Configuration.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cocoar.Configuration.Core.Tests.Core;

public class ConfigManagerBuilderTests
{
    public ConfigManagerBuilderTests()
    {
        // The test-override tests below set an AsyncLocal context; start every test without one.
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void Create_WithRulesOnly_Works()
    {
        using var manager = ConfigManager.Create(c => c
            .UseConfiguration(rules => [
                rules.For<TestConfig>().FromStaticJson("""{"Value": 42}""")
            ]));

        var config = manager.GetConfig<TestConfig>();
        Assert.NotNull(config);
        Assert.Equal(42, config!.Value);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void Create_WithRulesAndSetup_Works()
    {
        using var manager = ConfigManager.Create(c => c
            .UseConfiguration(
                rules => [rules.For<TestConfig>().FromStaticJson("""{"Value": 7}""")],
                setup => [setup.ConcreteType<TestConfig>()]));

        var config = manager.GetConfig<TestConfig>();
        Assert.NotNull(config);
        Assert.Equal(7, config!.Value);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void Create_WithPrebuiltRules_Works()
    {
        var rule = TestRules.StaticJson<TestConfig>("""{"Enabled": true}""");

        using var manager = ConfigManager.Create(c => c
            .UseConfiguration(new[] { rule }));

        var config = manager.GetConfig<TestConfig>();
        Assert.NotNull(config);
        Assert.True(config!.Enabled);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void Create_WithEmptyBuilder_Works()
    {
        using var manager = ConfigManager.Create(c => { });

        // No rules = no configs, but manager should be valid
        var result = manager.TryGetConfig<TestConfig>(out _);
        Assert.False(result);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void Create_WithLogger_PassesLogger()
    {
        using var manager = ConfigManager.Create(c => c
            .UseConfiguration(rules => [
                rules.For<TestConfig>().FromStaticJson("""{"Value": 1}""")
            ])
            .UseLogger(NullLogger.Instance));

        var config = manager.GetConfig<TestConfig>();
        Assert.NotNull(config);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void Create_WithDebounce_PassesDebounce()
    {
        using var manager = ConfigManager.Create(c => c
            .UseConfiguration(rules => [
                rules.For<TestConfig>().FromStaticJson("""{"Value": 1}""")
            ])
            .UseDebounce(50));

        var config = manager.GetConfig<TestConfig>();
        Assert.NotNull(config);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void AfterBuild_ExecutesAfterInitialization()
    {
        var afterBuildCalled = false;
        ConfigManager? capturedManager = null;

        using var manager = ConfigManager.Create(c => c
            .UseConfiguration(rules => [
                rules.For<TestConfig>().FromStaticJson("""{"Value": 99}""")
            ])
            .AfterBuild(m =>
            {
                afterBuildCalled = true;
                capturedManager = m;
                // Manager should be initialized — we can access config
                var config = m.GetConfig<TestConfig>();
                Assert.NotNull(config);
                Assert.Equal(99, config!.Value);
            }));

        Assert.True(afterBuildCalled);
        Assert.Same(manager, capturedManager);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void AfterBuild_MultipleActions_ExecuteInOrder()
    {
        var order = new List<int>();

        using var manager = ConfigManager.Create(c => c
            .UseConfiguration(rules => [
                rules.For<TestConfig>().FromStaticJson("""{"Value": 1}""")
            ])
            .AfterBuild(_ => order.Add(1))
            .AfterBuild(_ => order.Add(2))
            .AfterBuild(_ => order.Add(3)));

        Assert.Equal([1, 2, 3], order);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void Create_NullConfigure_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ConfigManager.Create(null!));
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void AfterBuild_NullAction_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
        {
            ConfigManager.Create(c => c.AfterBuild(null!));
        });
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public async Task CreateAsync_ReturnsInitializedManager()
    {
        await using var manager = await ConfigManager.CreateAsync(c => c
            .UseConfiguration(rules => [
                rules.For<TestConfig>().FromStaticJson("""{"Value": 42}""")
            ]));

        var config = manager.GetConfig<TestConfig>();
        Assert.NotNull(config);
        Assert.Equal(42, config!.Value);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public async Task CreateAsync_WithCancellation_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ConfigManager.CreateAsync(
                c => c.UseConfiguration(rules => [
                    rules.For<TestConfig>().FromStaticJson("""{"Value": 1}""")
                ]),
                cts.Token));
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public async Task CreateAsync_WithStaticJson_ProducesCorrectConfig()
    {
        await using var manager = await ConfigManager.CreateAsync(c => c
            .UseConfiguration(
                rules => [
                    rules.For<TestConfig>().FromStaticJson("""{"Value": 7, "Enabled": true}""")
                ],
                setup => [setup.ConcreteType<TestConfig>()]));

        var config = manager.GetConfig<TestConfig>();
        Assert.NotNull(config);
        Assert.Equal(7, config!.Value);
        Assert.True(config.Enabled);
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public async Task CreateAsync_NullConfigure_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            ConfigManager.CreateAsync(null!));
    }

    [Fact]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    public void AddConfiguration_NullRules_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
        {
            ConfigManager.Create(c => c.AddConfiguration(null!));
        });
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UseConfiguration_SecondCall_ReplacesRulesAndSetupOfFirst(bool useAsync)
    {
        var discardedSetupCalls = 0;

        using var manager = await BuildAsync(useAsync, c => c
            .UseConfiguration(
                rules => [rules.For<MarkerA>().FromStaticJson("""{"Name": "a"}""")],
                setup =>
                {
                    discardedSetupCalls++;
                    return [setup.ConcreteType<MarkerA>().ExposeAs<IMarker>()];
                })
            .UseConfiguration(rules => [rules.For<MarkerB>().FromStaticJson("""{"Name": "b"}""")]));

        Assert.Equal(0, discardedSetupCalls);
        Assert.False(manager.TryGetConfig<MarkerA>(out _));
        Assert.Equal("b", manager.GetConfig<MarkerB>()!.Name);
        Assert.Throws<InvalidOperationException>(() => manager.GetReactiveConfig<IMarker>());
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UseConfiguration_PrebuiltAndFluent_EachReplacesTheOther(bool useAsync)
    {
        var prebuiltA = TestRules.StaticJson<MarkerA>("""{"Name": "a"}""");
        var prebuiltB = TestRules.StaticJson<MarkerB>("""{"Name": "b"}""");
        var discardedSetupCalls = 0;

        Func<SetupBuilder, SetupDefinition[]> discardedSetup = setup =>
        {
            discardedSetupCalls++;
            return [setup.ConcreteType<MarkerA>().ExposeAs<IMarker>()];
        };

        using var fluentAfterPrebuilt = await BuildAsync(useAsync, c => c
            .UseConfiguration(new[] { prebuiltA }, discardedSetup)
            .UseConfiguration(
                rules => [rules.For<MarkerB>().FromStaticJson("""{"Name": "b"}""")],
                setup => [setup.ConcreteType<MarkerB>().ExposeAs<IMarker>()]));

        using var prebuiltAfterFluent = await BuildAsync(useAsync, c => c
            .UseConfiguration(
                rules => [rules.For<MarkerA>().FromStaticJson("""{"Name": "a"}""")],
                discardedSetup)
            .UseConfiguration(new[] { prebuiltB }, setup => [setup.ConcreteType<MarkerB>().ExposeAs<IMarker>()]));

        Assert.Equal(0, discardedSetupCalls);
        foreach (var manager in new[] { fluentAfterPrebuilt, prebuiltAfterFluent })
        {
            Assert.False(manager.TryGetConfig<MarkerA>(out _));
            Assert.Equal("b", manager.GetConfig<MarkerB>()!.Name);
            Assert.IsType<MarkerB>(manager.GetReactiveConfig<IMarker>().CurrentValue);
        }
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UseConfiguration_NullFromRulesDelegate_StillThrows(bool useAsync)
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            BuildAsync(useAsync, c => c.UseConfiguration(_ => null!)));
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddConfiguration_SameInterfaceFromTwoContributions_LaterWinsAndWarns(bool useAsync)
    {
        var logger = new RecordingLogger();

        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(MailContribution.Rules, MailContribution.Setup)
            .AddConfiguration(OverridingMailContribution.Rules, OverridingMailContribution.Setup)
            .UseLogger(logger));

        Assert.IsType<OverridingMailSettings>(manager.GetReactiveConfig<IMailSettings>().CurrentValue);
        var warning = Assert.Single(logger.Entries, e => e.EventId.Id == 3001);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(nameof(IMailSettings), warning.Message);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddConfiguration_SameContributionTwice_IsEvaluatedTwice(bool useAsync)
    {
        var rulesCalls = 0;
        var setupCalls = 0;

        ConfigRule[] Rules(RulesBuilder rules)
        {
            rulesCalls++;
            return MailContribution.Rules(rules);
        }

        SetupDefinition[] Setup(SetupBuilder setup)
        {
            setupCalls++;
            return MailContribution.Setup(setup);
        }

        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(Rules, Setup)
            .AddConfiguration(Rules, Setup));

        Assert.Equal(2, rulesCalls);
        Assert.Equal(2, setupCalls);
        Assert.Equal("smtp.example.com", manager.GetReactiveConfig<IMailSettings>().CurrentValue.Host);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddConfiguration_TwoContributions_ProvideBothValuesAndExposures(bool useAsync)
    {
        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(MailContribution.Rules, MailContribution.Setup)
            .AddConfiguration(ImportContribution.Rules, ImportContribution.Setup));

        Assert.Equal("smtp.example.com", manager.GetConfig<MailSettings>()!.Host);
        Assert.Equal(25, manager.GetConfig<MailSettings>()!.Port);
        Assert.Equal("/import", manager.GetConfig<ImportSettings>()!.Folder);
        Assert.Equal("smtp.example.com", manager.GetReactiveConfig<IMailSettings>().CurrentValue.Host);
        Assert.Equal("/import", manager.GetReactiveConfig<IImportSettings>().CurrentValue.Folder);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddConfiguration_WithoutSetup_KeepsSetupOfBaseAndOtherContributions(bool useAsync)
    {
        using var manager = await BuildAsync(useAsync, c => c
            .UseConfiguration(
                rules => [rules.For<MarkerA>().FromStaticJson("""{"Name": "base"}""")],
                setup => [setup.ConcreteType<MarkerA>().ExposeAs<IMarker>()])
            .AddConfiguration(MailContribution.Rules, MailContribution.Setup)
            .AddConfiguration(ImportContribution.Rules));

        Assert.Equal("/import", manager.GetConfig<ImportSettings>()!.Folder);
        Assert.Equal("base", manager.GetReactiveConfig<IMarker>().CurrentValue.Name);
        Assert.Equal("smtp.example.com", manager.GetReactiveConfig<IMailSettings>().CurrentValue.Host);
        Assert.Throws<InvalidOperationException>(() => manager.GetReactiveConfig<IImportSettings>());
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddConfiguration_WithSeveralSetupDefinitions_AppliesAll(bool useAsync)
    {
        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(
                rules => [.. MailContribution.Rules(rules), .. ImportContribution.Rules(rules)],
                setup =>
                [
                    setup.ConcreteType<MailSettings>().ExposeAs<IMailSettings>(),
                    setup.ConcreteType<ImportSettings>().ExposeAs<IImportSettings>()
                ]));

        Assert.Equal("smtp.example.com", manager.GetReactiveConfig<IMailSettings>().CurrentValue.Host);
        Assert.Equal("/import", manager.GetReactiveConfig<IImportSettings>().CurrentValue.Folder);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddAndUseConfiguration_Interleaved_LastBaseThenContributionsInCallOrder(bool useAsync)
    {
        var executedRules = new List<string>();
        var invokedSetups = new List<string>();

        Func<RulesBuilder, ConfigRule[]> Rules<TMarker>(string name) where TMarker : class, IMarker, new() =>
            rules =>
            [
                rules.For<TMarker>().FromStatic(_ => new TMarker { Name = name }),
                rules.For<OrderConfig>().FromStatic(_ =>
                {
                    lock (executedRules) executedRules.Add(name);
                    return new OrderConfig { Last = name };
                })
            ];

        Func<SetupBuilder, SetupDefinition[]> Setup<TMarker>(string name) where TMarker : class, IMarker, new() =>
            setup =>
            {
                invokedSetups.Add(name);
                return [setup.ConcreteType<TMarker>().ExposeAs<IMarker>()];
            };

        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(Rules<MarkerA>("A"), Setup<MarkerA>("A"))
            .UseConfiguration(Rules<MarkerB>("B"), Setup<MarkerB>("B"))
            .AddConfiguration(Rules<MarkerC>("C"), Setup<MarkerC>("C"))
            .UseConfiguration(Rules<MarkerD>("D"), Setup<MarkerD>("D")));

        Assert.Equal(["D", "A", "C"], executedRules);
        Assert.Equal(["D", "A", "C"], invokedSetups);
        Assert.Equal("C", manager.GetConfig<OrderConfig>()!.Last);
        Assert.False(manager.TryGetConfig<MarkerB>(out _));
        Assert.Equal("D", manager.GetConfig<MarkerD>()!.Name);
        var exposed = manager.GetReactiveConfig<IMarker>().CurrentValue;
        Assert.IsType<MarkerC>(exposed);
        Assert.Equal("C", exposed.Name);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddConfiguration_MatchesSingleUseConfigurationCombinedWithSelectMany(bool useAsync)
    {
        Func<RulesBuilder, ConfigRule[]>[] featureRules =
            [MailContribution.Rules, OverridingMailContribution.Rules, ImportContribution.Rules];
        Func<SetupBuilder, SetupDefinition[]>[] featureSetups =
            [MailContribution.Setup, OverridingMailContribution.Setup, ImportContribution.Setup];

        using var reference = await BuildAsync(useAsync, c => c.UseConfiguration(
            rules => featureRules.SelectMany(f => f(rules)).ToArray(),
            setup => featureSetups.SelectMany(f => f(setup)).ToArray()));

        using var composed = await BuildAsync(useAsync, c => c
            .AddConfiguration(MailContribution.Rules, MailContribution.Setup)
            .AddConfiguration(OverridingMailContribution.Rules, OverridingMailContribution.Setup)
            .AddConfiguration(ImportContribution.Rules, ImportContribution.Setup));

        Assert.Equal(
            JsonSerializer.Serialize(reference.GetConfig<MailSettings>()),
            JsonSerializer.Serialize(composed.GetConfig<MailSettings>()));
        Assert.Equal(
            JsonSerializer.Serialize(reference.GetConfig<ImportSettings>()),
            JsonSerializer.Serialize(composed.GetConfig<ImportSettings>()));
        Assert.Equal(
            reference.GetReactiveConfig<IMailSettings>().CurrentValue.GetType(),
            composed.GetReactiveConfig<IMailSettings>().CurrentValue.GetType());
        Assert.Equal(
            reference.GetReactiveConfig<IImportSettings>().CurrentValue.GetType(),
            composed.GetReactiveConfig<IImportSettings>().CurrentValue.GetType());
        Assert.IsType<OverridingMailSettings>(composed.GetReactiveConfig<IMailSettings>().CurrentValue);
        Assert.Equal(587, composed.GetConfig<MailSettings>()!.Port);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddConfiguration_SameTypeInTwoContributions_LayersPerPropertyAndLaterRulesSeeEarlierResults(bool useAsync)
    {
        using var mailSource = new BehaviorSubject<string>("""{"Host": "h1", "Port": 25}""");

        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(rules => [rules.For<MailSettings>().FromObservable(mailSource)])
            .AddConfiguration(rules =>
            [
                rules.For<MailSettings>().FromStaticJson("""{"Port": 587}"""),
                rules.For<MailSummary>().FromStatic(a =>
                {
                    var mail = a.GetConfig<MailSettings>()!;
                    return new MailSummary { Text = $"{mail.Host}:{mail.Port}" };
                })
            ])
            .UseDebounce(25));

        Assert.Equal("h1", manager.GetConfig<MailSettings>()!.Host);
        Assert.Equal(587, manager.GetConfig<MailSettings>()!.Port);
        Assert.Equal("h1:587", manager.GetConfig<MailSummary>()!.Text);

        mailSource.OnNext("""{"Host": "h2", "Port": 2525}""");

        await ActiveWaitHelpers.WaitUntilAsync(
            () => manager.GetConfig<MailSummary>()!.Text == "h2:587",
            TimeSpan.FromSeconds(5),
            description: "derived rule of the second contribution to follow the reload of the first");

        Assert.Equal("h2", manager.GetConfig<MailSettings>()!.Host);
        Assert.Equal(587, manager.GetConfig<MailSettings>()!.Port);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceConfiguration_BuildsContributedRulesButNeverFetchesTheirProviders(bool useAsync)
    {
        var contributionInvocations = 0;
        var providerFetches = 0;

        using var _ = CocoarTestConfiguration.ReplaceConfiguration(rules =>
        [
            rules.For<MailSettings>().FromStatic(_ => new MailSettings { Host = "test-host" })
        ]);

        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(rules =>
            {
                contributionInvocations++;
                return
                [
                    rules.For<MailSettings>().FromStatic(_ =>
                    {
                        Interlocked.Increment(ref providerFetches);
                        return new MailSettings { Host = "feature-host" };
                    })
                ];
            }));

        Assert.Equal(1, contributionInvocations);
        Assert.Equal(0, Volatile.Read(ref providerFetches));
        Assert.Equal("test-host", manager.GetConfig<MailSettings>()!.Host);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceConfiguration_KeepsSetupOfContributionsAndAddsTestSetup(bool useAsync)
    {
        using var _ = CocoarTestConfiguration.ReplaceConfiguration(
            rules =>
            [
                rules.For<MailSettings>().FromStaticJson("""{"Host": "test-host"}"""),
                .. ImportContribution.Rules(rules)
            ],
            ImportContribution.Setup);

        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(MailContribution.Rules, MailContribution.Setup));

        Assert.Equal("test-host", manager.GetReactiveConfig<IMailSettings>().CurrentValue.Host);
        Assert.Equal("/import", manager.GetReactiveConfig<IImportSettings>().CurrentValue.Folder);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AppendConfiguration_WinsOverContributions(bool useAsync)
    {
        using var _ = CocoarTestConfiguration.AppendConfiguration(rules =>
        [
            rules.For<MailSettings>().FromStaticJson("""{"Host": "test-host"}""")
        ]);

        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(MailContribution.Rules, MailContribution.Setup)
            .AddConfiguration(OverridingMailContribution.Rules));

        Assert.Equal("test-host", manager.GetConfig<MailSettings>()!.Host);
        Assert.Equal(587, manager.GetConfig<MailSettings>()!.Port);
    }

    [Theory]
    [Trait("Type", "Unit")]
    [Trait("Component", "ConfigManagerBuilder")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestSetup_IsAddedToTheSetupOfContributions(bool useAsync)
    {
        using var _ = CocoarTestConfiguration.AppendConfiguration(
            ImportContribution.Rules,
            ImportContribution.Setup);

        using var manager = await BuildAsync(useAsync, c => c
            .AddConfiguration(MailContribution.Rules, MailContribution.Setup));

        Assert.Equal("smtp.example.com", manager.GetReactiveConfig<IMailSettings>().CurrentValue.Host);
        Assert.Equal("/import", manager.GetReactiveConfig<IImportSettings>().CurrentValue.Folder);
    }

    private sealed class RecordingLogger : ILogger
    {
        private readonly List<(LogLevel Level, EventId EventId, string Message)> _entries = new();

        public IReadOnlyList<(LogLevel Level, EventId EventId, string Message)> Entries
        {
            get { lock (_entries) return _entries.ToArray(); }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_entries) _entries.Add((logLevel, eventId, formatter(state, exception)));
        }
    }

    private static async Task<ConfigManager> BuildAsync(bool useAsync, Action<ConfigManagerBuilder> configure) =>
        useAsync ? await ConfigManager.CreateAsync(configure) : ConfigManager.Create(configure);

    private static class MailContribution
    {
        public static ConfigRule[] Rules(RulesBuilder rules) =>
        [
            rules.For<MailSettings>().FromStaticJson("""{"Host": "smtp.example.com", "Port": 25}""")
        ];

        public static SetupDefinition[] Setup(SetupBuilder setup) =>
        [
            setup.ConcreteType<MailSettings>().ExposeAs<IMailSettings>()
        ];
    }

    private static class OverridingMailContribution
    {
        public static ConfigRule[] Rules(RulesBuilder rules) =>
        [
            rules.For<MailSettings>().FromStaticJson("""{"Port": 587}"""),
            rules.For<OverridingMailSettings>().FromStaticJson("""{"Host": "relay.example.com", "Port": 2525}""")
        ];

        public static SetupDefinition[] Setup(SetupBuilder setup) =>
        [
            setup.ConcreteType<OverridingMailSettings>().ExposeAs<IMailSettings>()
        ];
    }

    private static class ImportContribution
    {
        public static ConfigRule[] Rules(RulesBuilder rules) =>
        [
            rules.For<ImportSettings>().FromStaticJson("""{"Folder": "/import"}""")
        ];

        public static SetupDefinition[] Setup(SetupBuilder setup) =>
        [
            setup.ConcreteType<ImportSettings>().ExposeAs<IImportSettings>()
        ];
    }

    public interface IMailSettings
    {
        string Host { get; }
        int Port { get; }
    }

    public class MailSettings : IMailSettings
    {
        public string Host { get; set; } = "";
        public int Port { get; set; }
    }

    public sealed class OverridingMailSettings : MailSettings;

    public sealed class MailSummary
    {
        public string Text { get; set; } = "";
    }

    public interface IImportSettings
    {
        string Folder { get; }
    }

    public sealed class ImportSettings : IImportSettings
    {
        public string Folder { get; set; } = "";
    }

    public interface IMarker
    {
        string Name { get; set; }
    }

    public sealed class MarkerA : IMarker { public string Name { get; set; } = ""; }

    public sealed class MarkerB : IMarker { public string Name { get; set; } = ""; }

    public sealed class MarkerC : IMarker { public string Name { get; set; } = ""; }

    public sealed class MarkerD : IMarker { public string Name { get; set; } = ""; }

    public sealed class OrderConfig
    {
        public string Last { get; set; } = "";
    }

    public sealed class TestConfig
    {
        public bool Enabled { get; set; }
        public int Value { get; set; }
    }
}
