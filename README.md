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
| Android | Planned |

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

- **MAJOR**: a breaking change, for example of the data (a change that cannot be migrated automatically).
- **MINOR**: a new feature, also one that comes with a database migration.
- **PATCH**: fixes and everything else (documentation, refactoring, tests).

The level of a release is decided by the prefixes of the titles of the pull requests merged since the last tag: `feat!:` (or `BREAKING` in the title) means MAJOR, `feat:` means MINOR, and everything else (`fix:`, `docs:`, `chore:`, `refactor:`, `test:`, or no prefix) means PATCH. The highest level wins.

## Tech Stack

- .NET 10
- Avalonia UI
- CommunityToolkit.Mvvm
- SQLite, with Entity Framework Core
- xUnit (tests)

## Features to come later

Budgets, scheduled transactions, bank integrations, and location tracking.