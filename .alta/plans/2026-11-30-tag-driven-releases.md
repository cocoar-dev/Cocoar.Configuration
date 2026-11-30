---
title: Releases vom Tag aus, mit dotnet-releaser und generierten Release-Notes
status: in-progress
created: 2026-11-30
summary: Ein ci.yml ersetzt die Workflows 01–06. Ein Tag vX.Y.Z baut, testet und veröffentlicht NuGet und @cocoar/secrets, deployt die Docs und legt als letzten Schritt das GitHub-Release mit Notes aus dotnet-releaser an. Betas startet man von Hand. GitVersion und der gepflegte CHANGELOG entfallen. Übernommen aus CodeAlta und cocoar-ui-vue.
---

# Releases vom Tag aus

**Heute ist es umgekehrt:** Man legt ein GitHub-Release an, und erst dieses Release löst Build, Tests und das Publish aus (`04-publish-stable.yml`). Damit stehen Release und Notes schon, bevor feststeht, ob die Pakete überhaupt hinauskommen. Die Notes kommen aus einem `CHANGELOG.md`, das von Hand gepflegt wird, und die Versionen aus GitVersion. `@cocoar/secrets` hat einen eigenen Workflow, der nur von Hand startet und noch nie veröffentlicht hat (npm: 404).

**Künftig startet der Tag alles, und das GitHub-Release kommt als Letztes.** Das Muster stammt aus CodeAlta (`src/dotnet-releaser.toml`, `ci.yml`, Skill `codealta-release`) und ist in cocoar-ui-vue schon im Einsatz (`RELEASING.md`, `scripts/release/`, Skills `cocoar-release` und `cocoar-pr`).

```mermaid
flowchart LR
  PR[PR, Conventional-Commit-Titel] -->|ci.yml grün, squash| D[develop]
  D -->|ci.yml von Hand| B[X.Y.Z-beta.N: NuGet + npm beta]
  B -->|interne Apps testen| T[Tag vX.Y.Z]
  T --> R[ci.yml: Tests 3 OS, dotnet-releaser Pack + NuGet, npm, Docs, GitHub-Release zuletzt]
```

## Entscheidungen (vom Maintainer bestätigt, 2026-11-30)

- **Die Version kommt allein aus dem Tag.** Im Repository steht keine Version. Auf dem Tag liefert MinVer die Version (wie in CodeAlta). Für Betas und CI-Builds berechnet ein `version.mjs` nach dem Schema von ui-vue die Version und gibt sie als `MinVerVersionOverride` an den Build weiter.
- **`@cocoar/secrets` bekommt dieselbe Version wie das .NET-Release**, Beta wie Stable, und wird im selben Lauf veröffentlicht. Die erste Veröffentlichung trägt also die nächste Version, z. B. 6.2.0. `package.json` bleibt auf `0.0.0`, die echte Version wird im Build eingestempelt.
- **Die Tests laufen auf Linux, Windows und macOS**, bei PR, Push, Beta und Tag. Der Alpha-Build bei jedem Push auf `develop` fällt weg.
- **NuGet wird per Trusted Publishing veröffentlicht** (`trusted_publishing = true` wie in CodeAlta, Job mit `id-token: write`). npm nutzt fürs Erste weiter `NPM_TOKEN`, weil sich ein Trusted Publisher auf npm erst einrichten lässt, wenn das Paket existiert. Die Umstellung kommt nach dem ersten Release.
- **Die anderen Repos bleiben außen vor** (JsEval, SignalARRR usw.).

## Versionen

| Wo | Version |
|---|---|
| Tag `v6.2.0` | `6.2.0` |
| `develop`, 5 Commits nach `v6.1.1` | `6.2.0-beta.5` (von Hand gestartet) bzw. `6.2.0-ci.5` (ohne Publish) |
| … mit Breaking-Commit (`type!:`, `BREAKING CHANGE:`) | `7.0.0-beta.5` |
| `release/6.2`, `support/6.x` | `6.2.1-…` |

Eine Beta erzeugt keinen Git-Tag. Die Notes vergleichen deshalb immer zwei Releases miteinander.

## ci.yml: ein Workflow für alles

| Ereignis | Jobs |
|---|---|
| Pull Request, Push auf `develop`/`release/*`/`support/*` | .NET-Tests (3 OS), TypeScript-Build und -Test, Agent Skill `--check`, Pack (ohne Publish) |
| von Hand (workflow_dispatch) | dasselbe, danach eine Beta: NuGet-Prerelease auf nuget.org und npm mit dist-tag `beta`. Auf einem anderen Branch als `develop` wird nichts veröffentlicht (Dry-Run). |
| Tag `vX.Y.Z` | Tests (3 OS), danach `dotnet-releaser run` (Pack und NuGet, ohne Changelog), npm `latest`, Docs nach Shelf (`vX.Y`), **zuletzt** `dotnet-releaser changelog --update` |

Schlägt ein Schritt fehl, läuft nichts danach: Ohne Pakete und Docs gibt es kein GitHub-Release. Veröffentlicht wird nur aus `cocoar-dev/cocoar.configuration`, an jedem anderen Ort ist jeder Publish ein Dry-Run. Mit der Repository-Variable `SIMULATE_BUILD=true`, die nur in einer Sandbox gesetzt wird, entfallen die Tests, sodass ein Proberun etwa eine Minute dauert.

## Schritte

### 1. Vorbereitung
- [x] Branch `ci/tag-driven-releases` von `origin/develop`.
- [x] Prüfen, welche Workflow-Pfade heute gefiltert werden (01/02: `src/**`; 07: `website/**`). Ein Docs-only-PR muss den Skill-Check trotzdem durchlaufen, deshalb kommt `paths-ignore` nur für `.alta/**` und `*.md` an der Wurzel, nicht für `website/**`. *Abweichung:* gar kein Pfadfilter. Ein PR, der nur `.alta/` oder `*.md` ändert, bekäme sonst keinen Lauf, und weder `pr.mjs` noch die Pflicht-Checks könnten ihn mergen (wie in ui-vue).

### 2. Versionierung
- [x] `MinVer` in `Directory.Packages.props` und als `PrivateAssets="all"` für alle packbaren Projekte (`Directory.Build.props`, Bedingung `IsPackable`). `MinVerTagPrefix=v`, `MinVerDefaultPreReleaseIdentifiers=ci.0`. *Abweichung:* MinVer gilt für alle Projekte, ohne Bedingung: `IsPackable` setzen die Projekte erst nach `Directory.Build.props`. Für Test- und Beispielprojekte ist das wirkungslos.
- [x] `scripts/release/version.mjs`, übernommen aus ui-vue: Kanäle `beta|alpha|ci`, Erkennung von Breaking-Commits, Maintenance-Branches.
- [x] `GitVersion.yml` und alle GitVersion-Schritte löschen.
- [x] Lokal prüfen: `dotnet pack` auf `develop` ergibt `6.1.2-ci.0.N` bzw. mit Override `6.2.0-beta.N`. Auf einem lokalen Tag `v9.9.9` ergibt es `9.9.9`. Den lokalen Tag danach wieder löschen.

### 3. dotnet-releaser
- [x] `src/dotnet-releaser.toml`: `profile = "custom"`, `[msbuild] project = "Cocoar.Configuration.slnx"`, `[test] enable = false` (die Tests laufen vorher in der 3-OS-Matrix), `[nuget] trusted_publishing = true`, `[changelog] publish = false` (das Release kommt erst ganz am Ende). *Zusätzlich:* `[github] publish = false` und kein GitHub-Token. Nur so schreibt `dotnet-releaser publish` nichts nach GitHub und prüft auch keinen Branch. Die Version setzt ci.yml über die Umgebungsvariable `MinVerVersionOverride` auf den Tag.
- [x] `scripts/release/changelog.toml` und `notes.mjs` aus ui-vue übernehmen: Kategorien nach Conventional-Commit-Typ, `owners = ["windischb"]`, `__OWNER__`/`__REPO__` werden ersetzt, damit eine Sandbox ihre eigenen Releases schreibt.
- [x] Die Liste der Pakete, die dotnet-releaser packt, mit den 12 packbaren Projekten abgleichen (`Secrets.Cli` ist ein Tool, `Analyzers` ist ein Analyzer-Paket). `X509Encryption` ist nicht packbar und bleibt das auch. Lokal mit `dotnet-releaser build` geprüft: 12 Pakete.

### 4. npm (@cocoar/secrets)
- [x] `scripts/release/npm.mjs`: Version in `src/ts/secrets/package.json` einstempeln, packen und veröffentlichen. Ist dieselbe Version vom selben Commit (`gitHead`) schon draußen, wird übersprungen; kommt sie von einem anderen Commit, bricht der Lauf ab. `latest` zieht nur bei einer höheren Version nach, `beta` folgt dem Release. *Umsetzung:* zwei Skripte, `npm-pack.mjs` (einstempeln, packen, `package.json` danach zurücksetzen) und `npm-publish.mjs`.
- [x] `package.json` → `"version": "0.0.0"`. Das README bleibt (`npm install @cocoar/secrets` funktioniert nach dem ersten Release).
- [x] `06-publish-npm.yml` löschen.

### 5. ci.yml
- [x] Jobs: `test` (Matrix ubuntu/windows/macos), `typescript`, `skill`, `pack` (Version, Pack, Artefakt), `publish-beta` (nur dispatch), `release` (nur Tag: dotnet-releaser), `npm`, `docs`, `github-release`, jeweils mit `needs`-Kette. *Namen:* `beta` („Publish the beta“), `release` („Publish NuGet (dotnet-releaser)“), dazu ein Job `version`.
- [x] Release-Job: Der getaggte Commit muss auf `develop`, `release/*` oder `support/*` liegen (wie in ui-vue). Das Tag-Format muss `vX.Y.Z` sein.
- [x] Actions auf aktuelle Versionen mit Node 24 heben (`checkout@v6`, `setup-dotnet@v5`, `setup-node@v6`, `upload-artifact@v7`, `download-artifact@v8`).
- [x] Docs-Job wie bisher (VitePress, zip, Shelf `configuration/versions/vX.Y`), nur im Repo `cocoar-dev`.
- [x] `01`–`04` und `07` löschen. `05-deploy-docs.yml` bleibt als Notweg, umbenannt in `cd-deploy-docs.yml`, mit `ref`-Input.

### 6. Changelog und Paket-Metadaten
- [x] `CHANGELOG.md` einfrieren: oben ein Hinweis, dass ab 6.2.0 die GitHub-Releases die Notes enthalten. Der Block `[Unreleased]` wandert nach `tmp/release-6.2.0/summary.md` (Grundlage für die Release-Tour) und wird aus der Datei entfernt. *Umsetzung:* Der Block liegt in `tmp/release-6.2.0/unreleased-from-changelog.md`. Die Historie stammt jetzt aus der ausführlicheren Website-Fassung, denn die beiden Kopien waren auseinandergelaufen. `website/changelog.md` bindet sie per `@include` ein.
- [x] `Directory.Build.props`: `CHANGELOG.md` nicht mehr ins Paket packen. `PackageReleaseNotes` → `https://github.com/cocoar-dev/cocoar.configuration/releases/tag/v$(Version)`. *Umsetzung:* in `src/Directory.Build.targets` nach dem Target `MinVer`, weil die Version erst dann feststeht. Für Betas steht dort ein Link auf die Release-Liste.
- [x] Prüfen, ob die Website oder `llms.txt` auf `CHANGELOG.md` verweisen, und dann auf die Releases umstellen. Danach `node website/scripts/sync-skill.mjs` ausführen.

### 7. Doku für Mitwirkende
- [x] `RELEASING.md` (wie in ui-vue, für .NET und npm). Darin ein Abschnitt „Wenn etwas schiefgeht“: NuGet-Pakete werden unlisted statt gelöscht, npm-Versionen deprecated.
- [x] Abschnitt „Pull requests“ in `AGENTS.md`: Conventional-Commit-Titel, der Typ richtet sich nach den Nutzern der Pakete, Scope ist das Paket, ein `!` markiert Breaking. Squash-Merge. Aus „Release Readiness B)“ fällt „CHANGELOG pflegen“ heraus, dafür kommt „Zusammenfassung über den generierten Notes“ hinein.
- [x] `CLAUDE.md` und `CONTRIBUTING.md` auf den neuen Ablauf und die Workflow-Namen anpassen.
- [x] `.github/PULL_REQUEST_TEMPLATE.md` prüfen bzw. anlegen (Titel-Regel).

### 8. Skills
- [x] `.alta/skills/cocoar-pr` aus ui-vue übernehmen: ohne Visual-Baselines, mit `scripts/check-conventional.mjs`, lokale Checks `dotnet build/test` und `pnpm -C src/ts build test`.
- [x] `.alta/skills/cocoar-release` übernehmen: `preflight`, `changes`, `beta`, `ci`, `tag`, `release-run`, `nuget`, `npm`, `docs`, `notes`, `links`. `nuget X.Y.Z` prüft alle 12 Pakete auf nuget.org. Den bekannten Fehler aus ui-vue (`r3fp`: `release-run` wertet laufende Jobs als FAIL) beim Übernehmen hier richtig lösen, nicht mitkopieren.

### 9. Probelauf in der Sandbox
- [x] Privater Klon `cocoar-dev/cocoar.configuration-release-sandbox` (oder unter dem Account des Maintainers), Variable `SIMULATE_BUILD=true`. Angelegt als `windischb/cocoar-configuration-release-sandbox`.
- [x] Durchspielen: PR → develop → Beta (Dry-Run) → Tag `v6.2.0` → GitHub-Release mit generierten Notes in der Sandbox. Erneut ausführen, um zu sehen, dass alles idempotent übersprungen wird. Einen fehlerhaften Tag löschen und neu taggen. *Ergebnis:* Alles grün. Dabei fiel auf, dass `scripts/release/` von `[Rr]elease/` ignoriert wurde (behoben). `pr.mjs` lehnte den roten PR ab und mergte ihn nach der Korrektur. Ein zweiter Tag-Lauf aktualisierte nur das eine Release. `notes` setzte die Zusammenfassung; die Link-Prüfung fragt jetzt bei privaten Compare-Links die API. Statt einen Tag zu löschen, wurde `tag 6.2.1` auf einem Commit ohne Beta getestet: korrekt abgelehnt. Nicht getestet wurden der echte NuGet-Push und das echte npm-Publish, weil die Sandbox nichts veröffentlicht. Die Versionsvorgabe für dotnet-releaser ist lokal geprüft (12 Pakete als `6.2.0`).
- [ ] Danach die Sandbox löschen bzw. archivieren (Entscheidung des Maintainers).

### 10. Einrichtung durch den Maintainer (außerhalb des Repos)
- [x] nuget.org: Trusted-Publishing-Policy für `cocoar-dev/cocoar.configuration`, Workflow `ci.yml`, für alle 12 Pakete (bzw. den Owner). Danach kann `NUGET_API_KEY` weg. *Ergebnis:* Policy des Owners `cocoar`, Glob `Cocoar.Configuration*`, angelegt vom Benutzer `bwi-cocoar` (#67). Die Beta `6.2.0-beta.15` ging so auf NuGet.
- [x] Prüfen, ob `NPM_TOKEN` Schreibrechte im Scope `@cocoar` hat (in ui-vue funktioniert das). *Ergebnis:* Der Token gilt nicht mehr (npm 404 bei der ersten Beta); ui-vue veröffentlicht seit #82 per npm Trusted Publishing. Umgestellt wie dort (`trust-npm.mjs`, npm 11.21.3, kein Token). Die erste Version von `@cocoar/secrets` (`6.2.0-beta.15`, CI-Tarball) veröffentlicht der Maintainer von Hand, dann verbindet `trust-npm.mjs` das Paket.
- [x] Branch-Schutz auf `develop`: Pflicht-Checks auf die neuen Jobnamen umstellen. *Ergebnis:* Kein aktiver Schutz; im deaktivierten Ruleset `develop: integration` stehen die neuen Namen, `tags v*` erlaubt das Löschen eines Tags.

### 11. PR und erstes Release
- [x] PR `ci: releases start from the tag (dotnet-releaser, generated notes)` gegen `develop`, CI grün: #65 (Linux 852, Windows 817 Tests bestanden; macOS ohne Docker überspringt Marten).
- [ ] Nach dem Merge: Beta `6.2.0-beta.N` mit dem Skill (die erste Veröffentlichung von `@cocoar/secrets`, dist-tag `beta`).
- [ ] Release `v6.2.0` mit dem Skill, die Zusammenfassung aus dem eingefrorenen `[Unreleased]` darüber.

## Risiken

- **Trusted Publishing für NuGet ist nicht eingerichtet, wenn getaggt wird:** Der Release-Job scheitert vor dem Push, es ist nichts draußen, und man kann neu taggen. Schritt 10 muss deshalb vor dem ersten Tag erledigt sein.
- **dotnet-releaser erwartet, dass die Paketversion zum Tag passt.** Wenn MinVer auf dem Tag nicht greift (flacher Checkout), bricht der Lauf ab. Daher `fetch-depth: 0`, und der Probelauf in Schritt 9 deckt das ab.
- **Die Marten-Tests starten PostgreSQL über Testcontainers** und überspringen sich ohne Docker selbst (macOS- und Windows-Runner). Sie laufen also nur auf Linux wirklich. Die Linux-Zeile der Matrix muss Docker behalten (`ubuntu-latest`, kein Container-Job).
