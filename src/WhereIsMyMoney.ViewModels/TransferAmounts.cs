using System.Globalization;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The amounts of a transfer between accounts in two currencies, as on the desktop: the amount that leaves the source account, the amount that
/// arrives on the target account, and the rate (how many units of the target currency one unit of the source currency is worth). Amounts are
/// rounded to two decimals.
/// </summary>
public static class TransferAmounts
{
    public static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>The amount that arrives for an amount that leaves; null while either the amount or the rate is not greater than 0.</summary>
    public static decimal? TargetFrom(decimal source, decimal rate) => source > 0 && rate > 0 ? Round2(source * rate) : null;

    /// <summary>The amount that leaves for an amount that arrives (the rate stays); null while either the amount or the rate is not greater than 0.</summary>
    public static decimal? SourceFrom(decimal target, decimal rate) => target > 0 && rate > 0 ? Round2(target / rate) : null;

    /// <summary>An amount as the form shows it ("12.50").</summary>
    public static string Format(decimal amount) => amount.ToString("F2", CultureInfo.InvariantCulture);

    /// <summary>
    /// The rate of a stored transfer. A leg in the currency of its own account stores the rate; an older transfer (money in the target currency
    /// on the source leg) did not, so its rate is worked out from the two amounts.
    /// </summary>
    public static decimal RateOf(Transaction? debit, decimal sourceAmount, decimal targetAmount)
    {
        var storesRate = debit is not null && debit.Currency.Code == debit.AccountCurrencyCode;
        return storesRate
            ? debit!.ExchangeRate
            : sourceAmount > 0 ? Math.Round(targetAmount / sourceAmount, 4) : 1m;
    }
}
