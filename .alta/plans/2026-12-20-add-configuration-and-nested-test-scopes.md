---
title: Konfiguration aus mehreren Beiträgen zusammensetzen und verschachtelte Testkontexte wiederherstellen
status: done
created: 2026-12-20
summary: Ein neues `AddConfiguration` lässt Features ihre Regeln und ihr Setup einzeln beisteuern, statt dass der Host alles in einem `UseConfiguration` sammelt. Unabhängig davon stellt das Entsorgen eines Test-Scopes künftig den vorherigen Testkontext wieder her, statt ihn zu löschen.
---

# `AddConfiguration` und verschachtelte Testkontexte

Zwei Anliegen aus tellify, mit dessen Agent abgestimmt. Sie hängen nicht zusammen und kommen als **zwei Pull Requests**.

**A · Heute ersetzt jedes `UseConfiguration` das vorherige.** Ein Feature kann deshalb keine eigene Extension wie `c.AddMailConfiguration()` anbieten; der Host muss alle Regeln und Setups an einer Stelle einsammeln. Künftig fügt `AddConfiguration` einen Beitrag hinzu, und der Manager wird wie bisher einmal aus der kombinierten Liste gebaut.

**B · Heute löscht das Entsorgen eines Test-Scopes den Testkontext vollständig.** Wer innerhalb eines aktiven Kontexts kurz einen anderen verwendet, verliert danach den äußeren. Künftig ist danach wieder der Kontext aktiv, der vorher aktiv war.

## Was sich ändert

### A · `AddConfiguration` auf dem `ConfigManagerBuilder`

Eine neue öffentliche Methode in `src/Cocoar.Configuration/Core/ConfigManagerBuilder.cs`, also im Core und ohne DI nutzbar:

```csharp
public ConfigManagerBuilder AddConfiguration(
    Func<RulesBuilder, ConfigRule[]> rules,
    Func<SetupBuilder, SetupDefinition[]>? setup = null)
```

So sieht es beim Anwender aus:

```csharp
// Host
services.AddCocoarConfiguration(c => c
    .AddConfiguration(MailConfiguration.Rules, MailConfiguration.Setup)
    .AddConfiguration(ImportConfiguration.Rules));

// Feature
internal static class MailConfiguration
{
    public static ConfigRule[] Rules(RulesBuilder rules) =>
    [
        rules.For<MailOptions>().FromFile("appsettings.json").Select("Mail"),
        rules.For<MailOptions>().FromEnvironment("MAIL_")
    ];

    public static SetupDefinition[] Setup(SetupBuilder setup) =>
    [
        setup.ConcreteType<MailOptions>().ExposeAs<IMailSettings>()
    ];
}
```

Der Builder merkt sich die Beiträge in einer Liste und wertet sie **einmal im Build** aus. Danach sind Regeln, Typzuordnungen und DI-Registrierungen fest wie heute; zur Laufzeit kommt nichts hinzu.

```mermaid
flowchart LR
  U["Basis: letztes UseConfiguration<br/>(Regeln und Setup)"] --> A["Beiträge aus AddConfiguration<br/>in Aufrufreihenfolge"] --> L["Layer 2:<br/>UseServiceBackedConfiguration"] --> T["Test-Overrides<br/>(Replace / Append)"] --> M[ConfigManager]
```

Die Regeln im Einzelnen:

| Situation | Verhalten |
| --- | --- |
| Nur `UseConfiguration` | Unverändert, beide Überladungen. |
| `UseConfiguration` und `AddConfiguration` gemischt | `UseConfiguration` ersetzt nur die Basis (Regeln und Basis-Setup). Die Beiträge bleiben, egal in welcher Reihenfolge aufgerufen wurde. `Add(A) → Use(B) → Add(C) → Use(D)` ergibt D, A, C. |
| Beitrag ohne Setup | Trägt kein Setup bei und löscht keines. |
| Mehrere Regeln für denselben Typ | Bestehendes Layering pro Eigenschaft; der spätere Beitrag gewinnt. |
| Dasselbe Interface von zwei Beiträgen exponiert | Wie heute in `ExposureRegistry`: der spätere gewinnt, Warnung 3001. Keine Deduplizierung, keine Exception. |
| Test-Overrides | Unverändert. `ReplaceConfiguration` ersetzt die kombinierten Regeln, `AppendConfiguration` hängt an, das Test-Setup wird wie bisher angehängt. |

Das Setup der Basis und der Beiträge wird zu einer Funktion zusammengefügt, so wie `ConfigManager.ApplyTestSetupOverrides` es für das Test-Setup schon tut. Ohne Beiträge geht `_setup` unverändert an `Configure`, damit der bestehende Weg gleich bleibt.

`Build()` und `BuildAsync()` enthalten heute dieselbe Vorbereitung doppelt. Sie wandert in eine gemeinsame private Methode, bevor die Beiträge dazukommen; die beiden Methoden unterscheiden sich dann nur noch in `Initialize` und `InitializeAsync`.

### B · Ein Scope stellt seinen Vorgänger wieder her

Alles in `src/Cocoar.Configuration/Testing/CocoarTestConfiguration.cs`. Die öffentliche API bleibt, es gibt kein `Push`.

Das `AsyncLocal` hält künftig statt des Kontexts einen unveränderlichen Knoten:

```csharp
private sealed class Activation(TestConfigurationContext context, Activation? previous)
{
    public TestConfigurationContext Context { get; } = context;
    public Activation? Previous { get; } = previous;
}

private static readonly AsyncLocal<Activation?> s_activation = new();

public static TestConfigurationContext? Current => s_activation.Value?.Context;
```

Jede Aktivierung erzeugt einen eigenen Knoten. Damit gibt es keinen Stack, den mehrere geerbte Ausführungskontexte teilen könnten, und zwei Aktivierungen derselben Kontextinstanz bleiben unterscheidbar.

```mermaid
stateDiagram-v2
    [*] --> A: Apply(a)
    A --> B: Apply(b)
    B --> A: Dispose des inneren Scopes
    A --> [*]: Dispose des äußeren Scopes
    B --> [*]: Clear()
```

| Aufruf | Heute | Künftig |
| --- | --- | --- |
| `Dispose()` eines Scopes aus `Apply` | Kontext wird `null` | Vorgänger wird aktiv, wenn der eigene Knoten noch der aktuelle ist; sonst passiert nichts |
| `Dispose()` eines automatisch aktiven Builders (`ReplaceConfiguration`, `AppendConfiguration`, `ReplaceSecretsSetup`) | Kontext wird `null` | Der Zustand vor der ersten Aktivierung des Builders wird aktiv |
| Verkettete Aufrufe eines automatisch aktiven Builders | Jeder Aufruf überschreibt den Kontext | Jeder Aufruf ersetzt nur den eigenen Knoten, der Vorgänger bleibt |
| `Dispose()` von `new TestOverrideBuilder()` | Löscht den aktiven Kontext | Verändert nichts |
| `Clear()` | Kontext wird `null` | Unverändert. Danach stellt kein alter Scope etwas wieder her |
| Äußerer Scope wird vor dem inneren entsorgt | Kontext wird `null` | `Dispose(A)` bleibt wirkungslos, solange B aktiv ist; `Dispose(B)` stellt A wieder her |

`TestConfigurationScope` bleibt ein `readonly struct` und bekommt ein privates Feld für seinen Knoten. Der Standardwert `default(TestConfigurationScope)` hat keinen Knoten; sein `Dispose()` tut künftig nichts.

Das Muster aus der Doku, `Apply` im Konstruktor und `Clear()` in `Dispose()`, funktioniert unverändert.

## Schritte

### Pull Request 1 · `feat(core): add AddConfiguration to compose rules and setup from several contributions`

Branch `feat/add-configuration`.

> **Umgesetzt** auf `feat/add-configuration`. Ergänzt nach der Review: Der Analyzer `COCFG002` prüft nur noch die Argumente von `UseConfiguration`, nicht die Aufrufkette davor; sonst meldete er `AddConfiguration(abhängig).UseConfiguration(basis)` fälschlich als Fehler. Beiträge prüft er bewusst nicht. Abweichungen bei den Tests: „meldet genau einmal“ gilt für die geänderte Sicht (eine unveränderte Sicht meldet bei jedem Recompute ebenfalls, auch ohne Beiträge), und der Layer-2-Test prüft, dass die Aktivierung die Beiträge nicht erneut abruft, statt einer festen Zahl.

- [x] 1. In `ConfigManagerBuilder.cs` die gemeinsame Vorbereitung von `Build()` und `BuildAsync()` in eine private Methode ziehen. Verhalten unverändert; die bestehenden Tests bleiben grün.
- [x] 2. `AddConfiguration` mit XML-Kommentar und Beispiel ergänzen (`ArgumentNullException` für `rules`), die Beitragsliste im Build auswerten: Regeln in der Reihenfolge Basis, Beiträge, Layer 2; Setup als eine zusammengefügte Funktion. Die XML-Kommentare von `UseConfiguration` um den Satz ergänzen, dass es die Basis ersetzt und Beiträge bestehen lässt.
- [x] 3. Tests in `src/tests/Cocoar.Configuration.Core.Tests/Core/ConfigManagerBuilderTests.cs`, jeweils für `Create` und `CreateAsync`:
  - zweites `UseConfiguration` ersetzt Regeln und Setup des ersten, auch mit vorgefertigten Regeln (hält das heutige Verhalten fest)
  - zwei Beiträge liefern beide Werte; ein Beitrag ohne Setup; ein Beitrag mit mehreren Setup-Definitionen
  - `Add(A) → Use(B) → Add(C) → Use(D)` ergibt D, A, C für Regeln und Setup
  - gleiche Werte und Typzuordnungen wie die Referenz mit `SelectMany`
  - Layering pro Eigenschaft über zwei Beiträge für denselben Typ; eine spätere Regel sieht frühere Ergebnisse, auch nach einem Reload
  - `ReplaceConfiguration`: die Regelobjekte der Beiträge entstehen, ihre Provider werden nie abgerufen; `AppendConfiguration` gewinnt gegen die Beiträge; Test-Setup bleibt additiv
- [x] 4. Tests in `src/tests/Cocoar.Configuration.DI.Tests`: beide exponierten Interfaces im selben Scope auflösbar; ein Host ohne den zweiten Beitrag startet ohne dessen Datei, ruft dessen Provider nie ab und registriert dessen Interface nicht; nach einer Änderung bleibt der aufgelöste Scoped-Wert stabil, die reaktive Sicht meldet genau einmal.
- [x] 5. Test in `src/tests/Cocoar.Configuration.ServiceBacked.Tests`: Layer 2 folgt auf die Beiträge und wird wie bisher beim Start aktiviert.
- [x] 6. Doku: neuer Abschnitt in `website/guide/configuration/rules.md` (Beiträge mehrerer Features, Reihenfolge, Mischung mit `UseConfiguration`), ein Verweis in `website/guide/configuration/setup.md`. Danach `node website/scripts/sync-skill.mjs`.

### Pull Request 2 · `fix(core): disposing a test configuration scope restores the previous context`

Branch `fix/nested-test-scopes`.

> **Umgesetzt** in Commit `794d08f` auf `fix/nested-test-scopes`. Abweichung nach der Review: Der Builder merkt sich keinen eigenen Knoten; stattdessen trägt der Knoten seinen Besitzer (`Owner`). So folgt der Zustand dem Ausführungskontext, auch wenn ein Builder in einer abgewarteten `async`-Hilfsmethode weiterverkettet oder entsorgt wird.

- [x] 7. In `CocoarTestConfiguration.cs` den Knoten einführen und `Apply`, `Clear`, `Current`, `IsActive` und `SetContext` darauf umstellen. `TestConfigurationScope` merkt sich seinen Knoten und stellt in `Dispose()` den Vorgänger nur wieder her, wenn der Knoten noch der aktuelle ist.
- [x] 8. `TestOverrideBuilder`: den eigenen Knoten merken, bei jedem verketteten Aufruf nur ihn ersetzen, in `Dispose()` den Vorgänger wiederherstellen. Ein Builder ohne automatische Aktivierung tut in `Dispose()` nichts. XML-Kommentare von `Apply`, den beiden `Dispose()` und der Klassen an das neue Verhalten anpassen.
- [x] 9. Tests in `src/tests/Cocoar.Configuration.Core.Tests/Testing/CocoarTestConfigurationTests.cs`:
  - die beiden Repro-Tests aus dem Feature Request (verschachtelte Scopes; inaktiver Builder)
  - A → B → C wird rückwärts sichtbar, auch nach `await` und bei einer Exception
  - gemischte Einstiege über `Apply`, `ReplaceConfiguration` und `AppendConfiguration`
  - verketteter Builder stellt den Zustand vor seiner ersten Aktivierung wieder her
  - zwei gezielt überlappende Tasks erben A, aktivieren B und C und sehen danach jeweils A; der Elternkontext bleibt A
  - drei nacheinander gebaute Manager lesen die Werte A, B, A; der erste Manager behält A während des inneren Scopes
  - `Clear()` im inneren Scope, doppelte Entsorgung, Kopie des Structs, `Dispose(A)` vor `Dispose(B)`
  - `Apply_CanBeCalledMultipleTimes_EachScopeClears` bleibt gültig und bekommt einen passenden Namen
- [x] 10. Test in `src/tests/Cocoar.Configuration.Secrets.Tests/ReplaceSecretsSetupTests.cs`: ein verketteter Builder mit `ReplaceSecretsSetup` hinterlässt nach `Dispose()` keinen Zwischenstand.
- [x] 11. Doku: Abschnitt „Disposal“ in `website/guide/testing/overrides.md` neu schreiben (Wiederherstellung, Verschachtelung, LIFO-Reihenfolge, `Clear()` als harter Reset), `website/guide/testing/integration.md` und `src/Examples/TestingOverridesExample/README.md` auf Sätze prüfen, die das Löschen beschreiben. Danach `node website/scripts/sync-skill.mjs`.

## Wie es geprüft wird

- [x] `dotnet build ./src -c Release` ohne neue Warnungen (je Branch: 0 Fehler, keine Warnung aus den geänderten Dateien).
- [x] `dotnet test ./src -c Release --filter "Type!=Performance"` ist grün, je Pull Request, mit einer Ausnahme: In `Providers.Tests` schlagen lokal 6 bis 10 Datei-Watcher-Tests mit Timeouts fehl, auf unverändertem `develop` genauso (10). Sie hängen nicht an diesen Änderungen; die CI muss es bestätigen.
- [x] Die 14 neuen Tests für verschachtelte Scopes schlagen gegen den alten Code fehl und laufen danach durch. Der Repro-Test zu A hält das heutige Verhalten von `UseConfiguration` fest und ist vorher wie nachher grün.
- [x] `node website/scripts/sync-skill.mjs --check` meldet keine Abweichung.
- [x] `node scripts/check-conventional.mjs --title "…"` nimmt beide Titel an.

## Entscheidungen

| Entscheidung | Wahl | Warum |
| --- | --- | --- |
| Form der API für A | Eine Methode `AddConfiguration`, kein `IConfigurationModule` | Ein Modulvertrag lässt sich in wenigen Zeilen darauf bauen; tellify braucht ihn nicht. |
| Mischung von `UseConfiguration` und `AddConfiguration` | Erlaubt: Basis, dann Beiträge | `UseServiceBackedConfiguration` verhält sich heute schon so; tellify hat zugestimmt. |
| Konflikte beim Setup | Später gewinnt, Warnung 3001 | Bestehendes Verhalten; tellify lehnt doppelte Typen selbst ab. |
| Überladung für vorgefertigte `IEnumerable<ConfigRule>` | Nicht jetzt | Niemand braucht sie; sie lässt sich später ergänzen. |
| API für B | Bestehende Scopes korrigieren, kein `Push` | Wer Scopes nacheinander nutzt, merkt nichts; verschachtelt ist das heutige Ergebnis unerwartet. |
| Falsche Entsorgungsreihenfolge | Dokumentieren und testen, nicht abfangen | Ein Mechanismus dafür wäre mehr Code als der Fehlerfall wert ist; tellify hat zugestimmt. |
| `default(TestConfigurationScope).Dispose()` | Tut nichts mehr (heute: `Clear()`) | Ein Scope ohne Aktivierung hat nichts wiederherzustellen. |
| Einstufung von B | `fix(core)` im Patch-Release, kein Breaking Change (vom Maintainer entschieden) | Die Doku beschreibt das Löschen zwar ausdrücklich, aber betroffen ist nur, wer Scopes verschachtelt und sich auf das Löschen des äußeren verlässt. In tellify, story-art und Modgud gibt es das laut dem tellify-Agent nicht. |

## Risiken

- **Jemand verlässt sich auf das Löschen.** Ein Test, der nach einem inneren Scope einen Manager ohne Overrides erwartet, bekäme künftig den äußeren Kontext. Das fällt als fehlschlagender Test auf, nicht still; `Clear()` stellt das alte Verhalten her.
- **Reihenfolge wird zur Rangfolge.** Mit `AddConfiguration` entscheidet die Aufrufreihenfolge im Host, welcher Beitrag gewinnt, und Konflikte sind über mehrere Features verteilt schwerer zu sehen. Die Warnung 3001 und der Doku-Abschnitt benennen das.

## Nicht enthalten

- Beiträge nach dem Build, aus dem DI-Container oder per Assembly-Scanning.
- Additive Beiträge für Layer 2; `UseServiceBackedConfiguration` ist bereits additiv.
- Ein automatisches Zusammenführen äußerer und innerer Testkontexte: innen gilt nur der innere.
- Eine Exception, wenn der Builder nach dem Build noch verwendet wird.
- Das Entfernen des Workarounds in story-art und die Umstellung von tellify; das geschieht dort nach dem Release.
