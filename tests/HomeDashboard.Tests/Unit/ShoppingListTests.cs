using HomeDashboard.Configuration;
using HomeDashboard.Storage;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Shopping;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace HomeDashboard.Tests.Unit;

public sealed class ShoppingListTests : IDisposable
{
    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "homedash-shop-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = TestClock.Create().Time;
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task Add_trims_and_persists_across_instances()
    {
        using (var store = Store())
        {
            var (item, created) = await store.AddAsync(new NewShoppingItem("  Milk ", " 2 l "), _ct);

            Assert.True(created);
            Assert.Equal("Milk", item.Name);
            Assert.Equal("2 l", item.Quantity);
        }

        using var reopened = Store();
        Assert.Equal("Milk", Assert.Single(await reopened.ListAsync(_ct)).Name);
    }

    [Fact]
    public async Task Adding_the_same_name_reuses_the_entry_and_keeps_or_updates_quantity()
    {
        using var store = Store();
        var first = (await store.AddAsync(new NewShoppingItem("Mjölk", "1"), _ct)).Item;

        var again = await store.AddAsync(new NewShoppingItem("MJÖLK"), _ct);
        Assert.False(again.Created);
        Assert.Equal(first.Id, again.Item.Id);
        Assert.Equal("1", again.Item.Quantity);

        var more = await store.AddAsync(new NewShoppingItem("mjölk", "3"), _ct);
        Assert.Equal("3", more.Item.Quantity);
        Assert.Single(await store.ListAsync(_ct));
    }

    [Fact]
    public async Task Adding_a_bought_item_puts_it_back_on_the_list()
    {
        using var store = Store();
        var bread = (await store.AddAsync(new NewShoppingItem("Bread"), _ct)).Item;
        await store.SetCheckedAsync(bread.Id, isChecked: true, _ct);

        var again = await store.AddAsync(new NewShoppingItem("bread"), _ct);

        Assert.False(again.Created);
        Assert.False(again.Item.IsChecked);
    }

    [Fact]
    public async Task Check_is_idempotent_and_uncheck_restores()
    {
        using var store = Store();
        var eggs = (await store.AddAsync(new NewShoppingItem("Eggs"), _ct)).Item;

        var firstTap = await store.SetCheckedAsync(eggs.Id, isChecked: true, _ct);
        _time.Advance(TimeSpan.FromMinutes(1));
        var secondTap = await store.SetCheckedAsync(eggs.Id, isChecked: true, _ct);

        Assert.Equal(firstTap!.CheckedAt, secondTap!.CheckedAt);
        Assert.False((await store.SetCheckedAsync(eggs.Id, isChecked: false, _ct))!.IsChecked);
        Assert.Null(await store.SetCheckedAsync(Guid.NewGuid(), isChecked: true, _ct));
    }

    [Fact]
    public async Task Remove_and_clear_checked()
    {
        using var store = Store();
        var a = (await store.AddAsync(new NewShoppingItem("A"), _ct)).Item;
        var b = (await store.AddAsync(new NewShoppingItem("B"), _ct)).Item;
        var c = (await store.AddAsync(new NewShoppingItem("C"), _ct)).Item;
        await store.SetCheckedAsync(b.Id, isChecked: true, _ct);
        await store.SetCheckedAsync(c.Id, isChecked: true, _ct);

        Assert.True(await store.RemoveAsync(a.Id, _ct));
        Assert.False(await store.RemoveAsync(a.Id, _ct));
        Assert.Equal(2, await store.ClearCheckedAsync(_ct));
        Assert.Equal(0, await store.ClearCheckedAsync(_ct));
        Assert.Empty(await store.ListAsync(_ct));
    }

    [Fact]
    public async Task Checked_items_expire_but_open_items_stay()
    {
        using var store = Store();
        await store.AddAsync(new NewShoppingItem("Open"), _ct);
        var bought = (await store.AddAsync(new NewShoppingItem("Bought"), _ct)).Item;
        await store.SetCheckedAsync(bought.Id, isChecked: true, _ct);

        _time.Advance(JsonFileShoppingListStore.KeepCheckedFor + TimeSpan.FromMinutes(1));

        Assert.Equal("Open", Assert.Single(await store.ListAsync(_ct)).Name);
    }

    [Theory]
    [InlineData("", null, "name")]
    [InlineData("   ", null, "name")]
    [InlineData("Milk", "0123456789012345678901234567890", "quantity")]
    public async Task Invalid_items_are_rejected(string name, string? quantity, string field)
    {
        var item = new NewShoppingItem(name, quantity);
        using var store = Store();

        Assert.Equal([field], item.Validate().Keys);
        await Assert.ThrowsAsync<ArgumentException>(() => store.AddAsync(item, _ct));
    }

    [Fact]
    public async Task Widget_lists_open_in_added_order_then_checked_most_recent_first()
    {
        using var store = Store();
        foreach (var name in new[] { "Coffee", "Apples", "Rice", "Soap" })
        {
            await store.AddAsync(new NewShoppingItem(name), _ct);
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        var all = await store.ListAsync(_ct);
        await store.SetCheckedAsync(all.Single(i => i.Name == "Rice").Id, isChecked: true, _ct);
        _time.Advance(TimeSpan.FromSeconds(1));
        await store.SetCheckedAsync(all.Single(i => i.Name == "Coffee").Id, isChecked: true, _ct);

        var view = (ShoppingListView)await new ShoppingListProvider(store).FetchAsync(_ct);

        Assert.Equal(["Apples", "Soap"], view.Open.Select(i => i.Name));
        Assert.Equal(["Coffee", "Rice"], view.Checked.Select(i => i.Name));
    }

    [Fact]
    public async Task List_file_skips_the_write_when_nothing_changed()
    {
        var path = Path.Combine(_dataDirectory, "list.json");
        using var file = new JsonListFile<string>(path);

        var result = await file.UpdateAsync(items => ListUpdate<int>.Unchanged(items.Count), _ct);

        Assert.Equal(0, result);
        Assert.False(File.Exists(path));

        await file.UpdateAsync(items => { items.Add("x"); return ListUpdate<int>.Saved(items.Count); }, _ct);
        Assert.Equal(["x"], await file.ReadAsync(_ct));
    }

    private JsonFileShoppingListStore Store() =>
        new(Options.Create(new StorageOptions { DataDirectory = _dataDirectory }),
            new HostingEnvironment { ContentRootPath = Path.GetTempPath() }, _time);
}
