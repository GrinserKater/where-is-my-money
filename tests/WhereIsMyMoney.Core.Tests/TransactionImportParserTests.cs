using System.Globalization;
using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>Reading an import file: the syntax of the file and the format of every value of every transaction.</summary>
public class TransactionImportParserTests
{
    private const string Valid =
        """{"Type":"Expense","Timestamp":"2026-03-14 09:30","Total":25,"TransactionCurrency":"EUR","AccountCurrency":"CHF"}""";

    private static string Row(string extra = "", string? without = null)
    {
        var fields = new List<string>
        {
            "\"Type\":\"Expense\"", "\"Timestamp\":\"2026-03-14 09:30\"", "\"Total\":25",
            "\"TransactionCurrency\":\"EUR\"", "\"AccountCurrency\":\"CHF\"",
        };
        if (without is not null)
            fields.RemoveAll(f => f.StartsWith($"\"{without}\"", StringComparison.Ordinal));
        if (extra.Length > 0) fields.Add(extra);
        return "{" + string.Join(",", fields) + "}";
    }

    private static ImportRow OnlyRow(string json)
    {
        var result = TransactionImportParser.Parse(json);
        Assert.Null(result.FileError);
        return Assert.Single(result.Rows);
    }

    private static ImportIssue OnlyError(string json)
    {
        var row = OnlyRow(json);
        return Assert.Single(row.Errors);
    }

    // ── The file as a whole ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n ")]
    [InlineData("﻿")]
    public void AnEmptyFile_IsAnError(string? json)
    {
        var result = TransactionImportParser.Parse(json);

        Assert.Equal("The text is empty.", result.FileError);
        Assert.Empty(result.Rows);
        Assert.True(result.HasErrors);
    }

    [Fact]
    public void BrokenJson_IsAnError_WithThePlace()
    {
        var result = TransactionImportParser.Parse("[\n  {\"Type\": }\n]");

        Assert.Equal("The text is not valid JSON (line 2, position 12).", result.FileError);
        Assert.True(result.HasErrors);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Transactions\":[]}")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    [InlineData("null")]
    public void ANonArray_IsAnError(string json)
    {
        var result = TransactionImportParser.Parse(json);

        Assert.Equal("The JSON must contain an array of transactions.", result.FileError);
    }

    [Fact]
    public void AnEmptyArray_IsAnError()
    {
        var result = TransactionImportParser.Parse("[]");

        Assert.Equal("The JSON contains no transactions.", result.FileError);
    }

    [Theory]
    [InlineData("[{\"Type\":\"Expense\",}]")]
    [InlineData("[{\"Type\":\"Expense\"} // note\n]")]
    [InlineData("[/* note */ {\"Type\":\"Expense\"}]")]
    public void CommentsAndTrailingCommas_AreSyntaxErrors(string json)
    {
        Assert.StartsWith("The text is not valid JSON", TransactionImportParser.Parse(json).FileError);
    }

    [Fact]
    public void ABomAtTheStart_IsTolerated()
    {
        var result = TransactionImportParser.Parse("﻿[" + Valid + "]");

        Assert.Null(result.FileError);
        Assert.Single(result.Rows);
    }

    [Fact]
    public void AnElementThatIsNotAnObject_IsAnErrorOfThatTransaction()
    {
        var result = TransactionImportParser.Parse($"[{Valid}, 42, \"x\", null, [], {Valid}]");

        Assert.Null(result.FileError);
        Assert.Equal(6, result.Rows.Count);
        Assert.Equal([2, 3, 4, 5], result.Errors.Select(e => e.Row));
        Assert.All(result.Errors, e =>
        {
            Assert.Null(e.Field);
            Assert.Equal("The transaction must be a JSON object.", e.Message);
        });
        Assert.Empty(result.Rows[0].Errors);
        Assert.Empty(result.Rows[5].Errors);
    }

    // ── A complete transaction ───────────────────────────────────────────────────

    [Fact]
    public void AValidTransaction_IsReadWithAllItsValues()
    {
        var row = OnlyRow($"[{Row()}]");

        Assert.Empty(row.Errors);
        Assert.Empty(row.Warnings);
        Assert.Equal(1, row.Number);
        Assert.Equal(TransactionType.Expense, row.Type);
        Assert.Equal(new DateTime(2026, 3, 14, 9, 30, 0), row.Timestamp);
        Assert.Equal(25m, row.Total);
        Assert.Equal("EUR", row.TransactionCurrency);
        Assert.Equal("CHF", row.AccountCurrency);
        Assert.Null(row.Ratio);
        Assert.Null(row.Category);
        Assert.Empty(row.Tags);
        Assert.Null(row.Counterparty);
        Assert.Null(row.Description);
        Assert.Null(row.Note);
        Assert.Null(row.Color);
    }

    [Fact]
    public void AllTheOptionalValues_AreRead()
    {
        var row = OnlyRow("""
            [{"Type":"Income","Timestamp":"2026-03-14 09:30","Total":12.5,
              "TransactionCurrency":"EUR","AccountCurrency":"CHF","Ratio":0.9,
              "Category":"Parent > Child","Tags":["a","b"],"Counterparty":"Shop",
              "Description":"Milk","Note":"Fresh","Color":"#7C6AF7"}]
            """);

        Assert.Empty(row.Errors);
        Assert.Equal(TransactionType.Income, row.Type);
        Assert.Equal(12.5m, row.Total);
        Assert.Equal(0.9m, row.Ratio);
        Assert.Equal("Parent > Child", row.Category);
        Assert.Equal(["a", "b"], row.Tags);
        Assert.Equal("Shop", row.Counterparty);
        Assert.Equal("Milk", row.Description);
        Assert.Equal("Fresh", row.Note);
        Assert.Equal("#7C6AF7", row.Color);
    }

    [Fact]
    public void TheTransactions_AreNumberedFromOne_InTheOrderOfTheFile()
    {
        var result = TransactionImportParser.Parse($"[{Row()},{Row()},{Row()}]");

        Assert.Equal([1, 2, 3], result.Rows.Select(r => r.Number));
    }

    [Fact]
    public void EveryErrorOfEveryTransaction_IsReported_NotOnlyTheFirst()
    {
        var bad1 = Row(without: "Total");
        var bad2 = Row(without: "Type");
        var bad3 = Row(without: "Timestamp");
        var result = TransactionImportParser.Parse($"[{bad1},{Row()},{bad2},{bad3}]");

        Assert.True(result.HasErrors);
        Assert.Equal([(1, "Total"), (3, "Type"), (4, "Timestamp")], result.Errors.Select(e => (e.Row, e.Field!)));
    }

    [Fact]
    public void ATransaction_WithSeveralMistakes_ReportsAllOfThem()
    {
        var row = OnlyRow("""[{"Type":"Expence","Timestamp":"later","Total":"abc","TransactionCurrency":5,"AccountCurrency":null}]""");

        Assert.Equal(
            ["Type", "Timestamp", "Total", "TransactionCurrency", "AccountCurrency"],
            row.Errors.Select(e => e.Field));
    }

    // ── Names of the properties ──────────────────────────────────────────────────

    [Fact]
    public void TheNamesOfTheProperties_AreMatchedWithoutRegardToTheCase()
    {
        var row = OnlyRow("""[{"type":"income","TIMESTAMP":"2026-03-14 09:30","total":1,"transactionCURRENCY":"EUR","accountcurrency":"EUR","TAGS":["x"]}]""");

        Assert.Empty(row.Errors);
        Assert.Empty(row.Warnings);
        Assert.Equal(TransactionType.Income, row.Type);
        Assert.Equal(1m, row.Total);
        Assert.Equal(["x"], row.Tags);
    }

    [Fact]
    public void ADuplicatedProperty_IsAnError_AlsoWhenTheCaseDiffers()
    {
        var error = OnlyError($"[{Row("\"total\":30")}]");

        Assert.Equal("Total", error.Field);
        Assert.Contains("more than once", error.Message);
    }

    [Fact]
    public void AnUnknownProperty_IsAWarning_NotAnError()
    {
        var result = TransactionImportParser.Parse($"[{Row("\"Foo\":1,\"bar\":2")},{Row("\"FOO\":3")}]");

        Assert.False(result.HasErrors);
        Assert.Equal([(1, "Foo"), (1, "bar"), (2, "FOO")], result.Warnings.Select(w => (w.Row, w.Field!)));
        Assert.Contains("\"Foo\"", result.Warnings[0].Message);
    }

    [Fact]
    public void AnUnknownProperty_GivenTwice_IsWarnedAboutOnce()
    {
        var result = TransactionImportParser.Parse($"[{Row("\"Foo\":1,\"foo\":2")}]");

        Assert.False(result.HasErrors);
        Assert.Equal("Foo", Assert.Single(result.Warnings).Field);
    }

    /// <summary>
    /// Real cultures (th-TH counts the years of the Buddhist era, ar-SA those of the Islamic calendar), and one in which
    /// the separators of the numbers differ from the usual ones.
    /// </summary>
    public static TheoryData<string> Cultures => ["pl-PL", "de-DE", "fr-FR", "th-TH", "ar-SA", "odd"];

    private static CultureInfo CultureNamed(string name)
    {
        if (name != "odd") return new CultureInfo(name);
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.NumberFormat.NumberDecimalSeparator = ",";
        odd.NumberFormat.NegativeSign           = "~";
        odd.DateTimeFormat.TimeSeparator        = ".";
        odd.DateTimeFormat.DateSeparator        = "/";
        return odd;
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void TheNumbersAndTheDates_AreReadTheSame_WhateverTheCultureOfTheSystem(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureNamed(culture);
        try
        {
            var row = OnlyRow($"[{Row("\"Ratio\":\"0.9\"").Replace("\"Total\":25", "\"Total\":\"-1234.56\"")}]");

            Assert.Empty(row.Errors);
            Assert.Equal(-1234.56m, row.Total);
            Assert.Equal(0.9m, row.Ratio);
            Assert.Equal(new DateTime(2026, 3, 14, 9, 30, 0), row.Timestamp);

            var zoned = OnlyRow($"[{Row().Replace("2026-03-14 09:30", "2026-03-14T09:30:15+01:00")}]");
            Assert.Empty(zoned.Errors);
            Assert.Equal(new DateTime(2026, 3, 14, 9, 30, 0), zoned.Timestamp);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    // ── Type ─────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Income", TransactionType.Income)]
    [InlineData("Expense", TransactionType.Expense)]
    [InlineData("income", TransactionType.Income)]
    [InlineData("EXPENSE", TransactionType.Expense)]
    [InlineData("  Expense ", TransactionType.Expense)]
    public void TheType_IsIncomeOrExpense_WithoutRegardToTheCase(string text, TransactionType expected)
    {
        var row = OnlyRow($"[{Row().Replace("\"Expense\"", $"\"{text}\"")}]");

        Assert.Empty(row.Errors);
        Assert.Equal(expected, row.Type);
    }

    [Theory]
    [InlineData("Expence")]
    [InlineData("Transfer")]
    [InlineData("BalanceAdjustment")]
    [InlineData("Unknown")]
    [InlineData("1")]
    public void AnyOtherType_IsAnError(string text)
    {
        var error = OnlyError($"[{Row().Replace("\"Expense\"", $"\"{text}\"")}]");

        Assert.Equal("Type", error.Field);
        Assert.Equal($"Type must be \"Income\" or \"Expense\", not \"{text}\".", error.Message);
    }

    // ── Timestamp ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("2026-03-14 09:30",         2026, 3, 14, 9, 30)]
    [InlineData("2026-03-14 09:30:00",      2026, 3, 14, 9, 30)]
    [InlineData("2026-03-14 09:30:59",      2026, 3, 14, 9, 30)]
    [InlineData("2026-03-14T09:30",         2026, 3, 14, 9, 30)]
    [InlineData("2026-03-14T09:30:45",      2026, 3, 14, 9, 30)]
    [InlineData("2026-03-14T09:30:45.678",  2026, 3, 14, 9, 30)]
    [InlineData("2026-03-14 09:30:45.6789", 2026, 3, 14, 9, 30)]
    [InlineData("2026-12-31 23:59:59",      2026, 12, 31, 23, 59)]
    [InlineData("2026-01-01 00:00:00",      2026, 1, 1, 0, 0)]
    [InlineData("  2026-03-14 09:30  ",     2026, 3, 14, 9, 30)]
    public void ATimestamp_KeepsTheDateAndTheTime_AsWritten_WithoutTheSeconds(
        string text, int year, int month, int day, int hour, int minute)
    {
        var row = OnlyRow($"[{Row().Replace("2026-03-14 09:30", text)}]");

        Assert.Empty(row.Errors);
        Assert.Empty(row.Warnings);
        Assert.Equal(new DateTime(year, month, day, hour, minute, 0), row.Timestamp);
        Assert.Equal(DateTimeKind.Unspecified, row.Timestamp!.Value.Kind);
    }

    [Theory]
    [InlineData("2026-03-14T09:30:00Z")]
    [InlineData("2026-03-14T09:30:00+09:00")]
    [InlineData("2026-03-14T09:30:00-05:00")]
    [InlineData("2026-03-14T09:30+01:00")]
    [InlineData("2026-03-14T09:30:00.250+01:00")]
    [InlineData("2026-03-14T09:30:00+14:00")]
    [InlineData("2026-03-14T09:30:59-12:00")]
    [InlineData("2026-03-14T09:30:00.123456789Z")]
    public void ATimeZone_IsIgnored_WithAWarning_AndTheClockTimeIsKept(string text)
    {
        var row = OnlyRow($"[{Row().Replace("2026-03-14 09:30", text)}]");

        Assert.Empty(row.Errors);
        Assert.Equal(new DateTime(2026, 3, 14, 9, 30, 0), row.Timestamp);
        var warning = Assert.Single(row.Warnings);
        Assert.Equal("Timestamp", warning.Field);
        Assert.Equal(1, warning.Row);
    }

    [Theory]
    [InlineData("2026-03-14")]
    [InlineData("09:30")]
    [InlineData("14.03.2026 09:30")]
    [InlineData("2026-3-14 9:30")]
    [InlineData("2026-02-30 09:30")]
    [InlineData("2026-13-01 09:30")]
    [InlineData("2026-03-14 24:00")]
    [InlineData("2026-03-14 09:60")]
    [InlineData("2026-03-14 25:00:00")]
    [InlineData("2026-03-14  09:30")]
    [InlineData("yesterday")]
    [InlineData("2026-03-14 09:30 +01:00")]
    [InlineData("2026-03-14 09:30:00.")]
    [InlineData("2026-03-14 09:30:00,5")]
    [InlineData("2026-03-14T09:30:00.+01:00")]
    [InlineData("2026-03-14T09:30:00+0100x")]
    [InlineData("2026-03-14 09:30:00Z")]
    [InlineData("2026-03-14 09:30+01:00")]
    [InlineData("2026-03-14T09:30:60")]
    [InlineData("2026-03-14T09:30:00+15:00")]
    [InlineData("2026-03-14T09:30:00+01:60")]
    [InlineData("2026-03-14T09:30:00+01")]
    [InlineData("2026-03-14T09:30:00 Z")]
    [InlineData("٢٠٢٦-٠٣-١٤ ٠٩:٣٠")]
    [InlineData("x2026-03-14 09:30")]
    [InlineData("12026-03-14 09:30")]
    [InlineData("2026-03-14 09:30x")]
    [InlineData("2026-03-14 09:301")]
    public void AMalformedTimestamp_IsAnError(string text)
    {
        var error = OnlyError($"[{Row().Replace("2026-03-14 09:30", text)}]");

        Assert.Equal("Timestamp", error.Field);
        Assert.StartsWith("Timestamp must be a date and a time such as", error.Message);
    }

    [Fact]
    public void ATimestampThatIsNotAText_IsAnError()
    {
        var error = OnlyError($"[{Row().Replace("\"2026-03-14 09:30\"", "20260314")}]");

        Assert.Equal("Timestamp", error.Field);
        Assert.Equal("Timestamp must be a text.", error.Message);
    }

    // ── Numbers ──────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("25", 25)]
    [InlineData("25.0", 25)]
    [InlineData("25.456", 25.456)]
    [InlineData("0.001", 0.001)]
    [InlineData("-5", -5)]
    [InlineData("0", 0)]
    [InlineData("1e2", 100)]
    [InlineData("\"25\"", 25)]
    [InlineData("\"25.5\"", 25.5)]
    [InlineData("\" 25.5 \"", 25.5)]
    [InlineData("\"-3.20\"", -3.2)]
    [InlineData("\"+3.20\"", 3.2)]
    [InlineData("\".5\"", 0.5)]
    public void ATotal_IsReadAsANumberOrAsATextWithADot(string written, double expected)
    {
        var row = OnlyRow($"[{Row().Replace("\"Total\":25", $"\"Total\":{written}")}]");

        Assert.Empty(row.Errors);
        Assert.Equal((decimal)expected, row.Total);
    }

    [Theory]
    [InlineData("\"25,5\"")]
    [InlineData("\"1,000.50\"")]
    [InlineData("\"abc\"")]
    [InlineData("\"1e2\"")]
    [InlineData("\"NaN\"")]
    [InlineData("\"0x10\"")]
    [InlineData("\"12 EUR\"")]
    [InlineData("true")]
    [InlineData("[1]")]
    [InlineData("{}")]
    public void ANumberThatIsNotANumber_IsAnError(string written)
    {
        var error = OnlyError($"[{Row().Replace("\"Total\":25", $"\"Total\":{written}")}]");

        Assert.Equal("Total", error.Field);
        Assert.StartsWith("Total must be a number", error.Message);
    }

    [Fact]
    public void ANumberOutOfTheRangeOfDecimal_IsAnError()
    {
        var error = OnlyError($"[{Row().Replace("\"Total\":25", "\"Total\":1e40")}]");

        Assert.Equal("Total", error.Field);
        Assert.Equal("Total is too large or too small.", error.Message);
    }

    [Fact]
    public void TheRatio_IsReadAsANumberOrAsATextWithADot()
    {
        Assert.Equal(0.9m, OnlyRow($"[{Row("\"Ratio\":0.9")}]").Ratio);
        Assert.Equal(0.9m, OnlyRow($"[{Row("\"Ratio\":\"0.9\"")}]").Ratio);
        Assert.Null(OnlyRow($"[{Row("\"Ratio\":null")}]").Ratio);
        Assert.Null(OnlyRow($"[{Row("\"Ratio\":\"\"")}]").Ratio);
    }

    [Fact]
    public void ARatioThatIsNotANumber_IsAnError()
    {
        var error = OnlyError($"[{Row("\"Ratio\":\"0,9\"")}]");

        Assert.Equal("Ratio", error.Field);
        Assert.StartsWith("Ratio must be a number", error.Message);
    }

    // ── Required values ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Type")]
    [InlineData("Timestamp")]
    [InlineData("Total")]
    [InlineData("TransactionCurrency")]
    [InlineData("AccountCurrency")]
    public void ARequiredValue_CannotBeMissing(string field)
    {
        var error = OnlyError($"[{Row(without: field)}]");

        Assert.Equal(field, error.Field);
        Assert.Equal($"{field} is required.", error.Message);
    }

    [Theory]
    [InlineData("Type", "null")]
    [InlineData("Type", "\"\"")]
    [InlineData("Type", "\"   \"")]
    [InlineData("Timestamp", "null")]
    [InlineData("Timestamp", "\"\"")]
    [InlineData("Total", "null")]
    [InlineData("Total", "\"\"")]
    [InlineData("TransactionCurrency", "null")]
    [InlineData("TransactionCurrency", "\"\"")]
    [InlineData("AccountCurrency", "null")]
    [InlineData("AccountCurrency", "\" \"")]
    public void ARequiredValue_CannotBeNullOrEmpty(string field, string written)
    {
        var json = Row(without: field);
        json = json.Insert(json.Length - 1, $",\"{field}\":{written}");

        var error = OnlyError($"[{json}]");

        Assert.Equal(field, error.Field);
        Assert.Equal($"{field} is required.", error.Message);
    }

    [Theory]
    [InlineData("Ratio")]
    [InlineData("Category")]
    [InlineData("Tags")]
    [InlineData("Counterparty")]
    [InlineData("Description")]
    [InlineData("Note")]
    [InlineData("Color")]
    public void AnOptionalValue_CanBeMissing_Null_OrEmpty(string field)
    {
        // Tags are an array, so an empty text is not a way to leave them out.
        var written = field == "Tags"
            ? new[] { null, "null" }
            : new[] { null, "null", "\"\"", "\"  \"" };
        foreach (var value in written)
        {
            var row = OnlyRow($"[{Row(value is null ? "" : $"\"{field}\":{value}")}]");

            Assert.Empty(row.Errors);
        }
    }

    // ── Texts ────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheTexts_AreTrimmed_AndAnEmptyOneIsNotGiven()
    {
        var row = OnlyRow("""
            [{"Type":"Expense","Timestamp":"2026-03-14 09:30","Total":1,
              "TransactionCurrency":" EUR ","AccountCurrency":"CHF\t",
              "Category":"  Food ","Counterparty":"  ","Description":" Milk\n","Note":""}]
            """);

        Assert.Empty(row.Errors);
        Assert.Equal("EUR", row.TransactionCurrency);
        Assert.Equal("CHF", row.AccountCurrency);
        Assert.Equal("Food", row.Category);
        Assert.Null(row.Counterparty);
        Assert.Equal("Milk", row.Description);
        Assert.Null(row.Note);
    }

    [Fact]
    public void TheCurrencyCodes_AreLeftAsWritten_ForThePlannerToMatch()
    {
        var row = OnlyRow($"[{Row().Replace("\"EUR\"", "\"eur\"")}]");

        Assert.Equal("eur", row.TransactionCurrency);
    }

    [Theory]
    [InlineData("Category", "5")]
    [InlineData("Category", "true")]
    [InlineData("Category", "{}")]
    [InlineData("Counterparty", "[]")]
    [InlineData("Description", "1.5")]
    [InlineData("Note", "false")]
    [InlineData("Color", "7")]
    [InlineData("TransactionCurrency", "978")]
    public void ATextThatIsNotAText_IsAnError(string field, string written)
    {
        var json = Row(without: field == "TransactionCurrency" ? field : null, extra: $"\"{field}\":{written}");

        var error = OnlyError($"[{json}]");

        Assert.Equal(field, error.Field);
        Assert.Equal($"{field} must be a text.", error.Message);
    }

    [Fact]
    public void ALongText_IsNotJudgedByTheParser()
    {
        var row = OnlyRow($"[{Row($"\"Description\":\"{new string('x', 5000)}\"")}]");

        Assert.Empty(row.Errors);
        Assert.Equal(5000, row.Description!.Length);
    }

    // ── Tags ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheTags_AreTrimmed_AndEmptyOnesAreLeftOut()
    {
        var row = OnlyRow($"[{Row("\"Tags\":[\" a \",\"\",\"b\",\"  \"]")}]");

        Assert.Empty(row.Errors);
        Assert.Equal(["a", "b"], row.Tags);
    }

    [Fact]
    public void TheTags_KeepTheirOrder_AndDuplicates_ForThePlannerToJudge()
    {
        var row = OnlyRow($"[{Row("\"Tags\":[\"b\",\"A\",\"a\"]")}]");

        Assert.Equal(["b", "A", "a"], row.Tags);
    }

    [Theory]
    [InlineData("\"a\"")]
    [InlineData("5")]
    [InlineData("{}")]
    public void Tags_ThatAreNotAnArray_AreAnError(string written)
    {
        var error = OnlyError($"[{Row($"\"Tags\":{written}")}]");

        Assert.Equal("Tags", error.Field);
        Assert.Equal("Tags must be an array of texts.", error.Message);
    }

    [Theory]
    [InlineData("[\"a\", 5]")]
    [InlineData("[\"a\", null]")]
    [InlineData("[[\"a\"]]")]
    [InlineData("[true]")]
    public void ATagThatIsNotAText_IsAnError(string written)
    {
        var error = OnlyError($"[{Row($"\"Tags\":{written}")}]");

        Assert.Equal("Tags", error.Field);
        Assert.Equal("Every tag must be a text.", error.Message);
    }

    [Fact]
    public void ManyTags_AreNotJudgedByTheParser()
    {
        var row = OnlyRow($"[{Row("\"Tags\":[\"1\",\"2\",\"3\",\"4\",\"5\",\"6\",\"7\"]")}]");

        Assert.Empty(row.Errors);
        Assert.Equal(7, row.Tags.Count);
    }

    // ── Values the planner judges ────────────────────────────────────────────────

    [Fact]
    public void TheMeaningOfTheValues_IsNotJudgedByTheParser()
    {
        var row = OnlyRow($"[{Row("\"Ratio\":-3,\"Color\":\"red\",\"Category\":\"A > B > C\"").Replace("\"Total\":25", "\"Total\":-7")}]");

        Assert.Empty(row.Errors);
        Assert.Equal(-7m, row.Total);
        Assert.Equal(-3m, row.Ratio);
        Assert.Equal("red", row.Color);
        Assert.Equal("A > B > C", row.Category);
    }
}
