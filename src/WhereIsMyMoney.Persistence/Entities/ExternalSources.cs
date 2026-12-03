namespace WhereIsMyMoney.Persistence.Entities;

/// <summary>
/// The applications that objects can be imported from. An imported account or transaction keeps the source and its id in it
/// (<c>ExternalSource</c> and <c>ExternalId</c>), so that importing the same data again recognises it.
/// </summary>
public static class ExternalSources
{
    public const string DebitAndCredit = "DebitAndCredit";

    public const int MaxSourceLength = 32;
    public const int MaxIdLength     = 64;
}
