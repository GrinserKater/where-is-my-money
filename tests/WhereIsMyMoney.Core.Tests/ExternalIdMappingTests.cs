using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>The external id (the source and the id in it) of an account and of a transaction passes through the mapping both ways.</summary>
public class ExternalIdMappingTests
{
    private static readonly CurrencyEntity Euro = new() { Code = "EUR", Name = "Euro" };

    [Fact]
    public void AnAccount_CarriesItsExternalId_ToTheEntityAndBack()
    {
        var model = new Account
        {
            Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "EUR" },
            ExternalSource = ExternalSources.DebitAndCredit, ExternalId = "a-1",
        };

        var entity = model.ToEntity();
        entity.Currency = Euro;

        Assert.Equal(ExternalSources.DebitAndCredit, entity.ExternalSource);
        Assert.Equal("a-1", entity.ExternalId);
        var back = entity.ToModel();
        Assert.Equal(ExternalSources.DebitAndCredit, back.ExternalSource);
        Assert.Equal("a-1", back.ExternalId);
    }

    [Fact]
    public void AnAccountWithoutAnExternalId_HasNone_OnBothSides()
    {
        var entity = new Account { Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "EUR" } }.ToEntity();
        entity.Currency = Euro;

        Assert.Null(entity.ExternalSource);
        Assert.Null(entity.ExternalId);
        Assert.Null(entity.ToModel().ExternalSource);
        Assert.Null(entity.ToModel().ExternalId);
    }

    [Fact]
    public void ATransaction_CarriesItsExternalId_ToTheEntityAndBack()
    {
        var model = new Transaction
        {
            Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Currency = new Currency { Code = "EUR" },
            ExternalSource = ExternalSources.DebitAndCredit, ExternalId = "t-1",
        };

        var entity = model.ToEntity();
        entity.Currency = Euro;

        Assert.Equal(ExternalSources.DebitAndCredit, entity.ExternalSource);
        Assert.Equal("t-1", entity.ExternalId);
        var back = entity.ToModel();
        Assert.Equal(ExternalSources.DebitAndCredit, back.ExternalSource);
        Assert.Equal("t-1", back.ExternalId);
    }

    [Fact]
    public void ATransactionWithoutAnExternalId_HasNone_OnBothSides()
    {
        var entity = new Transaction { Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Currency = new Currency { Code = "EUR" } }.ToEntity();
        entity.Currency = Euro;

        Assert.Null(entity.ExternalSource);
        Assert.Null(entity.ExternalId);
        Assert.Null(entity.ToModel().ExternalSource);
        Assert.Null(entity.ToModel().ExternalId);
    }
}
