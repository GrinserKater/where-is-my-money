using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>
/// Works out what an import from Debit&amp;Credit would do, from what the reader has read, what exists in WIMM and what the user
/// has chosen. Pure: it stores nothing and changes nothing it is given. A transaction that cannot be imported creates nothing
/// (no category, payee or tag); everything that is left out or wrong is reported, not only the first problem.
/// </summary>
public static class DebitAndCreditImportPlanner
{
    /// <summary>The category that Debit&amp;Credit gives to the corrections of the balance (a main category); WIMM has a type for them.</summary>
    private static readonly string[] BalancingCategories = ["Balancing transaction"];

    /// <summary>
    /// What the account is to become by default: the account that was imported from it before (found by its id, whatever its name
    /// is now), else an account of the same currency and the same name (ignoring the case and the spaces around), else a new one.
    /// </summary>
    public static AccountChoice DefaultChoice(DebitAndCreditAccount source, IReadOnlyList<Account> existing)
    {
        var imported = existing.FirstOrDefault(a => a.ExternalSource == ExternalSources.DebitAndCredit && a.ExternalId == source.Id);
        if (imported is not null)
            return AccountChoice.AssignTo(imported.Id);

        var name = source.Name.Trim();
        var same = existing.FirstOrDefault(a =>
            !a.IsArchived && SameName(a.Currency.Code, source.CurrencyCode) && SameName(a.Name.Trim(), name));
        return same is null ? AccountChoice.CreateNew : AccountChoice.AssignTo(same.Id);
    }

    public static DebitAndCreditImportPlan Plan(
        DebitAndCreditData data, DebitAndCreditImportContext context, DebitAndCreditImportRequest request) =>
        new Run(data, context, request).Execute();

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The account that a source account is imported into; <see cref="Problem"/> says why it cannot be.</summary>
    private sealed record Target(Account? Account, string? Problem);

    private sealed class Run
    {
        private readonly DebitAndCreditData                         _data;
        private readonly DebitAndCreditImportContext                _context;
        private readonly DebitAndCreditImportRequest                _request;
        private readonly Dictionary<string, DebitAndCreditAccount>  _accounts = [];
        private readonly Dictionary<string, DebitAndCreditTransaction> _transactions = [];
        private readonly Dictionary<string, Target>                 _targets = [];
        private readonly HashSet<string>                            _processed = [];
        private readonly ImportRegistry                             _registry;

        private readonly List<Account>     _newAccounts = [];
        private readonly List<Transaction> _planned     = [];
        private readonly List<DebitAndCreditIssue> _omitted = [];
        private readonly List<DebitAndCreditIssue> _errors  = [];
        private int _alreadyImported;
        private int _omittedTransfers;

        public Run(DebitAndCreditData data, DebitAndCreditImportContext context, DebitAndCreditImportRequest request)
        {
            _data     = data;
            _context  = context;
            _request  = request;
            _registry = new ImportRegistry(context.Categories, context.Counterparties, context.Tags);
            foreach (var account in data.Accounts) _accounts.TryAdd(account.Id, account);
            foreach (var transaction in data.Transactions) _transactions.TryAdd(transaction.Id, transaction);
        }

        private TimeZoneInfo Zone => _request.TimeZone;

        private bool IsSelected(string accountId) => _accounts.ContainsKey(accountId) && _request.Accounts.ContainsKey(accountId);

        public DebitAndCreditImportPlan Execute()
        {
            ResolveTargets();
            foreach (var transaction in _data.Transactions)
                PlanTransaction(transaction);
            foreach (var row in _data.SkippedRows)
                _errors.Add(new DebitAndCreditIssue(null, null, null, row));

            var dates = _data.Transactions.Select(t => LocalDay(t.Date)).ToList();
            return new DebitAndCreditImportPlan
            {
                Accounts             = _data.Accounts.Select(PlanAccount).ToList(),
                NewAccounts          = _newAccounts,
                Transactions         = _planned,
                NewCategories        = _registry.NewCategories,
                NewCategoryPaths     = _registry.NewCategoryPaths,
                NewCounterparties    = _registry.NewCounterparties,
                NewTags              = _registry.NewTags,
                AlreadyImportedCount = _alreadyImported,
                OmittedTransferCount = _omittedTransfers,
                Omitted              = _omitted,
                Errors               = _errors,
                FirstDate            = dates.Count > 0 ? dates.Min() : null,
                LastDate             = dates.Count > 0 ? dates.Max() : null,
            };
        }

        // ── The accounts ─────────────────────────────────────────────────────────────

        private void ResolveTargets()
        {
            var nextSortOrder = _context.Accounts.Count == 0 ? 0 : _context.Accounts.Max(a => a.SortOrder) + 1;

            foreach (var source in _data.Accounts)
            {
                if (!IsSelected(source.Id)) continue;

                var choice = _request.Accounts[source.Id];
                Target target;
                if (choice.IsNew)
                {
                    target = NewAccount(source, nextSortOrder);
                    if (target.Account is not null) nextSortOrder++;
                }
                else
                {
                    target = ExistingAccount(source, choice.ExistingAccountId!.Value);
                }

                _targets[source.Id] = target;
                if (target.Problem is not null)
                    _omitted.Add(new DebitAndCreditIssue(source.Name, null, null, target.Problem));
            }
        }

        private Target NewAccount(DebitAndCreditAccount source, int sortOrder)
        {
            var name = TextLimit.Cut(source.Name.Trim(), Account.MaxNameLength);
            if (name.Length == 0)
                return new Target(null, "The account has no name.");

            var currency = _context.Currencies.FirstOrDefault(c => SameName(c.Code, source.CurrencyCode));
            if (currency is null)
                return new Target(null, $"The currency {source.CurrencyCode} is not in the list of currencies of the application.");

            var account = new Account
            {
                Id             = Guid.CreateVersion7(),
                Name           = name,
                Currency       = currency,
                IsHidden       = source.IsHidden,
                InitialBalance = 0m,
                SortOrder      = sortOrder,
                ExternalSource = ExternalSources.DebitAndCredit,
                ExternalId     = source.Id,
            };
            _newAccounts.Add(account);
            return new Target(account, null);
        }

        private Target ExistingAccount(DebitAndCreditAccount source, Guid id)
        {
            var account = _context.Accounts.FirstOrDefault(a => a.Id == id);
            if (account is null)
                return new Target(null, "The account was not found.");
            if (account.IsArchived)
                return new Target(null, "The account is archived: transactions cannot be imported into it.");
            if (!SameName(account.Currency.Code, source.CurrencyCode))
                return new Target(null, $"The currency of the account ({account.Currency.Code}) is not the currency of the original ({source.CurrencyCode}).");
            return new Target(account, null);
        }

        private DebitAndCreditAccountPlan PlanAccount(DebitAndCreditAccount source)
        {
            var selected = IsSelected(source.Id);
            var own      = _data.Transactions.Where(t => t.AccountId == source.Id && InRange(EffectiveDay(t))).ToList();

            return new DebitAndCreditAccountPlan
            {
                Source               = Info(source),
                IsSelected           = selected,
                Choice               = selected ? _request.Accounts[source.Id] : null,
                Problem              = _targets.GetValueOrDefault(source.Id)?.Problem,
                TransactionCount     = own.Count,
                AlreadyImportedCount = own.Count(IsAlreadyImported),
                UnselectedTransfers  = selected ? UnselectedTransfersOf(own) : [],
            };
        }

        /// <summary>The transfers of the account that are not in WIMM yet and go to or come from an account that is not selected, by that account.</summary>
        private List<TransferNote> UnselectedTransfersOf(List<DebitAndCreditTransaction> own)
        {
            var counts = new Dictionary<string, int>();
            foreach (var leg in own.Where(t => !IsAlreadyImported(t)))
            {
                if (Partner(leg) is not { } partner || IsSelected(partner.AccountId))
                    continue;
                counts[partner.AccountId] = counts.GetValueOrDefault(partner.AccountId) + 1;
            }
            return _data.Accounts.Where(a => counts.ContainsKey(a.Id)).Select(a => new TransferNote(Info(a), counts[a.Id])).ToList();
        }

        private static DebitAndCreditAccountInfo Info(DebitAndCreditAccount account) =>
            new(account.Id, account.Name, account.CurrencyCode, account.IsHidden);

        // ── Dates and the range ──────────────────────────────────────────────────────

        private DateOnly LocalDay(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, Zone).DateTime);

        /// <summary>The moment in the local time zone, without seconds.</summary>
        private DateTimeOffset Local(DateTimeOffset moment)
        {
            var local = TimeZoneInfo.ConvertTime(moment, Zone);
            return TransactionTime.Compose(local.Date, local.Hour, local.Minute, Zone);
        }

        private bool InRange(DateOnly day) =>
            (_request.From is not { } from || day >= from) && (_request.To is not { } to || day <= to);

        /// <summary>The day that decides about the range: the day of the transaction, for a transfer that of its debit leg (the credit leg follows it).</summary>
        private DateOnly EffectiveDay(DebitAndCreditTransaction transaction)
        {
            if (transaction.Type == DebitAndCreditTransactionType.Transfer && Partner(transaction) is { } partner)
            {
                // The same answer for both legs: the leg that leaves its account; when the signs are not opposite (an error
                // that is reported), the earlier of the two.
                var debit = transaction.Amount < 0 && partner.Amount >= 0 ? transaction
                    : partner.Amount < 0 && transaction.Amount >= 0 ? partner
                    : transaction.Date <= partner.Date ? transaction : partner;
                return LocalDay(debit.Date);
            }
            return LocalDay(transaction.Date);
        }

        // ── The transactions ─────────────────────────────────────────────────────────

        /// <summary>The other leg of a transfer, when it is in the data and points back to this one.</summary>
        private DebitAndCreditTransaction? Partner(DebitAndCreditTransaction leg) =>
            leg.Type == DebitAndCreditTransactionType.Transfer
            && leg.LinkedTransactionId is { } id
            && _transactions.TryGetValue(id, out var partner)
            && partner.Type == DebitAndCreditTransactionType.Transfer
            && partner.LinkedTransactionId == leg.Id
                ? partner
                : null;

        private bool IsAlreadyImported(DebitAndCreditTransaction transaction) =>
            _context.ImportedTransactionIds.Contains(transaction.Id)
            || (Partner(transaction) is { } partner && _context.ImportedTransactionIds.Contains(partner.Id));

        private void PlanTransaction(DebitAndCreditTransaction transaction)
        {
            if (!IsSelected(transaction.AccountId) || _targets[transaction.AccountId] is not { Account: not null } target)
                return;
            if (!InRange(EffectiveDay(transaction)))
                return;
            if (IsAlreadyImported(transaction))
            {
                _alreadyImported++;
                return;
            }

            switch (transaction.Type)
            {
                case DebitAndCreditTransactionType.Unknown:
                    Error(transaction, "The type of the transaction is not known.");
                    break;
                case DebitAndCreditTransactionType.Transfer:
                    PlanTransfer(transaction);
                    break;
                default:
                    PlanSingle(transaction, target.Account);
                    break;
            }
        }

        private DebitAndCreditIssue Issue(DebitAndCreditTransaction transaction, string reason) =>
            new(_accounts[transaction.AccountId].Name, Local(transaction.Date), transaction.Amount, reason);

        private void Omit(DebitAndCreditTransaction transaction, string reason) => _omitted.Add(Issue(transaction, reason));

        private void Error(DebitAndCreditTransaction transaction, string reason) => _errors.Add(Issue(transaction, reason));

        // ── An expense, an income, a correction of the balance ───────────────────────

        private void PlanSingle(DebitAndCreditTransaction transaction, Account account)
        {
            if (transaction.Amount == 0)
            {
                Omit(transaction, "The amount is 0.");
                return;
            }

            var names      = CleanPath(transaction.CategoryPath);
            var adjustment = names.Count > 0 && BalancingCategories.Any(n => SameName(n, names[0]));
            var isDebit    = transaction.Amount < 0;
            var scope      = _registry.BeginScope();

            Guid? categoryId = null, counterpartyId = null, tagId = null;
            var failures = new List<string>();
            if (!adjustment)
            {
                if (names.Count > 2) names = [names[0], names[^1]];   // the root and the deepest: WIMM has two levels
                if (names.Count > 0)
                    categoryId = Take(scope.ResolveCategory(names, string.Join(" > ", names)), failures);

                if (Text(transaction.Payee, Counterparty.MaxNameLength) is { } payee)
                    counterpartyId = Take(scope.ResolveCounterparty(payee, isDebit ? CounterpartyKind.Payee : CounterpartyKind.Payer), failures);

                if (Text(transaction.Tag, Tag.MaxNameLength) is { } tag)
                    tagId = Take(scope.ResolveTag(tag), failures);
            }

            if (failures.Count > 0)
            {
                foreach (var failure in failures) Error(transaction, failure);
                return;
            }
            scope.Commit();

            var amount = Math.Abs(transaction.Amount);
            _planned.Add(new Transaction
            {
                Id                  = Guid.CreateVersion7(),
                AccountId           = account.Id,
                Type                = adjustment ? TransactionType.BalanceAdjustment : isDebit ? TransactionType.Expense : TransactionType.Income,
                Amount              = amount,
                ConvertedAmount     = amount,
                Currency            = account.Currency,
                AccountCurrencyCode = account.Currency.Code,
                ExchangeRate        = 1m,
                Description         = Text(transaction.Description, Transaction.MaxDescriptionLength),
                Note                = Text(transaction.Notes, Transaction.MaxNoteLength),
                CategoryId          = categoryId,
                CounterpartyId      = counterpartyId,
                TagIds              = tagId is { } id ? [id] : [],
                IsDebit             = isDebit,
                TransactionDate     = Local(transaction.Date),
                IsImported          = true,
                ExternalSource      = ExternalSources.DebitAndCredit,
                ExternalId          = transaction.Id,
            });
        }

        /// <summary>The id of a resolution; null, and the reason added to <paramref name="failures"/>, when it is an error.</summary>
        private static Guid? Take(Resolution resolution, List<string> failures)
        {
            if (resolution.Error is { } error) failures.Add(error);
            return resolution.Id;
        }

        /// <summary>The names of the path without the empty ones, trimmed and cut to the limit.</summary>
        private static List<string> CleanPath(IReadOnlyList<string> path) =>
            path.Select(p => p.Trim()).Where(p => p.Length > 0).Select(p => TextLimit.Cut(p, Category.MaxNameLength)).ToList();

        /// <summary>A text without the spaces around it and cut to the limit; null when nothing is left.</summary>
        private static string? Text(string? value, int max)
        {
            var text = value?.Trim();
            return string.IsNullOrEmpty(text) ? null : TextLimit.Cut(text, max);
        }

        // ── A transfer ───────────────────────────────────────────────────────────────

        private void PlanTransfer(DebitAndCreditTransaction leg)
        {
            if (_processed.Contains(leg.Id)) return;

            var partner = Partner(leg);
            if (partner is null)
            {
                Omit(leg, "The other leg of the transfer is missing.");
                return;
            }

            // The two legs are decided about together, once.
            _processed.Add(partner.Id);   // this leg is being planned now; the partner is skipped when its turn comes

            if (!IsSelected(partner.AccountId))
            {
                _omittedTransfers++;
                Omit(leg, "The other account was not selected.");
                return;
            }
            if (_targets[partner.AccountId].Account is null)
            {
                Omit(leg, "The other account cannot be imported.");
                return;
            }
            if (leg.Amount == 0 && partner.Amount == 0)
            {
                Omit(leg, "The amount is 0.");
                return;
            }

            if (leg.Amount * partner.Amount >= 0)
            {
                Error(leg, "The two legs of the transfer must have opposite signs.");
                return;
            }
            var debit  = leg.Amount < 0 ? leg : partner;
            var credit = leg.Amount < 0 ? partner : leg;
            if (debit.AccountId == credit.AccountId)
            {
                Error(leg, "Both legs of the transfer are in one account.");
                return;
            }

            var debitAmount  = Math.Abs(debit.Amount);
            var creditAmount = Math.Abs(credit.Amount);
            var rate         = 1m;
            if (SameName(_accounts[debit.AccountId].CurrencyCode, _accounts[credit.AccountId].CurrencyCode))
            {
                if (debitAmount != creditAmount)
                {
                    Error(leg, "The amounts of the two legs of a transfer between accounts of one currency differ.");
                    return;
                }
            }
            else
            {
                rate = Math.Round(creditAmount / debitAmount, 4, MidpointRounding.AwayFromZero);
                if (rate <= 0)
                {
                    Error(leg, "The exchange rate of the transfer cannot be worked out from its two amounts.");
                    return;
                }
            }

            var debitId  = Guid.CreateVersion7();
            var creditId = Guid.CreateVersion7();
            var description = Text(debit.Description, Transaction.MaxDescriptionLength) ?? Text(credit.Description, Transaction.MaxDescriptionLength);
            var note        = Text(debit.Notes, Transaction.MaxNoteLength) ?? Text(credit.Notes, Transaction.MaxNoteLength);

            Transaction Leg(DebitAndCreditTransaction source, Guid id, Guid linkedId, decimal amount, bool isDebit)
            {
                var account = _targets[source.AccountId].Account!;
                return new Transaction
                {
                    Id                  = id,
                    AccountId           = account.Id,
                    Type                = TransactionType.Transfer,
                    Amount              = amount,
                    ConvertedAmount     = amount,
                    Currency            = account.Currency,
                    AccountCurrencyCode = account.Currency.Code,
                    ExchangeRate        = rate,
                    Description         = description,
                    Note                = note,
                    LinkedTransactionId = linkedId,
                    IsDebit             = isDebit,
                    TransactionDate     = Local(source.Date),
                    IsImported          = true,
                    ExternalSource      = ExternalSources.DebitAndCredit,
                    ExternalId          = source.Id,
                };
            }

            _planned.Add(Leg(debit, debitId, creditId, debitAmount, isDebit: true));
            _planned.Add(Leg(credit, creditId, debitId, creditAmount, isDebit: false));
        }
    }
}
