using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Mapping;

public static class TransactionMapper
{
    extension(TransactionEntity entity)
    {
        public Transaction ToModel() => new()
        {
            Id                     = entity.Id,
            AccountId              = entity.AccountId,
            Type                   = Enum.Parse<TransactionType>(entity.Type),
            Amount                 = entity.Amount,
            ConvertedAmount        = entity.ConvertedAmount,
            Currency               = entity.Currency.ToModel(),
            AccountCurrencyCode    = entity.AccountCurrencyCode,
            ExchangeRate           = entity.ExchangeRate,
            Description            = entity.Description,
            Note                   = entity.Note,
            TransactionDate        = entity.TransactionDate,
            LinkedTransactionId    = entity.LinkedTransactionId,
            CategoryId             = entity.CategoryId,
            Category               = entity.Category?.ToModel(),
            CounterpartyId         = entity.CounterpartyId,
            TagIds                 = entity.TransactionTags.Select(l => l.TagId).ToList(),
            Color                  = entity.Color,
            IsDebit                = entity.IsDebit,
            IsEdited               = entity.IsEdited,
            IsScheduled            = entity.IsScheduled,
            ApplyAtTransactionDate = entity.ApplyAtTransactionDate,
            CreatedAt              = entity.CreatedAt,
            UpdatedAt              = entity.UpdatedAt,
            IsImported             = entity.IsImported,
            ImportedAt             = entity.ImportedAt,
            ExternalSource         = entity.ExternalSource,
            ExternalId             = entity.ExternalId,
        };
    }

    extension(Transaction model)
    {
        public TransactionEntity ToEntity() => new()
        {
            Id                     = model.Id,
            AccountId              = model.AccountId,
            Type                   = model.Type.ToString(),
            Amount                 = model.Amount,
            ConvertedAmount        = model.ConvertedAmount,
            CurrencyCode           = model.Currency.Code,
            AccountCurrencyCode    = model.AccountCurrencyCode,
            ExchangeRate           = model.ExchangeRate,
            Description            = model.Description,
            Note                   = model.Note,
            TransactionDate        = model.TransactionDate,
            TransactionDateTicks   = model.TransactionDate.UtcTicks,
            LinkedTransactionId    = model.LinkedTransactionId,
            CategoryId             = model.CategoryId,
            CounterpartyId         = model.CounterpartyId,
            TransactionTags        = model.TagIds.Distinct()
                .Select(tagId => new TransactionTagEntity { TransactionId = model.Id, TagId = tagId })
                .ToList(),
            Color                  = model.Color,
            IsDebit                = model.IsDebit,
            IsEdited               = model.IsEdited,
            IsScheduled            = model.IsScheduled,
            ApplyAtTransactionDate = model.ApplyAtTransactionDate,
            CreatedAt              = model.CreatedAt,
            UpdatedAt              = model.UpdatedAt,
            IsImported             = model.IsImported,
            ImportedAt             = model.ImportedAt,
            ExternalSource         = model.ExternalSource,
            ExternalId             = model.ExternalId,
        };
    }
}
