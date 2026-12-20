using System.Diagnostics;
using Cocoar.Configuration.Configure;
using Cocoar.Configuration.DI;
using Cocoar.Configuration.Fluent;
using Cocoar.Configuration.Providers;
using Cocoar.Configuration.Reactive;
using Cocoar.Configuration.Rules;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cocoar.Configuration.DI.Tests;

/// <summary>
/// Features contribute their rules and setup with <c>AddConfiguration</c>; the host composes them in one
/// <c>AddCocoarConfiguration</c>. These tests check what a host sees in the container.
/// </summary>
[Trait("Type", "Unit")]
public class AddConfigurationTests
{
    public interface IMailSettings { string Host { get; } }

    public sealed class MailSettings : IMailSettings
    {
        public string Host { get; set; } = "";
    }

    public interface IImportSettings { string Folder { get; } }

    public sealed class ImportSettings : IImportSettings
    {
        public string Folder { get; set; } = "";
    }

    private static ConfigRule[] MailRules(RulesBuilder rules) =>
    [
        rules.For<MailSettings>().FromStaticJson("""{"Host": "smtp.example.com"}""").Required()
    ];

    private static SetupDefinition[] MailSetup(SetupBuilder setup) =>
    [
        setup.ConcreteType<MailSettings>().ExposeAs<IMailSettings>()
    ];

    private static SetupDefinition[] ImportSetup(SetupBuilder setup) =>
    [
        setup.ConcreteType<ImportSettings>().ExposeAs<IImportSettings>()
    ];

    [Fact]
    public void TwoContributions_BothExposedInterfacesResolveInTheSameScope()
    {
        var services = new ServiceCollection();
        services.AddCocoarConfiguration(c => c
            .AddConfiguration(MailRules, MailSetup)
            .AddConfiguration(
                rules => [rules.For<ImportSettings>().FromStaticJson("""{"Folder": "/import"}""").Required()],
                ImportSetup));

        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        Assert.Equal("smtp.example.com", scope.ServiceProvider.GetRequiredService<IMailSettings>().Host);
        Assert.Equal("/import", scope.ServiceProvider.GetRequiredService<IImportSettings>().Folder);
    }

    [Fact]
    public void HostWithoutAContribution_StartsWithoutItsFileAndNeverTouchesIt()
    {
        var missingFile = Path.Combine(Path.GetTempPath(), $"cocoar-import-{Guid.NewGuid():N}.json");
        var importRulesBuilt = 0;

        ConfigRule[] ImportRules(RulesBuilder rules)
        {
            importRulesBuilt++;
            return [rules.For<ImportSettings>().FromFile(missingFile).Required()];
        }

        // Control: a host that adds the import feature does reach its required, missing file.
        var withImport = new ServiceCollection();
        var failure = Record.Exception(() => withImport.AddCocoarConfiguration(c => c
            .AddConfiguration(MailRules, MailSetup)
            .AddConfiguration(ImportRules, ImportSetup)));
        Assert.NotNull(failure);
        Assert.Equal(1, importRulesBuilt);

        var services = new ServiceCollection();
        services.AddCocoarConfiguration(c => c.AddConfiguration(MailRules, MailSetup));
        using var sp = services.BuildServiceProvider();

        Assert.Equal("smtp.example.com", sp.GetRequiredService<IMailSettings>().Host);
        Assert.Equal(1, importRulesBuilt);
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IImportSettings));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(ImportSettings));
    }

    [Fact]
    public async Task AfterAChange_ScopedValueStaysStableAndReactiveViewEmitsOnce()
    {
        var mailSource = new JsonSource("""{"Host": "h1"}""");

        var services = new ServiceCollection();
        services.AddCocoarConfiguration(c => c
            .AddConfiguration(rules => [rules.For<MailSettings>().FromObservable(mailSource)], MailSetup)
            .AddConfiguration(
                rules => [rules.For<ImportSettings>().FromStaticJson("""{"Folder": "/import"}""")],
                ImportSetup)
            .UseDebounce(25));

        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();
        var scopedBefore = scope.ServiceProvider.GetRequiredService<IMailSettings>();

        var mailEmissions = new List<string>();
        var reactiveMail = sp.GetRequiredService<IReactiveConfig<IMailSettings>>();
        using var mailSubscription = reactiveMail.Subscribe(new Recorder<IMailSettings>(v => { lock (mailEmissions) mailEmissions.Add(v.Host); }));

        Assert.Equal(["h1"], Snapshot(mailEmissions));

        mailSource.Push("""{"Host": "h2"}""");

        await WaitUntilAsync(() => reactiveMail.CurrentValue.Host == "h2", "the mail change to land");
        // A spurious second emission would arrive within a few debounce windows.
        await Task.Delay(250);

        Assert.Equal(["h1", "h2"], Snapshot(mailEmissions));
        Assert.Same(scopedBefore, scope.ServiceProvider.GetRequiredService<IMailSettings>());
        Assert.Equal("h1", scopedBefore.Host);

        using var laterScope = sp.CreateScope();
        Assert.Equal("h2", laterScope.ServiceProvider.GetRequiredService<IMailSettings>().Host);
    }

    private static string[] Snapshot(List<string> items)
    {
        lock (items) return items.ToArray();
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string description, int timeoutMs = 5000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds > timeoutMs)
                throw new TimeoutException($"Timeout waiting for {description} after {timeoutMs}ms");
            await Task.Delay(20);
        }
    }

    private sealed class Recorder<T>(Action<T> onNext) : IObserver<T>
    {
        public void OnNext(T value) => onNext(value);
        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }

    /// <summary>
    /// Replays its current JSON to each new subscriber, like a BehaviorSubject, without a System.Reactive
    /// dependency in this test project.
    /// </summary>
    private sealed class JsonSource(string initial) : IObservable<string>
    {
        private readonly List<IObserver<string>> _observers = new();
        private string _current = initial;

        public IDisposable Subscribe(IObserver<string> observer)
        {
            string current;
            lock (_observers)
            {
                _observers.Add(observer);
                current = _current;
            }

            observer.OnNext(current);
            return new Unsubscriber(this, observer);
        }

        public void Push(string json)
        {
            IObserver<string>[] observers;
            lock (_observers)
            {
                _current = json;
                observers = _observers.ToArray();
            }

            foreach (var observer in observers)
                observer.OnNext(json);
        }

        private sealed class Unsubscriber(JsonSource source, IObserver<string> observer) : IDisposable
        {
            public void Dispose()
            {
                lock (source._observers) source._observers.Remove(observer);
            }
        }
    }
}
