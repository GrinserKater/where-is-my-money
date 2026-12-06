using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>
/// The categories, counterparties and tags that exist and the ones an import creates for its transactions. A transaction is
/// planned in a scope: what the scope creates is kept only when it is committed (for a correct transaction).
/// </summary>
public class ImportRegistryTests
{
    private static Category Cat(string name, Guid? parent = null, bool archived = false) =>
        new() { Id = Guid.CreateVersion7(), Name = name, ParentId = parent, IsArchived = archived };

    private static Counterparty Party(string name, CounterpartyKind kind, bool archived = false) =>
        new() { Id = Guid.CreateVersion7(), Name = name, Kind = kind, IsArchived = archived };

    private static Tag TagOf(string name, bool archived = false) =>
        new() { Id = Guid.CreateVersion7(), Name = name, IsArchived = archived };

    private static ImportRegistry Registry(
        IEnumerable<Category>? categories = null, IEnumerable<Counterparty>? counterparties = null, IEnumerable<Tag>? tags = null) =>
        new(categories ?? [], counterparties ?? [], tags ?? []);

    // ── Categories ──────────────────────────────────────────────────────────────

    [Fact]
    public void AnExistingMainCategory_IsFound_WhateverTheCase_AndNothingIsCreated()
    {
        var food     = Cat("Food");
        var registry = Registry([food]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveCategory(["fOOD"], "fOOD");
        scope.Commit();

        Assert.Equal(food.Id, result.Id);
        Assert.Null(result.Error);
        Assert.Empty(registry.NewCategories);
        Assert.Empty(registry.NewCategoryPaths);
    }

    [Fact]
    public void AnExistingSubcategory_IsFoundUnderItsParent()
    {
        var cars = Cat("Cars");
        var fuel = Cat("Fuel", cars.Id);
        var registry = Registry([cars, fuel]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveCategory(["Cars", "Fuel"], "Cars > Fuel");
        scope.Commit();

        Assert.Equal(fuel.Id, result.Id);
        Assert.Empty(registry.NewCategories);
    }

    [Fact]
    public void ASubcategoryOfTheSameNameUnderAnotherParent_IsAnotherCategory()
    {
        var cars = Cat("Cars");
        var home = Cat("Home");
        var fuel = Cat("Fuel", cars.Id);
        var registry = Registry([cars, home, fuel]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveCategory(["Home", "Fuel"], "Home > Fuel");
        scope.Commit();

        var created = Assert.Single(registry.NewCategories);
        Assert.Equal(created.Id, result.Id);
        Assert.Equal("Fuel", created.Name);
        Assert.Equal(home.Id, created.ParentId);
        Assert.Equal(["Home > Fuel"], registry.NewCategoryPaths);
    }

    [Fact]
    public void AMissingMainCategory_IsCreated_OnlyWhenTheScopeIsCommitted()
    {
        var registry = Registry();
        var scope    = registry.BeginScope();

        var result = scope.ResolveCategory(["Food"], "Food");

        Assert.NotNull(result.Id);
        Assert.Empty(registry.NewCategories);   // not yet

        scope.Commit();

        var created = Assert.Single(registry.NewCategories);
        Assert.Equal(result.Id, created.Id);
        Assert.Equal("Food", created.Name);
        Assert.Null(created.ParentId);
        Assert.Equal(["Food"], registry.NewCategoryPaths);
    }

    [Fact]
    public void AMissingParentAndChild_AreBothCreated_TheParentFirst()
    {
        var registry = Registry();
        var scope    = registry.BeginScope();

        var result = scope.ResolveCategory(["Cars", "Fuel"], "Cars > Fuel");
        scope.Commit();

        Assert.Equal(["Cars", "Fuel"], registry.NewCategories.Select(c => c.Name));
        Assert.Equal(["Cars", "Cars > Fuel"], registry.NewCategoryPaths);
        Assert.Null(registry.NewCategories[0].ParentId);
        Assert.Equal(registry.NewCategories[0].Id, registry.NewCategories[1].ParentId);
        Assert.Equal(registry.NewCategories[1].Id, result.Id);
    }

    [Fact]
    public void AnExistingParent_WithAMissingChild_CreatesOnlyTheChild()
    {
        var cars = Cat("Cars");
        var registry = Registry([cars]);
        var scope    = registry.BeginScope();

        scope.ResolveCategory(["Cars", "Fuel"], "Cars > Fuel");
        scope.Commit();

        var created = Assert.Single(registry.NewCategories);
        Assert.Equal("Fuel", created.Name);
        Assert.Equal(cars.Id, created.ParentId);
        Assert.Equal(["Cars > Fuel"], registry.NewCategoryPaths);
    }

    [Fact]
    public void ThePathOfANewSubcategory_NamesTheParentAsItIsStored_NotAsItIsWritten()
    {
        var registry = Registry([Cat("Cars")]);
        var scope    = registry.BeginScope();

        scope.ResolveCategory(["cARS", "Fuel"], "cARS > Fuel");
        scope.Commit();

        Assert.Equal(["Cars > Fuel"], registry.NewCategoryPaths);
    }

    [Fact]
    public void ACategoryThatWasNotCommitted_IsNotKept_AndTheNextScopeCreatesItAgain()
    {
        var registry = Registry();
        var dropped  = registry.BeginScope().ResolveCategory(["Food"], "Food");

        var scope = registry.BeginScope();
        var again = scope.ResolveCategory(["Food"], "Food");
        scope.Commit();

        Assert.DoesNotContain(registry.NewCategories, c => c.Id == dropped.Id);
        Assert.Equal(again.Id, Assert.Single(registry.NewCategories).Id);
    }

    [Fact]
    public void ACommittedCategory_IsFoundByTheNextScopes_AndIsNotCreatedTwice()
    {
        var registry = Registry();
        var first = registry.BeginScope();
        var one   = first.ResolveCategory(["Cars", "Fuel"], "Cars > Fuel");
        first.Commit();

        var second = registry.BeginScope();
        var two    = second.ResolveCategory(["cars", "FUEL"], "cars > FUEL");
        second.Commit();

        Assert.Equal(one.Id, two.Id);
        Assert.Equal(2, registry.NewCategories.Count);
    }

    [Fact]
    public void TwoCategoriesOfOneScope_DoNotSeeEachOther_UntilTheCommit()
    {
        var registry = Registry();
        var scope    = registry.BeginScope();

        var one = scope.ResolveCategory(["Food"], "Food");
        var two = scope.ResolveCategory(["Food"], "Food");

        Assert.NotEqual(one.Id, two.Id);
    }

    [Fact]
    public void AnArchivedCategory_IsAnError_AndNothingIsCreated()
    {
        var registry = Registry([Cat("Old", archived: true)]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveCategory(["Old"], "Old");
        scope.Commit();

        Assert.Null(result.Id);
        Assert.Equal("A category named \"Old\" is archived: restore \"Old\" in Categories first.", result.Error);
        Assert.Empty(registry.NewCategories);
    }

    [Fact]
    public void AnArchivedSubcategory_NamesTheWholeWrittenPath_AndTheName()
    {
        var cars = Cat("Cars");
        var registry = Registry([cars, Cat("Fuel", cars.Id, archived: true)]);

        var result = registry.BeginScope().ResolveCategory(["Cars", "Fuel"], "Cars > Fuel");

        Assert.Null(result.Id);
        Assert.Equal("A category named \"Cars > Fuel\" is archived: restore \"Fuel\" in Categories first.", result.Error);
    }

    [Fact]
    public void AnArchivedParent_StopsTheResolving_BeforeTheChild()
    {
        var registry = Registry([Cat("Cars", archived: true)]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveCategory(["Cars", "Fuel"], "Cars > Fuel");
        scope.Commit();

        Assert.Equal("A category named \"Cars > Fuel\" is archived: restore \"Cars\" in Categories first.", result.Error);
        Assert.Empty(registry.NewCategories);
    }

    [Fact]
    public void WhenAnArchivedAndAnActiveCategoryHaveTheSameName_TheActiveOneIsUsed()
    {
        var active   = Cat("Food");
        var registry = Registry([Cat("Food", archived: true), active]);

        var result = registry.BeginScope().ResolveCategory(["Food"], "Food");

        Assert.Equal(active.Id, result.Id);
        Assert.Null(result.Error);
    }

    // ── Counterparties ──────────────────────────────────────────────────────────

    [Fact]
    public void AnExistingCounterparty_IsFoundByNameAndKind_WhateverTheCase()
    {
        var shop     = Party("Shop", CounterpartyKind.Payee);
        var registry = Registry(counterparties: [shop]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveCounterparty("sHOP", CounterpartyKind.Payee);
        scope.Commit();

        Assert.Equal(shop.Id, result.Id);
        Assert.Empty(registry.NewCounterparties);
    }

    [Fact]
    public void ACounterpartyOfTheOtherKind_IsNotTheSame_AndANewOneIsCreated()
    {
        var payer    = Party("Shop", CounterpartyKind.Payer);
        var registry = Registry(counterparties: [payer]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveCounterparty("Shop", CounterpartyKind.Payee);
        scope.Commit();

        var created = Assert.Single(registry.NewCounterparties);
        Assert.Equal(created.Id, result.Id);
        Assert.NotEqual(payer.Id, created.Id);
        Assert.Equal("Shop", created.Name);
        Assert.Equal(CounterpartyKind.Payee, created.Kind);
    }

    [Fact]
    public void AMissingCounterparty_IsCreated_OnlyWhenTheScopeIsCommitted_AndThenFound()
    {
        var registry = Registry();
        var first    = registry.BeginScope();

        var one = first.ResolveCounterparty("Employer", CounterpartyKind.Payer);
        Assert.Empty(registry.NewCounterparties);
        first.Commit();

        var second = registry.BeginScope();
        var two    = second.ResolveCounterparty("EMPLOYER", CounterpartyKind.Payer);
        second.Commit();

        Assert.Equal(one.Id, two.Id);
        Assert.Equal(CounterpartyKind.Payer, Assert.Single(registry.NewCounterparties).Kind);
    }

    [Theory]
    [InlineData(CounterpartyKind.Payee, "payee")]
    [InlineData(CounterpartyKind.Payer, "payer")]
    public void AnArchivedCounterparty_IsAnError_ThatNamesItsKind(CounterpartyKind kind, string noun)
    {
        var registry = Registry(counterparties: [Party("Shop", kind, archived: true)]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveCounterparty("Shop", kind);
        scope.Commit();

        Assert.Null(result.Id);
        Assert.Equal($"A {noun} named \"Shop\" is archived: restore it in Counterparties first.", result.Error);
        Assert.Empty(registry.NewCounterparties);
    }

    [Fact]
    public void WhenAnArchivedAndAnActiveCounterpartyHaveTheSameName_TheActiveOneIsUsed()
    {
        var active   = Party("Shop", CounterpartyKind.Payee);
        var registry = Registry(counterparties: [Party("Shop", CounterpartyKind.Payee, archived: true), active]);

        Assert.Equal(active.Id, registry.BeginScope().ResolveCounterparty("Shop", CounterpartyKind.Payee).Id);
    }

    // ── Tags ────────────────────────────────────────────────────────────────────

    [Fact]
    public void AnExistingTag_IsFound_WhateverTheCase_AndNothingIsCreated()
    {
        var home     = TagOf("home");
        var registry = Registry(tags: [home]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveTag("HOME");
        scope.Commit();

        Assert.Equal(home.Id, result.Id);
        Assert.Empty(registry.NewTags);
    }

    [Fact]
    public void AMissingTag_IsCreated_OnlyWhenTheScopeIsCommitted_AndThenFound()
    {
        var registry = Registry();
        var first    = registry.BeginScope();

        var one = first.ResolveTag("trip");
        Assert.Empty(registry.NewTags);
        first.Commit();

        var second = registry.BeginScope();
        var two    = second.ResolveTag("TRIP");
        second.Commit();

        Assert.Equal(one.Id, two.Id);
        Assert.Equal("trip", Assert.Single(registry.NewTags).Name);
    }

    [Fact]
    public void AnArchivedTag_IsAnError_AndNothingIsCreated()
    {
        var registry = Registry(tags: [TagOf("old", archived: true)]);
        var scope    = registry.BeginScope();

        var result = scope.ResolveTag("old");
        scope.Commit();

        Assert.Null(result.Id);
        Assert.Equal("A tag named \"old\" is archived: restore it in Tags first.", result.Error);
        Assert.Empty(registry.NewTags);
    }

    [Fact]
    public void WhenAnArchivedAndAnActiveTagHaveTheSameName_TheActiveOneIsUsed()
    {
        var active   = TagOf("home");
        var registry = Registry(tags: [TagOf("home", archived: true), active]);

        Assert.Equal(active.Id, registry.BeginScope().ResolveTag("home").Id);
    }

    // ── The data given to the registry ──────────────────────────────────────────

    [Fact]
    public void TheListsGivenToTheRegistry_AreNotChangedByIt()
    {
        var categories     = new List<Category>();
        var counterparties = new List<Counterparty>();
        var tags           = new List<Tag>();
        var registry       = Registry(categories, counterparties, tags);
        var scope          = registry.BeginScope();

        scope.ResolveCategory(["Food"], "Food");
        scope.ResolveCounterparty("Shop", CounterpartyKind.Payee);
        scope.ResolveTag("home");
        scope.Commit();

        Assert.Empty(categories);
        Assert.Empty(counterparties);
        Assert.Empty(tags);
    }
}
