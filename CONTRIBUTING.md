# Contributing

## Building and testing

You need the .NET 10 SDK. From the root of the repository:

```bash
dotnet build WhereIsMyMoney.slnx -c Release -warnaserror -warnnotaserror:NU1901,NU1902,NU1903,NU1904
dotnet test WhereIsMyMoney.slnx -c Release --no-build
tests/release-scripts/run-tests.sh
```

These are the same steps that GitHub Actions runs on every pull request: the build must have no warning (the warnings of NuGet about vulnerabilities excepted), and all the tests must pass. The last command tests the scripts of the release; it needs `bash` and `git` (and `ruby` for the checks of the workflows, which are skipped without it).

To run the application: `dotnet run --project src/WhereIsMyMoney.Desktop`. A build that is not a release of macOS uses the test data of the Development environment, see [Data: test and production](README.md#data-test-and-production) in the README.

## Proposing a change

- For anything larger than a small fix, open an issue first: say what you want to change and why, so that the change is agreed before you work on it. The decisions about the design are the owner's.
- Fork the repository, make a branch, and open a pull request into `master`.
- The title of the pull request starts with a prefix, and the prefix decides the release: `feat!:` is a new major version (a breaking change), `feat:` a new minor version, `fix:` and `perf:` a new patch version. Every other prefix (`chore:`, `docs:`, `test:`, `refactor:`, `ci:`, `build:`, `style:`) makes no release. The rules are in the README, "Versioning".
- The description has a `## Summary` section. It becomes the notes of the release, so it is short and written for the people who use the application.
- The check of GitHub Actions must pass. The owner reviews the pull request, and only the owner merges it.

## Licence of a contribution

By sending a contribution you agree that it is under the licence of the project: the MIT License with the Commons Clause condition, see [LICENSE](LICENSE).
