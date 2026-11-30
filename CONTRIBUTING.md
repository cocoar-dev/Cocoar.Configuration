# Contributing

Thanks for your interest in contributing to Cocoar.Configuration!

## Getting started
- Fork the repository and create a branch `<type>/<short-name>` from `develop` (e.g. `fix/indexed-binding`).
- Ensure you have the .NET 10 SDK installed (the libraries target `net9.0` and `net10.0`).
- Run the test suite locally before opening a PR.

## Coding guidelines
- Prefer small, focused PRs.
- Keep public APIs stable; consider extension methods for new fluent entries.
- Add or update tests for all behavior changes.
- Keep provider options deterministic (stable keys) to preserve instance pooling.

## Testing
- Run all tests: `dotnet test ./src -c Release --filter "Type!=Performance"`
- For change-driven providers (file/HTTP), prefer deterministic waits (poll loops with upper bounds) to avoid flakiness.

## Commit/PR
- The pull request title is a [Conventional Commit](AGENTS.md#conventional-commits), e.g. `fix(core): …` or `feat(confighub)!: …`. Pull requests are squash-merged, and the release notes are generated from their titles, so there is no changelog file to edit.
- Reference related issues in the PR description.
- Describe user-facing changes and migration notes if any.
- How a merged change becomes a release: [RELEASING.md](RELEASING.md).

## License
By contributing, you agree that your contributions will be licensed under the [Apache-2.0 License](LICENSE).
