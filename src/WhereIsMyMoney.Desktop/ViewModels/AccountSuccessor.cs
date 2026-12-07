namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>The kinds of accounts of the sidebar, in the order of their priority (and of their places).</summary>
public enum SidebarSection { NotHidden, Hidden, Archived }

/// <summary>One list of accounts of the sidebar: a group of the not hidden accounts, or the hidden accounts, or the archived ones.</summary>
public sealed record SidebarBlock(SidebarSection Section, IReadOnlyList<Guid> Accounts);

/// <summary>Which account is opened when the open account is deleted.</summary>
public static class AccountSuccessor
{
    /// <summary>
    /// The account to open instead of <paramref name="deleted"/>, or null when no other account is left. <paramref name="blocks"/> are
    /// the lists of the sidebar from the top down (the groups, the hidden accounts, the archived ones).
    /// </summary>
    public static Guid? Find(Guid deleted, IReadOnlyList<SidebarBlock> blocks)
    {
        var at = IndexOfBlockWith(deleted, blocks);
        if (at < 0) return null;
        var own = blocks[at];

        // The same list: the account above, else the one below.
        var place = 0;
        while (own.Accounts[place] != deleted) place++;
        if (place > 0) return own.Accounts[place - 1];
        if (place < own.Accounts.Count - 1) return own.Accounts[place + 1];

        // Another group of the same kind: the last account of the nearest one above, else the first account of the nearest one below.
        for (var i = at - 1; i >= 0; i--)
            if (blocks[i].Section == own.Section && blocks[i].Accounts.Count > 0)
                return blocks[i].Accounts[^1];
        for (var i = at + 1; i < blocks.Count; i++)
            if (blocks[i].Section == own.Section && blocks[i].Accounts.Count > 0)
                return blocks[i].Accounts[0];

        // No other account of this kind: the first kind (not hidden, hidden, archived) that has any, and in it the account nearest
        // to the place of the deleted one: the last account of a kind above that place, the first account of a kind below it.
        foreach (var section in Enum.GetValues<SidebarSection>().Where(s => s != own.Section))
        {
            var with = Enumerable.Range(0, blocks.Count)
                .Where(i => blocks[i].Section == section && blocks[i].Accounts.Count > 0)
                .ToList();
            if (with.Count == 0) continue;

            return with[0] < at ? blocks[with[^1]].Accounts[^1] : blocks[with[0]].Accounts[0];
        }

        return null;
    }

    private static int IndexOfBlockWith(Guid account, IReadOnlyList<SidebarBlock> blocks)
    {
        for (var i = 0; i < blocks.Count; i++)
            if (blocks[i].Accounts.Contains(account)) return i;
        return -1;
    }
}
