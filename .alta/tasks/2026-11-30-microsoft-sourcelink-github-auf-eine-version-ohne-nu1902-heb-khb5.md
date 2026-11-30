---
title: "Microsoft.SourceLink.GitHub auf eine Version ohne NU1902 heben"
kind: problem
status: pending
created: 2026-11-30
summary: "Jeder Build und jedes Pack warnt NU1902: Microsoft.Build.Tasks.Git 8.0.0 (über Microsoft.SourceLink.GitHub 8.0.0) hat eine bekannte Sicherheitslücke (GHSA-23fw-v26w-5fgq)."
---

## Why

`dotnet pack ./src -c Release` und `dotnet-releaser build src/dotnet-releaser.toml` (2026-11-30) melden für jedes packbare Projekt:

```
warning NU1902: Das Paket "Microsoft.Build.Tasks.Git" 8.0.0 weist eine bekannte Moderat Schweregrad-Sicherheitsanfälligkeit auf, https://github.com/advisories/GHSA-23fw-v26w-5fgq.
```

Es ist eine Build-Abhängigkeit (`PrivateAssets="All"`) und kommt nicht in die Pakete. Trotzdem steht die Warnung in jedem CI-Log und verdeckt echte Warnungen.

## What to do

`Microsoft.SourceLink.GitHub` in `src/Directory.Packages.props` auf die aktuelle Version heben (oder auf das in das .NET SDK eingebaute SourceLink umstellen und die Referenz entfernen), dann prüfen, dass `dotnet pack` ohne NU1902 läuft und die `.snupkg`/SourceLink-Informationen weiter stimmen.

## Where

`src/Directory.Packages.props` (`Microsoft.SourceLink.GitHub` 8.0.0), `src/Directory.Build.props` (PackageReference).
