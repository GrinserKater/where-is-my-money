using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>A clock that stands still, in a time zone of the test's choice.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset utcNow, TimeZoneInfo zone) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;

    public override TimeZoneInfo LocalTimeZone => zone;
}

/// <summary>
/// The period of the reports (#86): the days are whole days of the local time zone, both ends included, "today" is the day of the local
/// clock, and every report (drain and gain, by category and by counterparty) counts only the transactions of the period.
/// </summary>
public class ReportAgentPeriodTests : IDisposable
{
    private static readonly TimeSpan Plus1 = TimeSpan.FromHours(1);

    private static readonly TimeZoneInfo ZonePlus1 = TimeZoneInfo.CreateCustomTimeZone("plus1", Plus1, "plus1", "plus1");

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    private readonly Guid _eur   = Guid.CreateVersion7();
    private readonly Guid _food  = Guid.CreateVersion7();
    private readonly Guid _lidl  = Guid.CreateVersion7();

    public ReportAgentPeriodTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity      { Id = _eur, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new CategoryEntity     { Id = _food, Name = "Food" },
            new CounterpartyEntity { Id = _lidl, Name = "Lidl", Kind = "Payee" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    /// <summary>An expense and an income of the same amount at the same moment, so that every report has something to count.</summary>
    private void Add(DateTimeOffset at, decimal amount)
    {
        foreach (var type in new[] { "Expense", "Income" })
        {
            _context.Add(new TransactionEntity
            {
                Id                   = Guid.CreateVersion7(),
                AccountId            = _eur,
                Type                 = type,
                Amount               = amount,
                ConvertedAmount      = amount,
                CurrencyCode         = "EUR",
                AccountCurrencyCode  = "EUR",
                ExchangeRate         = 1m,
                CategoryId           = _food,
                CounterpartyId       = _lidl,
                TransactionDate      = at,
                TransactionDateTicks = at.UtcTicks,
                IsDebit              = type != "Income",
                CreatedAt            = at,
                UpdatedAt            = at,
            });
        }
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    /// <summary>A moment of the local clock of UTC+1.</summary>
    private static DateTimeOffset Local(int year, int month, int day, int hour = 0, int minute = 0, int second = 0) =>
        new(year, month, day, hour, minute, second, Plus1);

    private ReportAgent AgentAt(DateTimeOffset now, TimeZoneInfo? zone = null) => new(
        new TransactionRepository(_context), new CategoryRepository(_context), new CounterpartyRepository(_context),
        new FixedTimeProvider(now, zone ?? ZonePlus1));

    /// <summary>Noon on 20 December 2026 in UTC+1.</summary>
    private ReportAgent Agent() => AgentAt(Local(2026, 12, 20, 12));

    private static async Task<decimal> TotalOf(Task<Result<IReadOnlyList<CurrencyFacet>>> report)
    {
        var result = await report;
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.SingleOrDefault(c => c.CurrencyCode == "EUR")?.Total ?? 0m;
    }

    private static Task<decimal> Drain(IReportAgent agent, ReportPeriod period) =>
        TotalOf(agent.FetchDrainByCategoryAsync(new ReportFilter(period), false));

    // ── the presets ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ThisMonth_CountsTheWholeMonth_FromItsFirstMomentToItsLast()
    {
        Add(Local(2026, 11, 30, 23, 59, 59), 1m);
        Add(Local(2026, 12, 1),              10m);
        Add(Local(2026, 12, 31, 23, 59, 59), 20m);
        Add(Local(2027, 1, 1),               100m);

        Assert.Equal(30m, await Drain(Agent(), ReportPeriod.ThisMonth));
    }

    [Fact]
    public async Task LastMonth_CountsTheWholePreviousMonth()
    {
        Add(Local(2026, 10, 31, 23, 59, 59), 1m);
        Add(Local(2026, 11, 1),              10m);
        Add(Local(2026, 11, 30, 23, 59, 59), 20m);
        Add(Local(2026, 12, 1),              100m);

        Assert.Equal(30m, await Drain(Agent(), ReportPeriod.LastMonth));
    }

    [Fact]
    public async Task Last3Months_IsTheCurrentMonthAndTheTwoBeforeIt_AllWhole()
    {
        Add(Local(2026, 9, 30, 23, 59, 59), 1m);
        Add(Local(2026, 10, 1),             10m);
        Add(Local(2026, 12, 31, 23, 59, 59), 20m);   // later in the month than now: the month counts whole
        Add(Local(2027, 1, 1),              100m);

        Assert.Equal(30m, await Drain(Agent(), ReportPeriod.Last3Months));
    }

    [Fact]
    public async Task ThisYear_CountsTheWholeYear()
    {
        Add(Local(2025, 12, 31, 23, 59, 59), 1m);
        Add(Local(2026, 1, 1),               10m);
        Add(Local(2026, 12, 31, 23, 59, 59), 20m);
        Add(Local(2027, 1, 1),               100m);

        Assert.Equal(30m, await Drain(Agent(), ReportPeriod.ThisYear));
    }

    [Fact]
    public async Task AllTime_CountsEverything_ThePastAndTheFuture()
    {
        Add(Local(1990, 5, 5), 1m);
        Add(Local(2026, 12, 20), 10m);
        Add(Local(2050, 5, 5), 100m);

        Assert.Equal(111m, await Drain(Agent(), ReportPeriod.AllTime));
    }

    // ── the custom range ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ACustomRange_CountsFromTheFirstMomentOfItsFirstDayToTheLastMomentOfItsLastDay()
    {
        Add(Local(2026, 3, 4, 23, 59, 59), 1m);
        Add(Local(2026, 3, 5),             10m);
        Add(Local(2026, 4, 6, 23, 59, 59), 20m);
        Add(Local(2026, 4, 7),             100m);

        var range = ReportPeriod.Custom(new DateOnly(2026, 3, 5), new DateOnly(2026, 4, 6));

        Assert.Equal(30m, await Drain(Agent(), range));
    }

    [Fact]
    public async Task ACustomRangeOfOneDay_CountsThatDay()
    {
        Add(Local(2026, 3, 4, 23, 59, 59), 1m);
        Add(Local(2026, 3, 5),             10m);
        Add(Local(2026, 3, 5, 23, 59, 59), 20m);
        Add(Local(2026, 3, 6),             100m);

        var day = new DateOnly(2026, 3, 5);

        Assert.Equal(30m, await Drain(Agent(), ReportPeriod.Custom(day, day)));
    }

    [Fact]
    public async Task ACustomRangeWithoutAnEnd_CountsEverythingFromItsStart_TheFutureToo()
    {
        Add(Local(2026, 3, 4, 23, 59, 59), 1m);
        Add(Local(2026, 3, 5),             10m);
        Add(Local(2050, 1, 1),             100m);

        Assert.Equal(110m, await Drain(Agent(), ReportPeriod.Custom(new DateOnly(2026, 3, 5), null)));
    }

    [Fact]
    public async Task ACustomRangeWithoutAStart_CountsEverythingUpToItsEnd()
    {
        Add(Local(1990, 1, 1),             1m);
        Add(Local(2026, 3, 5, 23, 59, 59), 10m);
        Add(Local(2026, 3, 6),             100m);

        Assert.Equal(11m, await Drain(Agent(), ReportPeriod.Custom(null, new DateOnly(2026, 3, 5))));
    }

    [Fact]
    public async Task ACustomRangeWithNeitherEnd_CountsEverything()
    {
        Add(Local(1990, 1, 1), 1m);
        Add(Local(2050, 1, 1), 100m);

        Assert.Equal(101m, await Drain(Agent(), ReportPeriod.Custom(null, null)));
    }

    [Fact]
    public async Task ACustomRangeThatStartsAfterItEnds_CountsNothing()
    {
        Add(Local(2026, 3, 5), 10m);

        var backwards = ReportPeriod.Custom(new DateOnly(2026, 4, 6), new DateOnly(2026, 3, 1));

        Assert.Equal(0m, await Drain(Agent(), backwards));
    }

    [Fact]
    public async Task ACustomRangeEndingOnTheLastDayThereIs_CountsEverythingFromItsStart()
    {
        Add(Local(2026, 3, 5), 10m);

        Assert.Equal(10m, await Drain(Agent(), ReportPeriod.Custom(new DateOnly(2026, 3, 5), DateOnly.MaxValue)));
    }

    [Fact]
    public async Task ACustomRangeStartingOnTheFirstDayThereIs_CountsEverythingUpToItsEnd()
    {
        Add(Local(2026, 3, 5), 10m);

        Assert.Equal(10m, await Drain(Agent(), ReportPeriod.Custom(DateOnly.MinValue, new DateOnly(2026, 3, 5))));
    }

    // ── the local days ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheDaysAreThoseOfTheLocalTimeZone_NotOfUtc()
    {
        // 00:30 on 1 December at UTC+1 is 23:30 of 30 November in UTC
        Add(Local(2026, 12, 1, 0, 30), 10m);
        // 00:30 on 1 January at UTC+1 is 23:30 of 31 December in UTC
        Add(Local(2027, 1, 1, 0, 30), 100m);

        Assert.Equal(10m, await Drain(Agent(), ReportPeriod.ThisMonth));
    }

    [Fact]
    public async Task Today_IsTheDayOfTheLocalClock_NotOfUtc()
    {
        // 23:30 on 31 December in UTC is 00:30 on 1 January at UTC+1: today is in January, so the period is November to January
        var now = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);
        Add(Local(2026, 10, 31, 23, 59, 59), 1m);
        Add(Local(2026, 11, 1),              10m);
        Add(Local(2027, 1, 31, 23, 59, 59),  20m);
        Add(Local(2027, 2, 1),               100m);

        Assert.Equal(30m, await Drain(AgentAt(now), ReportPeriod.Last3Months));
    }

    [Fact]
    public async Task ADayThatBeginsWithAGapOfTheClock_BeginsWhereTheClockJumps()
    {
        // in São Paulo the clocks went from 23:59 on 3 November 2018 straight to 01:00 on 4 November: the 4th has no midnight
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        var now  = new DateTimeOffset(2018, 11, 10, 12, 0, 0, TimeSpan.FromHours(-2));
        Add(new DateTimeOffset(2018, 11, 4, 2, 59, 59, TimeSpan.Zero), 1m);    // 23:59:59 on the 3rd
        Add(new DateTimeOffset(2018, 11, 4, 3, 0, 0,   TimeSpan.Zero), 10m);   // 01:00 on the 4th, the first moment of the day

        var from = ReportPeriod.Custom(new DateOnly(2018, 11, 4), null);

        Assert.Equal(10m, await Drain(AgentAt(now, zone), from));
    }

    [Fact]
    public async Task ADayThatBeginsWithAnHourThatComesTwice_BeginsWithItsFirstTime()
    {
        // in the Azores the clocks went back from 01:00 to 00:00 on 25 October 2026: the hour after midnight came twice
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Atlantic/Azores");
        var now  = new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);
        Add(new DateTimeOffset(2026, 10, 24, 23, 59, 59, TimeSpan.Zero), 1m);     // 23:59:59 on 24 October
        Add(new DateTimeOffset(2026, 10, 25, 0, 0, 0,    TimeSpan.Zero), 10m);    // 00:00 on 25 October, the first time
        Add(new DateTimeOffset(2026, 10, 25, 1, 30, 0,   TimeSpan.Zero), 20m);    // 00:30 on 25 October, the second time
        Add(new DateTimeOffset(2026, 10, 26, 0, 59, 59,  TimeSpan.Zero), 40m);    // 23:59:59 on 25 October
        Add(new DateTimeOffset(2026, 10, 26, 1, 0, 0,    TimeSpan.Zero), 100m);   // 00:00 on 26 October

        var day = new DateOnly(2026, 10, 25);

        Assert.Equal(70m, await Drain(AgentAt(now, zone), ReportPeriod.Custom(day, day)));
    }

    // ── every report counts the period ───────────────────────────────────────────────────

    private static Task<Result<IReadOnlyList<CurrencyFacet>>> Report(IReportAgent agent, int which, ReportFilter filter) => which switch
    {
        0 => agent.FetchDrainByCategoryAsync(filter, false),
        1 => agent.FetchGainByCategoryAsync(filter, false),
        2 => agent.FetchDrainByCounterpartyAsync(filter),
        3 => agent.FetchGainByCounterpartyAsync(filter),
        _ => throw new ArgumentOutOfRangeException(nameof(which)),
    };

    [Theory]
    [InlineData(0)]   // drain by category
    [InlineData(1)]   // gain by category
    [InlineData(2)]   // drain by counterparty
    [InlineData(3)]   // gain by counterparty
    public async Task EveryReportCountsOnlyThePeriod(int which)
    {
        Add(Local(2026, 11, 30, 23, 59, 59), 1m);
        Add(Local(2026, 12, 15),             10m);
        Add(Local(2027, 1, 1),               100m);

        var inDecember = await TotalOf(Report(Agent(), which, new ReportFilter(ReportPeriod.ThisMonth)));
        var allTime    = await TotalOf(Report(Agent(), which, ReportFilter.AllTime));

        Assert.Equal(10m, inDecember);
        Assert.Equal(111m, allTime);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task APeriodWithNothingInIt_GivesAnEmptyReport(int which)
    {
        Add(Local(2025, 1, 1), 10m);

        var result = await Report(Agent(), which, new ReportFilter(ReportPeriod.ThisMonth));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task TheGroupingOfSubcategoriesStillWorksInAPeriod()
    {
        Add(Local(2026, 12, 15), 10m);
        Add(Local(2025, 1, 1),   100m);

        var result = await Agent().FetchDrainByCategoryAsync(new ReportFilter(ReportPeriod.ThisMonth), true);

        var facet = Assert.Single(result.Value!);
        Assert.Equal(10m, facet.Total);
        Assert.Equal("Food", Assert.Single(facet.Rows).Name);
    }
}
