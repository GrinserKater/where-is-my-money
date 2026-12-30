# Where Is My Money

A personal finance tracking app for desktop (macOS), iOS, and Android.
Built for individuals who want full control over their financial data — no mandatory accounts, no cloud services, no bank connections.

## Philosophy

- **Privacy first.** Your data stays with you. Sync via iCloud, WebDAV, or any file-based cloud storage of your choice.
- **No vendor lock-in.** No required accounts, no subscriptions, no external servers.
- **Open source.** Free to use, inspect, and contribute to.

## Features

### Accounts
- Multiple accounts, each with its own currency, an emoji icon and a colour
- Account groups; hiding and archiving accounts; reordering by drag and drop

### Transactions
- Income, expense, transfers between accounts and balance adjustments
- Transactions in a foreign currency, with an exchange rate
- Categories with subcategories, payees and payers, and up to 5 tags per transaction
- Description, note, colour, date and time
- Search and filtering of the transaction list
- Import of transactions from a JSON file
- Import from the Debit&Credit app, read directly from its database (accounts, categories, payees, tags, transfers); the database of Debit&Credit is only read, never changed
- File attachments (planned)
- Mathematical expressions in amount field, e.g. `12.5 + 8 * 2` (planned)

### Reports (planned)
- Spending overview by category, tag, and time period

### Data & Privacy
- Your data is a local SQLite file; the test data and the production data are kept apart (see [Data: test and production](#data-test-and-production))
- Optional data encryption (planned)
- Optional app authorization, password / biometrics (planned)
- CSV export and import (planned)

## Sync (planned)

| Scenario | Method |
|---|---|
| Apple ecosystem only | iCloud |
| Cross-platform | WebDAV or file in cloud storage of your choice |

## Platforms

| Platform | Status |
|---|---|
| macOS | In development |
| iOS | Planned |
| Android | In development |

## Install

The package is not signed by Apple, so macOS may refuse to open it the first time. Allow it in *System Settings | Privacy & Security | Open Anyway*, or remove the quarantine mark in Terminal: `xattr -d com.apple.quarantine Where-is-My-Money-X.Y.Z-macos-arm64.pkg`.

## Data: test and production

The app keeps its data (the database and the UI preferences) in a folder of its own. There are two environments with separate folders, so working on the app cannot damage real data.

| | Production | Development (test data) |
|---|---|---|
| Which app | the built app (the app bundle in "Applications") | every other run: Rider, `dotnet run`, the terminal |
| Data folder (macOS) | `~/Library/Application Support/WhereIsMyMoney` | `~/Library/Application Support/WhereIsMyMoney.Dev` |
| Files in the folder | `data.db` (the database), `ui-prefs.json` (the UI preferences) | the same |
| Title of the window | Where is My Money | Where is My Money (DEV) |
| About window | name, version, author | also a line "Test data: *the folder*" |

The environment is decided when the app is built: only a build for a macOS runtime (`dotnet publish -r osx-arm64`, which also builds the app bundle) is Production. Every other build is Development, so a run from the development tools can never use the production data.

### `WHEREISMYMONEY_DATA_DIR`

This environment variable makes the app use the given folder instead of the folder of its environment, in either environment. The folder is created when it does not exist. It is read at startup and applies only to the process that is started with it. Use it to

- look at the production app without creating real data,
- run the app on a copy of your data,
- check a new build (for example a fresh app bundle) without touching your data.

```bash
# the production app on a throw-away folder
WHEREISMYMONEY_DATA_DIR=/tmp/wimm-try "src/WhereIsMyMoney.Desktop/bin/Release/net10.0/osx-arm64/Where is My Money.app/Contents/MacOS/WhereIsMyMoney.Desktop"

# the development app on a copy of the data
WHEREISMYMONEY_DATA_DIR=/tmp/wimm-copy dotnet run --project src/WhereIsMyMoney.Desktop
```

In Rider set it in *Run | Edit Configurations | Environment variables*. Do not set it for the whole system: the app in "Applications" would use that folder too. A double click in the Finder cannot set it.

### Copies of the data

The app does not make backups. To copy or back up the data, close the app and copy the whole data folder (all its files, including `data.db-wal` and `data.db-shm` when they are there).

## Versioning

The version of the app follows [Semantic Versioning](https://semver.org): `MAJOR.MINOR.PATCH`. It is not written in any file: it comes from the git tags, computed at build time by [MinVer](https://github.com/adamralph/minver) from the tags of the local repository (no network is used).

| Build | Version | Example |
|---|---|---|
| A release: a build on the tag `vX.Y.Z` | exactly the version of the tag | `1.1.0` |
| Any other build: a commit after a tag, Rider, `dotnet run` | a pre-release of the next patch, with the number of commits since the tag | `1.1.1-dev.0.5` |
| A pre-release: a build on the tag `vX.Y.Z-rc.N` | the version of the tag | `1.2.0-rc.1` |

The About window shows the version of the build. The macOS app bundle gets only the numeric part (`1.2.0`) in its `Info.plist`, because Apple accepts numbers only.

### What changes which number

The title of a pull request decides when it is merged into `master`:

| Title | Release |
|---|---|
| `feat!:` (or `BREAKING` in the title) | **MAJOR**: a breaking change, for example of the data (a change that cannot be migrated automatically). The description needs a `## Breaking changes` section |
| `feat:` | **MINOR**: a new feature, also one that comes with a database migration |
| `fix:`, `perf:` | **PATCH**: a fix or a faster app |
| anything else (`chore:`, `docs:`, `test:`, `refactor:`, `ci:`, `build:`, `style:`, or no prefix) | no release |

A merged pull request that makes a release gets its tag by itself, and a GitHub release with the installer package and its checksum (GitHub Actions, `.github/workflows/release.yml`). The notes of the release are the `## Summary` section of the description of the pull request (its title when there is none) and, for a breaking change, its `## Breaking changes` section, so the summary is written for the people who use the app: short, and only what changed. A release that was missed can be made by hand: *Actions | Release | Run workflow*.

## Building the Android app

The Android app has a solution of its own, `WhereIsMyMoney.Android.slnx`; the main solution, `WhereIsMyMoney.slnx`, does not include it, so the rest of the repository builds without any Android tooling. To build the app you need, besides the .NET 10 SDK:

- the Android workload of .NET: `dotnet workload install android`;
- the Android SDK (platform 36 and its build tools) and a JDK 17 or newer. The build finds them from `ANDROID_HOME` and `JAVA_HOME`, or you give their folders: `-p:AndroidSdkDirectory=<folder> -p:JavaSdkDirectory=<folder>`.

From the root of the repository:

```bash
dotnet build WhereIsMyMoney.Android.slnx -c Debug
```

A Debug build is a separate app from a Release build (its name says "dev", its package id ends with `.dev`, and it has its own data), so you can try a build next to the real app. The libraries are embedded in the Debug package, so it can be installed with a plain `adb install -r <the .apk>` and starts without the development tools.

## Checks

Every pull request into `master` is built and tested by GitHub Actions (`.github/workflows/ci.yml`): the build must have no warning, and all the tests must pass: the test projects in `tests/` and the tests of the scripts of the release (`tests/release-scripts/run-tests.sh`). A separate job builds the Android app (Debug), which the main build leaves out. The check only reads the repository: it has no write permission and no secret.

## Contributing

How to build the application and to propose a change is in [CONTRIBUTING.md](CONTRIBUTING.md). How to report a vulnerability, and which versions get fixes, is in [SECURITY.md](SECURITY.md).

## About the history

The first versions of the application were developed in a private repository, together with its tracker. The references `#N` in the messages of the older commits belong to that tracker, which is not public.

## Tech Stack

- .NET 10
- Avalonia UI
- CommunityToolkit.Mvvm
- SQLite, with Entity Framework Core
- LiveCharts2 (charts in the reports, planned)
- xUnit (tests)

### Chart library

The charts in the reports will be drawn with LiveCharts2 (MIT). It was chosen over ScottPlot and OxyPlot because it binds to collections in the view models, which fits MVVM, and it runs on Avalonia 12 (checked on 12.2.1). The comparison of the three libraries is in issue #90.

## License

Where Is My Money is licensed under the [MIT License with the Commons Clause condition](LICENSE). You may use it, change it and share it, but the software may not be sold: the licence does not give the right to offer it, or a product whose value comes from it, for a fee (hosting and paid support included). The source is available, but this is not open source in the sense of the Open Source Initiative.

The libraries and the font that the application uses keep their own licences: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Features to come later

Budgets, scheduled transactions, Android app, synchronisation.