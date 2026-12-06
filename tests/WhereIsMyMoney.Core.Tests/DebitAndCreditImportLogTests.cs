using System.Globalization;
using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>The text of the log of an import: what it says, and in what form.</summary>
public class DebitAndCreditImportLogTests
{
    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");
    private static readonly DateTimeOffset Now   = new(2026, 12, 4, 10, 15, 30, TimeSpan.Zero);
    private static readonly DateTimeOffset Noon  = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    private static DebitAndCreditTransaction Tx(string id, string account, decimal amount, DateTimeOffset? date = null) =>
        new(id, account, DebitAndCreditTransactionType.Expense, amount, date ?? Noon, [], null, null, null, null, null, false);

    private static (DebitAndCreditSource Source, DebitAndCreditImportRequest Request, DebitAndCreditImportPlan Plan) Build(
        IEnumerable<DebitAndCreditTransaction> transactions, IEnumerable<string>? skipped = null,
        DateOnly? from = null, DateOnly? to = null, params string[] selected)
    {
        var data = new DebitAndCreditData(
            [new("a", "Main", "CHF", false), new("b", "Odd", "XYZ", false), new("c", "Third", "EUR", true)],
            transactions.ToList(), (skipped ?? []).ToList());
        var context = new DebitAndCreditImportContext { Currencies = [new Currency { Code = "CHF" }, new Currency { Code = "EUR" }] };
        var request = new DebitAndCreditImportRequest
        {
            Accounts = selected.ToDictionary(id => id, _ => AccountChoice.CreateNew), From = from, To = to, TimeZone = Zurich,
        };
        var source = new DebitAndCreditSource("/data/db.sqlite", data, context, new Dictionary<string, AccountChoice>());
        return (source, request, DebitAndCreditImportPlanner.Plan(data, context, request));
    }

    private static string Format((DebitAndCreditSource Source, DebitAndCreditImportRequest Request, DebitAndCreditImportPlan Plan) built) =>
        DebitAndCreditImportLog.Format(built.Source, built.Request, built.Plan, DebitAndCreditImportSummary.FromPlan(built.Plan), Now);

    private static List<string> Lines(string text) => text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

    [Fact]
    public void TheHeader_SaysWhenFromWhereWhichAccountsAndWhatCameOut()
    {
        var built = Build([Tx("t1", "a", 0m), Tx("t2", "a", -5m)], selected: ["a", "c"]);

        var lines = Lines(Format(built));

        Assert.Equal("Import from Debit&Credit", lines[0]);
        Assert.Equal("Time: 2026-12-04 10:15:30", lines[1]);
        Assert.Equal("Source: /data/db.sqlite", lines[2]);
        Assert.Equal("Range: all dates", lines[3]);
        Assert.Equal("Accounts: Main (CHF), Third (EUR)", lines[4]);
        Assert.Equal("Imported: 1", lines[5]);
        Assert.Equal("Already imported: 0", lines[6]);
        Assert.Equal("Left out: 1 (transfers: 0)", lines[7]);
        Assert.Equal("Errors: 0", lines[8]);
        Assert.Equal("Created: 2 accounts, 0 categories, 0 payees and payers, 0 tags", lines[9]);
        Assert.Equal("", lines[10]);
        Assert.Equal("Left out (1):", lines[11]);
        Assert.Equal("Main | 2026-03-14 13:00 | 0.00 | The amount is 0.", lines[12]);
    }

    [Theory]
    [InlineData("2026-01-01", "2026-02-01", "Range: 2026-01-01 to 2026-02-01")]
    [InlineData("2026-01-01", null, "Range: from 2026-01-01")]
    [InlineData(null, "2026-02-01", "Range: to 2026-02-01")]
    [InlineData(null, null, "Range: all dates")]
    public void TheRange_IsWrittenInWords(string? from, string? to, string expected)
    {
        var built = Build([], from: from is null ? null : DateOnly.Parse(from), to: to is null ? null : DateOnly.Parse(to), selected: ["a"]);

        Assert.Equal(expected, Lines(Format(built))[3]);
    }

    [Fact]
    public void WhatIsLeftOut_IsListedByAccountDateAmountAndReason()
    {
        var built = Build([Tx("t", "a", 0m, new DateTimeOffset(2026, 3, 14, 23, 30, 0, TimeSpan.Zero))], selected: ["a"]);

        var text = Format(built);

        Assert.Contains("Left out (1):", Lines(text));
        Assert.Contains("Main | 2026-03-15 00:30 | 0.00 | The amount is 0.", Lines(text));
        Assert.DoesNotContain("Errors (", text);
    }

    [Fact]
    public void WhatIsWrong_IsListedUnderErrors_AndARowThatCouldNotBeReadHasOnlyItsReason()
    {
        var built = Build([], skipped: ["Transaction #4: no date"], selected: ["a"]);

        var text = Format(built);

        Assert.Contains("Errors (1):", Lines(text));
        Assert.Contains("- | - | - | Transaction #4: no date", Lines(text));
        Assert.DoesNotContain("Left out (", text);
    }

    [Fact]
    public void AnAccountThatCannotBeImported_SaysHowManyTransactionsOfTheRangeItHas()
    {
        var built = Build([Tx("t1", "b", -1m), Tx("t2", "b", -2m), Tx("t3", "b", -3m)], selected: ["b"]);

        var lines = Lines(Format(built));

        Assert.Contains(lines, l => l.StartsWith("Odd | - | - | The currency XYZ is not in the list of currencies of the application.")
                                    && l.EndsWith("(3 transactions in the range)"));
    }

    [Fact]
    public void TwoAccountsWithTheSameProblem_EachSayHowManyTransactionsItHas()
    {
        var data = new DebitAndCreditData(
            [new("a", "First", "XYZ", false), new("b", "Second", "XYZ", false)],
            [Tx("t1", "a", -1m), Tx("t2", "b", -1m), Tx("t3", "b", -2m)], []);
        var context = new DebitAndCreditImportContext { Currencies = [new Currency { Code = "CHF" }] };
        var request = new DebitAndCreditImportRequest
        {
            Accounts = new Dictionary<string, AccountChoice> { ["a"] = AccountChoice.CreateNew, ["b"] = AccountChoice.CreateNew },
            TimeZone = Zurich,
        };
        var plan   = DebitAndCreditImportPlanner.Plan(data, context, request);
        var source = new DebitAndCreditSource("/data/db.sqlite", data, context, new Dictionary<string, AccountChoice>());

        var lines = Lines(DebitAndCreditImportLog.Format(source, request, plan, DebitAndCreditImportSummary.FromPlan(plan), Now));

        Assert.Contains(lines, l => l.StartsWith("First | ") && l.EndsWith("(1 transactions in the range)"));
        Assert.Contains(lines, l => l.StartsWith("Second | ") && l.EndsWith("(2 transactions in the range)"));
    }

    [Fact]
    public void TheCreatedObjects_AreCountedEachByItsOwnNumber()
    {
        var transactions = new[]
        {
            new DebitAndCreditTransaction("t1", "a", DebitAndCreditTransactionType.Expense, -1m, Noon, ["Cars", "Fuel"], "Shop", null, null, "one", null, false),
            new DebitAndCreditTransaction("t2", "a", DebitAndCreditTransactionType.Expense, -2m, Noon, ["Cars", "Fuel"], "Shop", null, null, "two", null, false),
        };

        var lines = Lines(Format(Build(transactions, selected: ["a"])));

        Assert.Equal("Created: 1 accounts, 2 categories, 1 payees and payers, 2 tags", lines[9]);
    }

    [Fact]
    public void TheDatesOfTheRange_AreWrittenTheSameInEveryCalendar()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");   // the Buddhist calendar: the year 2026 is 2569 there
            var built = Build([], from: new DateOnly(2026, 1, 1), to: new DateOnly(2026, 2, 1), selected: ["a"]);

            Assert.Equal("Range: 2026-01-01 to 2026-02-01", Lines(Format(built))[3]);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void WithoutIssues_ThereAreNoSections()
    {
        var text = Format(Build([Tx("t", "a", -5m)], selected: ["a"]));

        Assert.DoesNotContain("Left out (", text);
        Assert.DoesNotContain("Errors (", text);
    }

    [Fact]
    public void TheNumbers_AreWrittenTheSameInEveryCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fi-FI");   // a comma for the decimals, a dot between the hours and the minutes
            var built = Build([Tx("t", "a", 0m)], selected: ["a"]);

            var text = Format(built);

            Assert.Contains("Main | 2026-03-14 13:00 | 0.00 | ", text);
            Assert.Contains("Time: 2026-12-04 10:15:30", text);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void AnAmountWithASign_KeepsItsSign()
    {
        var built = Build([Tx("t", "b", -12.5m)], selected: ["a"]);   // not selected: nothing listed...
        var built2 = Build([new DebitAndCreditTransaction("t", "a", DebitAndCreditTransactionType.Unknown, -12.5m, Noon, [], null, null, null, null, null, false)], selected: ["a"]);

        Assert.Contains("Main | 2026-03-14 13:00 | -12.50 | The type of the transaction is not known.", Lines(Format(built2)));
        Assert.DoesNotContain("-12.50", Format(built));
    }
}
