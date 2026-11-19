using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class SuggestionFieldViewModelTests
{
    private static CounterpartyPickerItem Item(string name, bool archived = false) => new(Guid.CreateVersion7(), name, archived);

    private static SuggestionFieldViewModel<CounterpartyPickerItem> Field(params CounterpartyPickerItem[] items)
    {
        var field = new SuggestionFieldViewModel<CounterpartyPickerItem>();
        field.SetItems(items);
        return field;
    }

    [Fact]
    public Task SetItems_OffersAllItems_AndReplacesThePreviousOnes() => UiTest.Run(() =>
    {
        var field = Field(Item("Shop"), Item("Bakery"));

        field.SetItems([Item("Employer")]);

        Assert.Equal(["Employer"], field.Items.Select(i => i.Name));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Filter_KeepsOnlyMatchingItems_AndEmptyTextRestoresAll() => UiTest.Run(() =>
    {
        var field = Field(Item("Shop"), Item("Bakery"), Item("Shoes"));

        field.Filter("sho");
        Assert.Equal(["Shop", "Shoes"], field.Items.Select(i => i.Name));

        field.Filter("");
        Assert.Equal(["Shop", "Bakery", "Shoes"], field.Items.Select(i => i.Name));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Filter_UsesTheItemsOwnMatching_ForCategoriesAlsoTheParentName() => UiTest.Run(() =>
    {
        var field = new SuggestionFieldViewModel<CategoryPickerItem>();
        field.SetItems([new(Guid.NewGuid(), "Groceries", "Food"), new(Guid.NewGuid(), "Taxi", null)]);

        field.Filter("food");

        Assert.Equal(["Groceries"], field.Items.Select(i => i.Name));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Select_SetsTheItemAndShowsItsName() => UiTest.Run(() =>
    {
        var shop  = Item("Shop");
        var field = Field(shop);

        field.Select(shop);

        Assert.Same(shop, field.SelectedItem);
        Assert.Equal("Shop", field.Text);
        Assert.True(field.HasInput);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Clear_EmptiesSelectionAndText() => UiTest.Run(() =>
    {
        var shop  = Item("Shop");
        var field = Field(shop);
        field.Select(shop);

        field.Clear();

        Assert.Null(field.SelectedItem);
        Assert.Equal(string.Empty, field.Text);
        Assert.False(field.HasInput);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClearCommand_ClearsTheField() => UiTest.Run(() =>
    {
        var field = Field(Item("Shop"));
        field.Text = "Sh";

        field.ClearCommand.Execute(null);

        Assert.Equal(string.Empty, field.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task HasInput_IsTrueForTypedText_AndFalseForWhitespace() => UiTest.Run(() =>
    {
        var field = Field();

        field.Text = "  ";
        Assert.False(field.HasInput);

        field.Text = "Shop";
        Assert.True(field.HasInput);
        return Task.CompletedTask;
    });

    [Fact]
    public Task IsTextArchived_IsTrueOnlyForAnArchivedItemOnTheList() => UiTest.Run(() =>
    {
        var field = Field(Item("Shop"), Item("Old", archived: true));

        field.Text = "old";
        Assert.True(field.IsTextArchived);

        field.Text = "Shop";
        Assert.False(field.IsTextArchived);

        field.Text = "Unknown";
        Assert.False(field.IsTextArchived);
        return Task.CompletedTask;
    });

    [Fact]
    public Task FindByName_IsCaseInsensitive() => UiTest.Run(() =>
    {
        var shop  = Item("Shop");
        var field = Field(shop);

        Assert.Same(shop, field.FindByName("sHOP"));
        Assert.Null(field.FindByName("Other"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task IsArchivedName_UsesTheNamesGivenToSetItems_CaseInsensitively() => UiTest.Run(() =>
    {
        var field = new SuggestionFieldViewModel<CounterpartyPickerItem>();
        field.SetItems([Item("Shop")], ["Old shop"]);

        Assert.True(field.IsArchivedName("old SHOP"));
        Assert.False(field.IsArchivedName("Shop"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Key_IdentifiesThePickedItem_OrTheNormalisedTypedName() => UiTest.Run(() =>
    {
        var shop  = Item("Shop");
        var field = Field(shop);

        Assert.Null(field.Key);

        field.Text = "  New Name ";
        Assert.Equal("new name", field.Key);

        field.Select(shop);
        Assert.Equal(shop.Id.ToString(), field.Key);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChangesToTextAndSelection_RaiseNotifications() => UiTest.Run(() =>
    {
        var shop    = Item("Shop");
        var field   = Field(shop);
        var changed = new List<string?>();
        field.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        field.Select(shop);

        Assert.Contains(nameof(field.SelectedItem), changed);
        Assert.Contains(nameof(field.Text), changed);
        Assert.Contains(nameof(field.HasInput), changed);
        return Task.CompletedTask;
    });
}
