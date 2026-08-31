# Where Is My Money

A personal finance tracking app for desktop (macOS), iOS, and Android.
Built for individuals who want full control over their financial data — no mandatory accounts, no cloud services, no bank connections.

## Philosophy

- **Privacy first.** Your data stays with you. Sync via iCloud, WebDAV, or any file-based cloud storage of your choice.
- **No vendor lock-in.** No required accounts, no subscriptions, no external servers.
- **Open source.** Free to use, inspect, and contribute to.

## Features

### Accounts
- Multiple accounts
- Per-account currency selection

### Transactions
- Expense categories
- Multiple tags per transaction
- Comments
- File attachments
- Mathematical expressions in amount field (e.g. `12.5 + 8 * 2`)

### Reports
- Spending overview by category, tag, and time period

### Data & Privacy
- Optional data encryption
- Optional app authorization (password / biometrics)
- CSV export and import
- Import from Debit & Credit (planned)

## Sync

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

## Tech Stack

- .NET 10
- Avalonia UI
- ReactiveUI
- SQLite

## Features to come later

Budgets, scheduled transactions, bank integrations, and location tracking.