using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface ITransactionImportAgent
{
    /// <summary>
    /// Reads the text of an import file and works out what importing it into the account would do. Problems of the
    /// file or of its transactions are not a failure: they are in the returned plan. A failure means the data
    /// could not be read.
    /// </summary>
    Task<Result<ImportPlan>> PrepareAsync(Guid accountId, string json);

    /// <summary>Stores a plan without problems in one go; returns the number of imported transactions.</summary>
    Task<Result<int>> ImportAsync(ImportPlan plan);
}
