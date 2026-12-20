using Cocoar.Configuration.Configure;
using Cocoar.Configuration.Core;
using Cocoar.Configuration.Testing;

namespace Cocoar.Configuration.Core.Tests.Testing;

public class CocoarTestConfigurationTests
{
    public CocoarTestConfigurationTests()
    {
        // Ensure clean state before each test
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void ReplaceConfiguration_SetsContextInReplaceMode()
    {
        // Act
        CocoarTestConfiguration.ReplaceConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);

        // Assert
        Assert.True(CocoarTestConfiguration.IsActive);
        Assert.NotNull(CocoarTestConfiguration.Current);
        Assert.Equal(TestConfigurationMode.Replace, CocoarTestConfiguration.Current!.ConfigurationMode);

        // Cleanup
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void AppendConfiguration_SetsContextInAppendMode()
    {
        // Act
        CocoarTestConfiguration.AppendConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);

        // Assert
        Assert.True(CocoarTestConfiguration.IsActive);
        Assert.NotNull(CocoarTestConfiguration.Current);
        Assert.Equal(TestConfigurationMode.Append, CocoarTestConfiguration.Current!.ConfigurationMode);

        // Cleanup
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void Clear_RemovesContext()
    {
        // Arrange
        CocoarTestConfiguration.ReplaceConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);
        Assert.True(CocoarTestConfiguration.IsActive);

        // Act
        CocoarTestConfiguration.Clear();

        // Assert
        Assert.False(CocoarTestConfiguration.IsActive);
        Assert.Null(CocoarTestConfiguration.Current);
    }

    [Fact]
    public void ReplaceConfiguration_ThrowsOnNullRules()
    {
        Assert.Throws<ArgumentNullException>(() => CocoarTestConfiguration.ReplaceConfiguration(null!));
    }

    [Fact]
    public void AppendConfiguration_ThrowsOnNullRules()
    {
        Assert.Throws<ArgumentNullException>(() => CocoarTestConfiguration.AppendConfiguration(null!));
    }

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}

public class TestConfigurationScopeTests
{
    public TestConfigurationScopeTests()
    {
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void ReplaceConfiguration_ReturnsBuilder()
    {
        // Act
        var builder = CocoarTestConfiguration.ReplaceConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);

        // Assert — builder is active (auto-activated)
        Assert.True(CocoarTestConfiguration.IsActive);

        // Cleanup
        builder.Dispose();
        Assert.False(CocoarTestConfiguration.IsActive);
    }

    [Fact]
    public void AppendConfiguration_ReturnsBuilder()
    {
        // Act
        var builder = CocoarTestConfiguration.AppendConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);

        // Assert
        Assert.True(CocoarTestConfiguration.IsActive);

        // Cleanup
        builder.Dispose();
        Assert.False(CocoarTestConfiguration.IsActive);
    }

    [Fact]
    public void Scope_ClearsConfigurationOnDispose()
    {
        // Arrange
        Assert.False(CocoarTestConfiguration.IsActive);

        // Act & Assert
        using (var scope = CocoarTestConfiguration.ReplaceConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]))
        {
            Assert.True(CocoarTestConfiguration.IsActive);
        }

        // Configuration is cleared after scope disposal
        Assert.False(CocoarTestConfiguration.IsActive);
    }

    [Fact]
    public void Scope_ClearsConfigurationEvenOnException()
    {
        // Arrange
        Assert.False(CocoarTestConfiguration.IsActive);

        // Act
        try
        {
            using var scope = CocoarTestConfiguration.ReplaceConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ]);

            Assert.True(CocoarTestConfiguration.IsActive);
            throw new InvalidOperationException("Simulated exception");
        }
        catch (InvalidOperationException)
        {
            // Expected
        }

        // Assert - still cleared
        Assert.False(CocoarTestConfiguration.IsActive);
    }

    [Fact]
    public void UsingPattern_WorksAsExpected()
    {
        // Arrange & Act
        using var _ = CocoarTestConfiguration.ReplaceConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "scoped-test" })
        ]);

        // Assert
        Assert.True(CocoarTestConfiguration.IsActive);
        Assert.Equal(TestConfigurationMode.Replace, CocoarTestConfiguration.Current!.ConfigurationMode);
    }

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}

public class TestConfigurationContextTests
{
    [Fact]
    public void Replace_CreatesContextInReplaceMode()
    {
        // Act
        var context = TestConfigurationContext.Replace(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);

        // Assert
        Assert.Equal(TestConfigurationMode.Replace, context.ConfigurationMode);
        Assert.NotNull(context.Rules);
    }

    [Fact]
    public void Append_CreatesContextInAppendMode()
    {
        // Act
        var context = TestConfigurationContext.Append(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);

        // Assert
        Assert.Equal(TestConfigurationMode.Append, context.ConfigurationMode);
        Assert.NotNull(context.Rules);
    }

    [Fact]
    public void Replace_ThrowsOnNullRules()
    {
        Assert.Throws<ArgumentNullException>(() => TestConfigurationContext.Replace(null!));
    }

    [Fact]
    public void Append_ThrowsOnNullRules()
    {
        Assert.Throws<ArgumentNullException>(() => TestConfigurationContext.Append(null!));
    }

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}

public class TestOverrideBuilderTests
{
    [Fact]
    public void Builder_ReplaceConfiguration_SetsReplaceMode()
    {
        // Arrange & Act
        var context = new TestOverrideBuilder()
            .ReplaceConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ])
            .Build();

        // Assert
        Assert.Equal(TestConfigurationMode.Replace, context.ConfigurationMode);
        Assert.NotNull(context.Rules);
    }

    [Fact]
    public void Builder_AppendConfiguration_SetsAppendMode()
    {
        // Arrange & Act
        var context = new TestOverrideBuilder()
            .AppendConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ])
            .Build();

        // Assert
        Assert.Equal(TestConfigurationMode.Append, context.ConfigurationMode);
        Assert.NotNull(context.Rules);
    }

    [Fact]
    public void Builder_ReplaceConfiguration_ThrowsOnNullRules()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new TestOverrideBuilder().ReplaceConfiguration(null!));
    }

    [Fact]
    public void Builder_AppendConfiguration_ThrowsOnNullRules()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new TestOverrideBuilder().AppendConfiguration(null!));
    }

    [Fact]
    public void Builder_Build_DoesNotActivate()
    {
        // Arrange
        CocoarTestConfiguration.Clear();

        // Act — fixture pattern: build without activating
        var context = new TestOverrideBuilder()
            .ReplaceConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ])
            .Build();

        // Assert — not yet active
        Assert.False(CocoarTestConfiguration.IsActive);
        Assert.NotNull(context);

        CocoarTestConfiguration.Clear();
    }

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}

public class ApplyMethodTests
{
    public ApplyMethodTests()
    {
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void Apply_SetsContextFromExistingInstance()
    {
        // Arrange
        var context = TestConfigurationContext.Replace(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "applied" })
        ]);

        Assert.False(CocoarTestConfiguration.IsActive);

        // Act
        using var scope = CocoarTestConfiguration.Apply(context);

        // Assert
        Assert.True(CocoarTestConfiguration.IsActive);
        Assert.Same(context, CocoarTestConfiguration.Current);
    }

    [Fact]
    public void Apply_ThrowsOnNullContext()
    {
        Assert.Throws<ArgumentNullException>(() => CocoarTestConfiguration.Apply(null!));
    }

    [Fact]
    public void Apply_ReturnsScope()
    {
        // Arrange
        var context = TestConfigurationContext.Replace(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);

        // Act
        var scope = CocoarTestConfiguration.Apply(context);

        // Assert
        Assert.True(scope.IsActive);

        // Cleanup
        scope.Dispose();
        Assert.False(CocoarTestConfiguration.IsActive);
    }

    [Fact]
    public void Apply_ScopeDisposeClearsContext()
    {
        // Arrange
        var context = TestConfigurationContext.Replace(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ]);

        // Act
        using (var scope = CocoarTestConfiguration.Apply(context))
        {
            Assert.True(CocoarTestConfiguration.IsActive);
        }

        // Assert
        Assert.False(CocoarTestConfiguration.IsActive);
    }

    [Fact]
    public void Apply_SequentialScopes_EachRestoresNoContext()
    {
        // Arrange
        var context1 = TestConfigurationContext.Replace(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "first" })
        ]);
        var context2 = TestConfigurationContext.Replace(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "second" })
        ]);

        // Act & Assert
        using (var scope1 = CocoarTestConfiguration.Apply(context1))
        {
            Assert.Same(context1, CocoarTestConfiguration.Current);
        }
        Assert.False(CocoarTestConfiguration.IsActive);

        using (var scope2 = CocoarTestConfiguration.Apply(context2))
        {
            Assert.Same(context2, CocoarTestConfiguration.Current);
        }
        Assert.False(CocoarTestConfiguration.IsActive);
    }

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}

public class NestedScopeTests
{
    public NestedScopeTests()
    {
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void NestedApply_DisposingInnerScope_RestoresOuterContext()
    {
        var outer = Context("outer");
        var inner = Context("inner");

        using var outerScope = CocoarTestConfiguration.Apply(outer);
        using (CocoarTestConfiguration.Apply(inner))
        {
            Assert.Same(inner, CocoarTestConfiguration.Current);
        }

        Assert.Same(outer, CocoarTestConfiguration.Current);
    }

    [Fact]
    public void InactiveBuilder_Dispose_LeavesActiveContextUntouched()
    {
        var outer = Context("outer");
        using var outerScope = CocoarTestConfiguration.Apply(outer);

        using (var builder = new TestOverrideBuilder())
        {
            builder.ReplaceConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "fixture" })
            ]);
            _ = builder.Build();
        }

        Assert.Same(outer, CocoarTestConfiguration.Current);
    }

    [Fact]
    public async Task ThreeLevels_UnwindInReverseOrder_AcrossAwaits()
    {
        var a = Context("a");
        var b = Context("b");
        var c = Context("c");

        using (CocoarTestConfiguration.Apply(a))
        {
            await Task.Yield();
            using (CocoarTestConfiguration.Apply(b))
            {
                await Task.Yield();
                using (CocoarTestConfiguration.Apply(c))
                {
                    await Task.Yield();
                    Assert.Same(c, CocoarTestConfiguration.Current);
                }
                Assert.Same(b, CocoarTestConfiguration.Current);
                await Task.Yield();
                Assert.Same(b, CocoarTestConfiguration.Current);
            }
            Assert.Same(a, CocoarTestConfiguration.Current);
        }

        Assert.Null(CocoarTestConfiguration.Current);
    }

    [Fact]
    public void ThreeLevels_UnwindInReverseOrder_WhenExceptionIsThrown()
    {
        var a = Context("a");
        var b = Context("b");
        var c = Context("c");

        using (CocoarTestConfiguration.Apply(a))
        {
            try
            {
                using (CocoarTestConfiguration.Apply(b))
                {
                    try
                    {
                        using (CocoarTestConfiguration.Apply(c))
                        {
                            throw new InvalidOperationException("inner");
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        Assert.Same(b, CocoarTestConfiguration.Current);
                        throw;
                    }
                }
            }
            catch (InvalidOperationException)
            {
                Assert.Same(a, CocoarTestConfiguration.Current);
            }
        }

        Assert.Null(CocoarTestConfiguration.Current);
    }

    [Fact]
    public void MixedEntryPoints_UnwindInReverseOrder()
    {
        var applied = Context("applied");

        using (CocoarTestConfiguration.Apply(applied))
        {
            using (CocoarTestConfiguration.ReplaceConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "replaced" })
            ]))
            {
                var replaced = CocoarTestConfiguration.Current;
                Assert.Equal(TestConfigurationMode.Replace, replaced!.ConfigurationMode);

                using (CocoarTestConfiguration.AppendConfiguration(rule => [
                    rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "appended" })
                ]))
                {
                    Assert.Equal(TestConfigurationMode.Append, CocoarTestConfiguration.Current!.ConfigurationMode);
                }

                Assert.Same(replaced, CocoarTestConfiguration.Current);
            }

            Assert.Same(applied, CocoarTestConfiguration.Current);
        }

        Assert.False(CocoarTestConfiguration.IsActive);
    }

    [Fact]
    public void ChainedBuilder_Dispose_RestoresStateBeforeItsFirstActivation()
    {
        var outer = Context("outer");
        Func<SetupBuilder, SetupDefinition[]> setup = _ => [];
        using var outerScope = CocoarTestConfiguration.Apply(outer);

        var builder = CocoarTestConfiguration
            .ReplaceConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "replaced" })
            ])
            .AppendConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "appended" })
            ], setup);

        Assert.Equal(TestConfigurationMode.Append, CocoarTestConfiguration.Current!.ConfigurationMode);
        Assert.Same(setup, CocoarTestConfiguration.Current.Setup);

        builder.Dispose();

        // Not the builder's intermediate Replace context: chained calls replace, they do not stack.
        Assert.Same(outer, CocoarTestConfiguration.Current);
    }

    [Fact]
    public async Task BuilderChainedInAwaitedHelper_DisposeInCaller_RestoresOuterContext()
    {
        var outer = Context("outer");
        using var outerScope = CocoarTestConfiguration.Apply(outer);

        var builder = CocoarTestConfiguration.ReplaceConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "replaced" })
        ]);
        var callerActivation = CocoarTestConfiguration.Current;

        var helperSaw = await ChainAppendAsync(builder);

        // The helper's activation did not flow back: the caller still sees the builder's first one.
        Assert.Equal(TestConfigurationMode.Append, helperSaw!.ConfigurationMode);
        Assert.Same(callerActivation, CocoarTestConfiguration.Current);

        builder.Dispose();
        Assert.Same(outer, CocoarTestConfiguration.Current);

        outerScope.Dispose();
        Assert.Null(CocoarTestConfiguration.Current);

        static async Task<TestConfigurationContext?> ChainAppendAsync(TestOverrideBuilder builder)
        {
            await Task.Yield();
            builder.AppendConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "appended" })
            ]);
            return CocoarTestConfiguration.Current;
        }
    }

    [Fact]
    public async Task BuilderDisposedInAwaitedHelper_LeavesCaller_CallerDisposeStillRestores()
    {
        var outer = Context("outer");
        using var outerScope = CocoarTestConfiguration.Apply(outer);

        var builder = CocoarTestConfiguration.ReplaceConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "replaced" })
        ]);
        var callerActivation = CocoarTestConfiguration.Current;

        var helperSawAfterDispose = await ChainAndDisposeAsync(builder);

        Assert.Same(outer, helperSawAfterDispose);
        Assert.Same(callerActivation, CocoarTestConfiguration.Current);

        builder.Dispose();
        Assert.Same(outer, CocoarTestConfiguration.Current);

        static async Task<TestConfigurationContext?> ChainAndDisposeAsync(TestOverrideBuilder builder)
        {
            await Task.Yield();
            builder.AppendConfiguration(rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "appended" })
            ]);
            builder.Dispose();
            return CocoarTestConfiguration.Current;
        }
    }

    [Fact]
    public async Task OverlappingTasks_EachRestoreInheritedContext_ParentKeepsItsOwn()
    {
        var a = Context("a");
        var b = Context("b");
        var c = Context("c");
        var timeout = TimeSpan.FromSeconds(10);

        using var outerScope = CocoarTestConfiguration.Apply(a);

        // Barrier phases: both tasks have activated; both have read inside their scopes; both have
        // disposed. Each task therefore reads its own context while the other's activation is live,
        // and neither disposes before both have read, so a shared mutable stack could not pass.
        using var phase = new Barrier(2);

        (TestConfigurationContext? Inherited, TestConfigurationContext? Inside, TestConfigurationContext? After) Run(
            TestConfigurationContext own)
        {
            var inherited = CocoarTestConfiguration.Current;
            TestConfigurationContext? inside;
            using (CocoarTestConfiguration.Apply(own))
            {
                Assert.True(phase.SignalAndWait(timeout));
                inside = CocoarTestConfiguration.Current;
                Assert.True(phase.SignalAndWait(timeout));
            }
            Assert.True(phase.SignalAndWait(timeout));
            return (inherited, inside, CocoarTestConfiguration.Current);
        }

        var taskB = Task.Factory.StartNew(() => Run(b), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var taskC = Task.Factory.StartNew(() => Run(c), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var results = await Task.WhenAll(taskB, taskC).WaitAsync(timeout);

        Assert.Same(a, results[0].Inherited);
        Assert.Same(b, results[0].Inside);
        Assert.Same(a, results[0].After);
        Assert.Same(a, results[1].Inherited);
        Assert.Same(c, results[1].Inside);
        Assert.Same(a, results[1].After);
        Assert.Same(a, CocoarTestConfiguration.Current);
    }

    [Fact]
    public void ManagersBuiltAroundInnerScope_ReadOuterInnerOuter()
    {
        using var outerScope = CocoarTestConfiguration.Apply(Context("A"));
        var first = CreateManager();

        ConfigManager second;
        using (CocoarTestConfiguration.Apply(Context("B")))
        {
            second = CreateManager();
            Assert.Equal("A", first.GetConfig<TestConfig>()!.Value);
        }

        var third = CreateManager();

        Assert.Equal("A", first.GetConfig<TestConfig>()!.Value);
        Assert.Equal("B", second.GetConfig<TestConfig>()!.Value);
        Assert.Equal("A", third.GetConfig<TestConfig>()!.Value);

        static ConfigManager CreateManager() => ConfigManager.Create(c => c.UseConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "original" })
        ]));
    }

    [Fact]
    public void Clear_InsideInnerScope_IsHardReset_NoScopeRestoresAfterwards()
    {
        var outerScope = CocoarTestConfiguration.Apply(Context("outer"));
        var innerScope = CocoarTestConfiguration.Apply(Context("inner"));

        CocoarTestConfiguration.Clear();
        innerScope.Dispose();
        Assert.Null(CocoarTestConfiguration.Current);

        var later = Context("later");
        using var laterScope = CocoarTestConfiguration.Apply(later);
        outerScope.Dispose();
        Assert.Same(later, CocoarTestConfiguration.Current);
    }

    [Fact]
    public void DisposingScopeTwice_DoesNotUndoLaterActivation()
    {
        var outer = Context("outer");
        using var outerScope = CocoarTestConfiguration.Apply(outer);

        var innerScope = CocoarTestConfiguration.Apply(Context("inner"));
        innerScope.Dispose();
        Assert.Same(outer, CocoarTestConfiguration.Current);

        var later = Context("later");
        using var laterScope = CocoarTestConfiguration.Apply(later);
        innerScope.Dispose();
        Assert.Same(later, CocoarTestConfiguration.Current);
    }

    [Fact]
    public void DisposingBuilderTwice_DoesNotUndoLaterActivation()
    {
        var outer = Context("outer");
        using var outerScope = CocoarTestConfiguration.Apply(outer);

        var builder = CocoarTestConfiguration.AppendConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "inner" })
        ]);
        builder.Dispose();
        Assert.Same(outer, CocoarTestConfiguration.Current);

        var later = Context("later");
        using var laterScope = CocoarTestConfiguration.Apply(later);
        builder.Dispose();
        Assert.Same(later, CocoarTestConfiguration.Current);
    }

    [Fact]
    public void CopyOfScope_RestoresOnce()
    {
        var outer = Context("outer");
        using var outerScope = CocoarTestConfiguration.Apply(outer);

        var innerScope = CocoarTestConfiguration.Apply(Context("inner"));
        var copy = innerScope;
        copy.Dispose();
        Assert.Same(outer, CocoarTestConfiguration.Current);

        innerScope.Dispose();
        Assert.Same(outer, CocoarTestConfiguration.Current);
    }

    [Fact]
    public void DisposingOuterBeforeInner_OuterIsNoOp_InnerThenRestoresOuter()
    {
        var outer = Context("outer");
        var inner = Context("inner");
        var outerScope = CocoarTestConfiguration.Apply(outer);
        var innerScope = CocoarTestConfiguration.Apply(inner);

        outerScope.Dispose();
        Assert.Same(inner, CocoarTestConfiguration.Current);

        innerScope.Dispose();
        Assert.Same(outer, CocoarTestConfiguration.Current);
    }

    [Fact]
    public void DefaultScope_Dispose_DoesNothing()
    {
        var outer = Context("outer");
        using var outerScope = CocoarTestConfiguration.Apply(outer);

        default(TestConfigurationScope).Dispose();

        Assert.Same(outer, CocoarTestConfiguration.Current);
    }

    private static TestConfigurationContext Context(string value) =>
        TestConfigurationContext.Replace(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = value })
        ]);

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}

public class ConfigManagerIntegrationTests
{
    public ConfigManagerIntegrationTests()
    {
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void ConfigManager_AppliesTestOverrides_ReplaceMode()
    {
        // Arrange
        using var _ = CocoarTestConfiguration.ReplaceConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig
            {
                Connection = "test-connection",
                MaxConnections = 42
            })
        ]);

        // Act - ConfigManager with original rules
        var configManager = ConfigManager.Create(c => c.UseConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig
            {
                Connection = "original-connection",
                MaxConnections = 10
            })
        ]));

        var config = configManager.GetConfig<TestConfig>()!;

        // Assert - Test overrides are used
        Assert.Equal("test-connection", config.Connection);
        Assert.Equal(42, config.MaxConnections);
    }

    [Fact]
    public void ConfigManager_AppliesTestOverrides_AppendMode()
    {
        // Arrange
        using var _ = CocoarTestConfiguration.AppendConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig
            {
                MaxConnections = 999
            })
        ]);

        // Act
        var configManager = ConfigManager.Create(c => c.UseConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig
            {
                Connection = "original-connection",
                MaxConnections = 10
            })
        ]));

        var config = configManager.GetConfig<TestConfig>()!;

        // Assert - Test override merged (last-write-wins)
        Assert.Equal(999, config.MaxConnections);
    }

    [Fact]
    public void ConfigManager_WorksNormally_WhenNoTestOverride()
    {
        // Arrange - No test configuration set

        // Act
        var configManager = ConfigManager.Create(c => c.UseConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig
            {
                Connection = "normal-connection",
                MaxConnections = 50
            })
        ]));

        var config = configManager.GetConfig<TestConfig>()!;

        // Assert - Normal behavior
        Assert.Equal("normal-connection", config.Connection);
        Assert.Equal(50, config.MaxConnections);
    }

    [Fact]
    public void ConfigManager_AppliesContextFromApply()
    {
        // Arrange
        var context = TestConfigurationContext.Replace(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig
            {
                Connection = "applied-connection",
                MaxConnections = 123
            })
        ]);

        using var _ = CocoarTestConfiguration.Apply(context);

        // Act
        var configManager = ConfigManager.Create(c => c.UseConfiguration(rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig
            {
                Connection = "original-connection",
                MaxConnections = 10
            })
        ]));

        var config = configManager.GetConfig<TestConfig>()!;

        // Assert
        Assert.Equal("applied-connection", config.Connection);
        Assert.Equal(123, config.MaxConnections);
    }

    private sealed class TestConfig
    {
        public string Connection { get; set; } = "";
        public int MaxConnections { get; set; }
    }
}

public class SetupOverrideTests
{
    public SetupOverrideTests()
    {
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void ReplaceConfiguration_WithSetup_SetsContextWithBothRulesAndSetup()
    {
        // Arrange
        Func<Fluent.RulesBuilder, Rules.ConfigRule[]> rules = rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ];
        Func<SetupBuilder, SetupDefinition[]> setup = builder => [];

        // Act
        using var _ = CocoarTestConfiguration.ReplaceConfiguration(rules, setup);

        // Assert
        Assert.True(CocoarTestConfiguration.IsActive);
        Assert.NotNull(CocoarTestConfiguration.Current);
        Assert.NotNull(CocoarTestConfiguration.Current!.Rules);
        Assert.NotNull(CocoarTestConfiguration.Current.Setup);
        Assert.Equal(TestConfigurationMode.Replace, CocoarTestConfiguration.Current.ConfigurationMode);

        // Cleanup
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void AppendConfiguration_WithSetup_SetsContextWithBothRulesAndSetup()
    {
        // Arrange
        Func<Fluent.RulesBuilder, Rules.ConfigRule[]> rules = rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ];
        Func<SetupBuilder, SetupDefinition[]> setup = builder => [];

        // Act
        using var _ = CocoarTestConfiguration.AppendConfiguration(rules, setup);

        // Assert
        Assert.True(CocoarTestConfiguration.IsActive);
        Assert.NotNull(CocoarTestConfiguration.Current);
        Assert.NotNull(CocoarTestConfiguration.Current!.Rules);
        Assert.NotNull(CocoarTestConfiguration.Current.Setup);
        Assert.Equal(TestConfigurationMode.Append, CocoarTestConfiguration.Current.ConfigurationMode);

        // Cleanup
        CocoarTestConfiguration.Clear();
    }

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}

public class TestConfigurationContextSetupTests
{
    [Fact]
    public void Replace_WithSetup_CreatesContextWithSetup()
    {
        // Arrange
        Func<SetupBuilder, SetupDefinition[]> setup = builder => [];

        // Act
        var context = TestConfigurationContext.Replace(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ],
            setup);

        // Assert
        Assert.Equal(TestConfigurationMode.Replace, context.ConfigurationMode);
        Assert.NotNull(context.Rules);
        Assert.Same(setup, context.Setup);
    }

    [Fact]
    public void Append_WithSetup_CreatesContextWithSetup()
    {
        // Arrange
        Func<SetupBuilder, SetupDefinition[]> setup = builder => [];

        // Act
        var context = TestConfigurationContext.Append(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ],
            setup);

        // Assert
        Assert.Equal(TestConfigurationMode.Append, context.ConfigurationMode);
        Assert.NotNull(context.Rules);
        Assert.Same(setup, context.Setup);
    }

    [Fact]
    public void Builder_WithRulesAndSetup_BuiltContextHasBoth()
    {
        // Arrange
        Func<Fluent.RulesBuilder, Rules.ConfigRule[]> rules = rule => [
            rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
        ];
        Func<SetupBuilder, SetupDefinition[]> setup = builder => [];

        // Act
        var context = new TestOverrideBuilder()
            .ReplaceConfiguration(rules, setup)
            .Build();

        // Assert
        Assert.Same(rules, context.Rules);
        Assert.Same(setup, context.Setup);
        Assert.Equal(TestConfigurationMode.Replace, context.ConfigurationMode);
    }

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}

public class ConfigManagerSetupIntegrationTests
{
    public ConfigManagerSetupIntegrationTests()
    {
        CocoarTestConfiguration.Clear();
    }

    [Fact]
    public void ConfigManager_AppliesTestSetupOverrides_WithReplaceConfiguration()
    {
        // Arrange
        var testSetupCalled = false;
        using var _ = CocoarTestConfiguration.ReplaceConfiguration(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ],
            setup =>
            {
                testSetupCalled = true;
                return [];
            });

        // Act
        var configManager = ConfigManager.Create(c => c.UseConfiguration(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "original" })
            ],
            setup => []));

        // Assert
        Assert.True(testSetupCalled);
    }

    [Fact]
    public void ConfigManager_AppliesTestSetupOverrides_WithAppendConfiguration()
    {
        // Arrange
        var testSetupCalled = false;
        using var _ = CocoarTestConfiguration.AppendConfiguration(
            rule => [],
            setup =>
            {
                testSetupCalled = true;
                return [];
            });

        // Act
        var configManager = ConfigManager.Create(c => c.UseConfiguration(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "original" })
            ],
            setup => []));

        // Assert
        Assert.True(testSetupCalled);
    }

    [Fact]
    public void ConfigManager_WorksWithoutSetup_WhenTestSetupIsNull()
    {
        // Arrange
        var configuredSetupCalled = false;
        using var _ = CocoarTestConfiguration.ReplaceConfiguration(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ]); // No setup parameter

        // Act
        var configManager = ConfigManager.Create(c => c.UseConfiguration(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "original" })
            ],
            setup =>
            {
                configuredSetupCalled = true;
                return [];
            }));

        // Assert - Configured setup should still run
        Assert.True(configuredSetupCalled);
    }

    [Fact]
    public void ConfigManager_AppliesTestSetupOverrides_FromAppliedContext()
    {
        // Arrange
        var testSetupCalled = false;
        var context = TestConfigurationContext.Replace(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "test" })
            ],
            setup =>
            {
                testSetupCalled = true;
                return [];
            });

        using var _ = CocoarTestConfiguration.Apply(context);

        // Act
        var configManager = ConfigManager.Create(c => c.UseConfiguration(
            rule => [
                rule.For<TestConfig>().FromStatic(_ => new TestConfig { Value = "original" })
            ],
            setup => []));

        // Assert
        Assert.True(testSetupCalled);
        var config = configManager.GetConfig<TestConfig>()!;
        Assert.Equal("test", config.Value);
    }

    private sealed class TestConfig
    {
        public string Value { get; set; } = "";
    }
}
