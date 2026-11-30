# Releasing Cocoar.Configuration

How changes become packages: the NuGet packages and the npm package `@cocoar/secrets`, all with one version.
The maintainer releases with the `cocoar-release` skill (`.alta/skills/cocoar-release`); this page explains what
happens underneath.

```mermaid
flowchart LR
  PR[pull request, Conventional Commit title] -->|ci.yml green, squash| D[develop]
  D -->|run by hand| B[X.Y.Z-beta.N: NuGet prerelease, npm dist-tag beta]
  B -->|internal apps test it| T[tag vX.Y.Z]
  T --> R[ci.yml: tests, NuGet, npm, docs, GitHub release last]
```

## One workflow

`.github/workflows/ci.yml` does everything:

| Event | Jobs |
|---|---|
| pull request, push to `develop`, `release/*`, `support/*` | .NET tests on Linux, Windows and macOS, the TypeScript client, the Agent Skill check, pack without publishing |
| run by hand | the same, then a beta on `develop`, `release/*` or `support/*` (any other branch packs only) |
| tag `vX.Y.Z` | the same checks, then `dotnet-releaser publish` (NuGet), npm (`latest`), the docs, and the GitHub release **last** |

When a step fails, nothing after it happens: no GitHub release without packages and docs.
`cd-deploy-docs.yml` deploys the docs of a tag by hand, for a release run whose docs job failed.

## Versions

The tag is the version; nothing in the repository holds it (`src/ts/secrets/package.json` keeps `0.0.0`).
On the tag MinVer reads it; between tags `scripts/release/version.mjs` counts from the last tag `vX.Y.Z` and the
build gets it as `MinVerVersionOverride`:

| Where | Version |
|---|---|
| tag `v6.2.0` | `6.2.0` |
| `develop`, 5 commits after `v6.1.1` | `6.2.0-beta.5` (run by hand), `6.2.0-ci.5` (any other build) |
| … with a breaking commit (`type!:`, `BREAKING CHANGE:`) | `7.0.0-beta.5` |
| `release/6.2`, `support/6.x` | `6.2.1-…`, `6.1.2-…` |

A beta creates no git tag, so the release notes always compare two releases. A local `dotnet pack` without a
version gets `X.Y.(Z+1)-ci.0.N` from MinVer.

## Publishing

- **NuGet**: `dotnet-releaser publish` with `src/dotnet-releaser.toml` builds and packs the solution and pushes every
  package with NuGet trusted publishing (GitHub OIDC, no API key). It writes nothing to GitHub. A beta pushes the
  packages of the pack job, also with trusted publishing.
- **npm**: `scripts/release/npm-pack.mjs` stamps the version and the commit (`gitHead`) into `@cocoar/secrets` and
  packs it; `npm-publish.mjs` publishes the tarball. A version that is already out from the same commit is skipped,
  from another commit it stops the run. `latest` moves only to a higher version (a patch of an older line gets
  `release-X.Y`), and `beta` follows a release when npm allows `npm dist-tag` for the package (otherwise a warning).
  npm accepts the tarball through **trusted publishing** (GitHub OIDC, npm 11.21.3, no token), with a provenance
  statement. Each npm package needs the connection once: `node scripts/release/trust-npm.mjs`, logged in to npm as an
  owner of `@cocoar` with 2FA. A new package cannot be connected before it exists on npm: publish its first version
  by hand from the tarball a beta run packed (`npm publish <tgz> --tag beta`), then run the script.
- Packages and docs leave only from `cocoar-dev/Cocoar.Configuration`; anywhere else every publish is a dry run.
  With the repository variable `SIMULATE_BUILD=true` (a sandbox only) the builds and tests are skipped, so the
  whole flow can be rehearsed in a minute per run.

## Release notes

The GitHub release is the record of a version; there is no CHANGELOG to maintain (`CHANGELOG.md` is frozen
history up to 6.1.1). It is created by `dotnet-releaser changelog` (`scripts/release/notes.mjs`,
`scripts/release/changelog.toml`) from the pull requests and commits since the previous tag, grouped by their
Conventional Commit type (AGENTS.md). For a feature release the skill puts a short summary above them.

## When something goes wrong

- The tag run fails before publishing: nothing is out. Fix it with a pull request, delete the tag, tag again.
- It fails while publishing: run the failed jobs again; NuGet skips duplicates and npm skips what is out already.
- The packages are out but the docs or the GitHub release failed: never tag again. Finish with the same scripts
  (`cd-deploy-docs.yml` with the tag, or `node scripts/release/notes.mjs X.Y.Z --update`), then fix the workflow.
- A release is wrong: never delete it. Unlist the NuGet packages, `npm deprecate` the npm version, and release a
  patch.
