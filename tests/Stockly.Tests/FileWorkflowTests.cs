using Microsoft.EntityFrameworkCore;
using System.IO.Compression;
using System.Text;
using Stockly.Application;
using Stockly.Domain;
using Stockly.Infrastructure;
using Stockly.Desktop;
using Xunit;
namespace Stockly.Tests;

public sealed class FileWorkflowTests : IAsyncLifetime
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "StocklyTests", Guid.NewGuid().ToString("N"));
    private SqliteProductStore store = null!;
    public async Task InitializeAsync() { Directory.CreateDirectory(directory); store = new SqliteProductStore(Path.Combine(directory, "source.db")); await store.InitializeAsync(); }
    public Task DisposeAsync() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); return Task.CompletedTask; }
    private static ImportRow Row(string code, string location, int quantity) => new(2, code, "Kargaburun", "Alet / Pense", location, quantity, "Çelik", new Dictionary<string, string> { ["Cins"] = "İnce uçlu" });
    [Fact]
    public async Task Definition_editors_require_parent_and_separate_create_edit_delete()
    {
        var model = new MainWindowViewModel(store, store.InitializeAsync) { ConfirmAsync = _ => Task.FromResult(true) };
        await model.LoadCommand.ExecuteAsync(null);
        Assert.False(model.ChildCategoryEditor.CanAdd);
        model.ChildCategoryEditor.AddCommand.Execute(null); Assert.False(model.ChildCategoryEditor.IsEditing);
        model.CategoryEditor.AddCommand.Execute(null); model.CategoryEditor.Name = "El aletleri";
        await model.CategoryEditor.SaveCommand.ExecuteAsync(null);
        Assert.False(model.CategoryEditor.IsEditing);
        var root = Assert.Single(model.CategoryEditor.Items);
        model.ChildCategoryEditor.Parent = model.ChildCategoryEditor.Parents.Single(x => x.Id == root.Id);
        model.ChildCategoryEditor.AddCommand.Execute(null); model.ChildCategoryEditor.Name = "Pense";
        await model.ChildCategoryEditor.SaveCommand.ExecuteAsync(null);
        Assert.Single(model.CategoryEditor.Items);
        var child = Assert.Single(model.ChildCategoryEditor.Items); Assert.Equal(root.Id, child.ParentId);
        model.ChildCategoryEditor.Selected = child; model.ChildCategoryEditor.EditCommand.Execute(null);
        model.ChildCategoryEditor.Name = "Penseler"; await model.ChildCategoryEditor.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Penseler", Assert.Single(model.ChildCategoryEditor.Items).Name);
        model.CategoryEditor.Selected = root; await model.CategoryEditor.DeleteCommand.ExecuteAsync(null);
        Assert.Single(model.CategoryEditor.Items); Assert.Contains("taşıyın", model.CategoryEditor.Message);
        model.ChildCategoryEditor.Selected = Assert.Single(model.ChildCategoryEditor.Items);
        await model.ChildCategoryEditor.DeleteCommand.ExecuteAsync(null); Assert.Empty(model.ChildCategoryEditor.Items);
        Assert.False(model.ChildLocationEditor.CanAdd);
        model.LocationEditor.AddCommand.Execute(null); model.LocationEditor.Name = "Atölye"; await model.LocationEditor.SaveCommand.ExecuteAsync(null);
        model.ChildLocationEditor.Parent = Assert.Single(model.ChildLocationEditor.Parents);
        model.ChildLocationEditor.AddCommand.Execute(null); model.ChildLocationEditor.Name = "Dolap"; await model.ChildLocationEditor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Assert.Single(model.LocationEditor.Items).Id, Assert.Single(model.ChildLocationEditor.Items).ParentId);
    }
    [Fact]
    public async Task Missing_table_in_otherwise_valid_backup_cannot_replace_live_data()
    {
        await store.AddAsync(Product.Create("Korunacak"));
        var path = Path.Combine(directory, "schema.stocklybackup"); await store.BackupAsync(path);
        var copy = Path.Combine(directory, "copy.db");
        using (var zip = ZipFile.OpenRead(path)) zip.GetEntry("database.db")!.ExtractToFile(copy);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={copy};Pooling=False"))
        {
            await db.OpenAsync(); using var command = db.CreateCommand(); command.CommandText = "DROP TABLE Movements"; await command.ExecuteNonQueryAsync();
        }
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            System.Text.Json.Nodes.JsonNode manifest;
            using (var reader = new StreamReader(zip.GetEntry("manifest.json")!.Open())) manifest = System.Text.Json.Nodes.JsonNode.Parse(reader.ReadToEnd())!;
            manifest["Sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(copy)));
            zip.GetEntry("database.db")!.Delete(); zip.CreateEntryFromFile(copy, "database.db");
            zip.GetEntry("manifest.json")!.Delete(); using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()); writer.Write(manifest.ToJsonString());
        }
        await Assert.ThrowsAsync<ArgumentException>(() => store.RestoreAsync(path));
        Assert.Equal("Korunacak", Assert.Single((await store.GetSnapshotAsync()).Products).Name);
    }
    [Fact]
    public async Task File_commands_cover_cancel_export_backup_restore_and_import()
    {
        await store.ImportAsync([Row("P001", "", 2)]);
        var model = new MainWindowViewModel(store, store.InitializeAsync);
        await model.LoadCommand.ExecuteAsync(null);
        model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(null);
        await model.BackupCommand.ExecuteAsync(null); await model.ExportCommand.ExecuteAsync(null); await model.RestoreCommand.ExecuteAsync(null);
        Assert.Single((await store.GetSnapshotAsync()).Products);
        var backup = Path.Combine(directory, "ui.stocklybackup");
        model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(backup);
        await model.BackupCommand.ExecuteAsync(null); Assert.True(File.Exists(backup));
        var export = Path.Combine(directory, "ui.xlsx");
        model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(export);
        await model.ExportCommand.ExecuteAsync(null); Assert.True(File.Exists(export));
        var other = new SqliteProductStore(Path.Combine(directory, "ui-other.db")); await other.InitializeAsync();
        var target = new MainWindowViewModel(other, other.InitializeAsync) { ConfirmAsync = _ => Task.FromResult(true) };
        await target.LoadCommand.ExecuteAsync(null);
        target.ChooseFileAsync = (_, _) => Task.FromResult<string?>(export);
        await target.PreviewImportCommand.ExecuteAsync(null); Assert.True(target.CanImport);
        await target.ImportCommand.ExecuteAsync(null); Assert.False(target.CanImport); Assert.Single(target.Products);
        await other.AddAsync(Product.Create("Fazlalık"));
        target.ChooseFileAsync = (_, _) => Task.FromResult<string?>(backup); target.RestoreChoiceAsync = () => Task.FromResult(2);
        await target.RestoreCommand.ExecuteAsync(null);
        Assert.Single(target.Products); Assert.Equal(2, target.Products[0].Quantity);
    }
    [Fact]
    public async Task Close_cancel_discard_and_saved_product_have_correct_dirty_state()
    {
        await store.AddAsync(Product.Create("Pense"));
        var model = new MainWindowViewModel(store, store.InitializeAsync);
        await model.LoadCommand.ExecuteAsync(null); model.SelectedProduct = Assert.Single(model.Products);
        Assert.False(model.HasUnsavedChanges); Assert.True(await model.RequestCloseAsync());
        model.Note = "Taslak"; Assert.True(model.HasUnsavedChanges);
        model.ConfirmAsync = _ => Task.FromResult(false);
        Assert.False(await model.RequestCloseAsync());
        await model.DiscardDraftCommand.ExecuteAsync(null); Assert.Equal("Taslak", model.Note);
        model.ConfirmAsync = _ => Task.FromResult(true);
        await model.DiscardDraftCommand.ExecuteAsync(null); Assert.False(model.HasUnsavedChanges);
        model.Note = "Kaydedilmiş"; await model.AddCommand.ExecuteAsync(null);
        Assert.False(model.HasUnsavedChanges); Assert.True(await model.RequestCloseAsync());
        model.IsBusy = true; Assert.False(await model.RequestCloseAsync());
    }
    [Fact]
    public async Task Archive_and_restore_do_not_silently_discard_drafts()
    {
        await store.AddAsync(Product.Create("Pense"));
        var backup = Path.Combine(directory, "before.stocklybackup"); await store.BackupAsync(backup);
        var model = new MainWindowViewModel(store, store.InitializeAsync);
        await model.LoadCommand.ExecuteAsync(null); model.SelectedProduct = Assert.Single(model.Products);
        model.Note = "Taslak"; await model.ArchiveCommand.ExecuteAsync(null);
        Assert.False(Assert.Single((await store.GetSnapshotAsync()).Products).IsArchived);
        model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(backup);
        model.ConfirmAsync = _ => Task.FromResult(false);
        model.RestoreChoiceAsync = () => throw new Exception("Taslak reddedildiğinde geri yükleme başlamamalı.");
        await model.RestoreCommand.ExecuteAsync(null);
        Assert.Equal("Taslak", model.Note); Assert.True(model.HasUnsavedChanges);
    }
    [Fact]
    public async Task Five_thousand_products_can_be_loaded_and_filtered()
    {
        await using (var db = new InventoryDbContext(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<InventoryDbContext>().UseSqlite($"Data Source={Path.Combine(directory, "source.db")}").Options))
        {
            var products = Enumerable.Range(0, 5000).Select(i => Product.Create($"Alet {i:D5}")).ToList();
            db.Products.AddRange(products);
            db.Balances.AddRange(products.Select(p => new StockBalance { ProductId = p.Id, LocationId = Location.UnspecifiedId, Quantity = 2 }));
            await db.SaveChangesAsync();
        }
        var model = new MainWindowViewModel(store, store.InitializeAsync);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        await model.LoadCommand.ExecuteAsync(null);
        var load = timer.ElapsedMilliseconds;
        Assert.Equal(12, model.Products.Count); Assert.StartsWith("5000 ürün", model.PageSummary);
        model.NextPageCommand.Execute(null); Assert.Equal(2, model.Page); Assert.Equal(12, model.Products.Count);
        timer.Restart(); model.Search = "Alet 04999";
        Assert.Single(model.Products); Assert.Equal(2, model.Products[0].Quantity);
        var output = Environment.GetEnvironmentVariable("STOCKLY_PERF_REPORT");
        if (output is not null) await File.WriteAllTextAsync(output, $"5000 ürün: yükleme {load} ms, arama {timer.ElapsedMilliseconds} ms");
    }
    [Fact]
    public async Task Editor_drafts_survive_search_navigation_and_stock_updates()
    {
        await store.AddAsync(Product.Create("Pense")); await store.AddAsync(Product.Create("Çekiç"));
        var model = new MainWindowViewModel(store, store.InitializeAsync);
        await model.LoadCommand.ExecuteAsync(null);
        var id = model.Products.Single(x => x.Name == "Pense").Id;
        model.SelectedProduct = model.Products.Single(x => x.Id == id);
        model.Note = "Kaydedilmemiş not";
        model.Search = "Pense";
        Assert.Equal("Kaydedilmemiş not", model.Note);
        model.Search = "";
        model.SelectedProduct = model.Products.Single(x => x.Name == "Çekiç");
        model.SelectedProduct = model.Products.Single(x => x.Id == id);
        Assert.Equal("Kaydedilmemiş not", model.Note);
        model.QuantityText = "3"; await model.MoveStockCommand.ExecuteAsync(null);
        Assert.Equal("Kaydedilmemiş not", model.Note);
        Assert.Null((await store.GetSnapshotAsync()).Products.Single(x => x.Id == id).Note);
        await model.AddCommand.ExecuteAsync(null);
        model.SelectedProduct = model.Products.Single(x => x.Id == id);
        Assert.Equal("Kaydedilmemiş not", model.Note);
        Assert.Equal("Kaydedilmemiş not", (await store.GetSnapshotAsync()).Products.Single(x => x.Id == id).Note);
    }
    [Fact]
    public async Task Inline_attribute_creation_preserves_unsaved_product_fields()
    {
        var model = new MainWindowViewModel(store, store.InitializeAsync); await model.LoadCommand.ExecuteAsync(null);
        model.ProductName = "Yeni pense"; model.Note = "Taslak"; model.NewAttributeName = "Malzeme"; model.NewAttributeValue = "Çelik";
        await model.CreateAndAttachAttributeCommand.ExecuteAsync(null);
        Assert.Equal("Yeni pense", model.ProductName); Assert.Equal("Taslak", model.Note);
        Assert.Equal("Malzeme", Assert.Single(model.ProductAttributes).Name);
        model.ProductAttributes[0].Value = "Çelik"; await model.AddCommand.ExecuteAsync(null);
        var state = await store.GetSnapshotAsync(); Assert.Equal("Yeni pense", Assert.Single(state.Products).Name); Assert.Equal("Çelik", Assert.Single(state.Values).Value);
    }
    [Fact]
    public async Task Restore_can_initialize_a_new_computer_without_existing_database()
    {
        await store.ImportAsync([Row("P001", "", 1)]);
        var path = Path.Combine(directory, "first.stocklybackup"); await store.BackupAsync(path);
        var target = new SqliteProductStore(Path.Combine(directory, "new-computer", "data.db"));
        await target.RestoreAsync(path); Assert.Equal("P001", Assert.Single((await target.GetSnapshotAsync()).Products).Code);
    }
    [Fact]
    public async Task Backup_restores_complete_inventory_and_replaces_existing_data()
    {
        await store.ImportAsync([Row("P001", "Atölye / Raf", 3)]);
        var path = Path.Combine(directory, "full.stocklybackup"); await store.BackupAsync(path);
        var other = new SqliteProductStore(Path.Combine(directory, "other.db")); await other.InitializeAsync(); await other.AddAsync(Product.Create("Silinecek"));
        await other.RestoreAsync(path);
        var state = await other.GetSnapshotAsync();
        Assert.Equal("P001", Assert.Single(state.Products).Code); Assert.Equal(3, Assert.Single(state.Balances).Quantity);
        Assert.Equal(2, state.Categories.Count); Assert.Equal(3, state.Locations.Count); Assert.Single(state.Values); Assert.Single(state.Movements);
    }
    [Fact]
    public async Task Corrupted_backup_leaves_live_inventory_unchanged()
    {
        await store.AddAsync(Product.Create("Korunacak"));
        var path = Path.Combine(directory, "bad.stocklybackup"); await store.BackupAsync(path);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            zip.GetEntry("database.db")!.Delete(); using var writer = new StreamWriter(zip.CreateEntry("database.db").Open()); writer.Write("broken");
        }
        await Assert.ThrowsAsync<ArgumentException>(() => store.RestoreAsync(path));
        Assert.Equal("Korunacak", Assert.Single((await store.GetSnapshotAsync()).Products).Name);
    }
    [Fact]
    public async Task Import_conflicts_do_not_create_any_definitions_or_products()
    {
        await store.ImportAsync([Row("P001", "Raf", 1)]);
        var before = await store.GetSnapshotAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => store.ImportAsync([Row("P002", "Yeni raf", 1), Row("P001", "Başka raf", 3)]));
        var after = await store.GetSnapshotAsync();
        Assert.Equal(before.Products.Count, after.Products.Count); Assert.Equal(before.Locations.Count, after.Locations.Count);
    }
    [Fact]
    public async Task Same_code_in_two_locations_creates_one_product()
    {
        await store.ImportAsync([Row("P001", "A", 2), Row("P001", "B", 3)]);
        var state = await store.GetSnapshotAsync(); Assert.Single(state.Products); Assert.Equal(5, state.Balances.Sum(x => x.Quantity)); Assert.Equal(2, state.Movements.Count);
    }
    [Fact]
    public async Task Duplicate_product_location_is_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => store.ImportAsync([Row("P001", "A / B", 2), Row("P001", "A/B", 3)]));
        Assert.Empty((await store.GetSnapshotAsync()).Products);
    }
    [Theory]
    [InlineData("csv")]
    [InlineData("xlsx")]
    public async Task Export_can_be_previewed_and_imported_into_empty_database(string format)
    {
        await store.ImportAsync([Row("P001", "Atölye / Raf", 2), Row("P001", "Dolap", 4)]);
        var state = await store.GetSnapshotAsync(); var path = Path.Combine(directory, "export." + format);
        await store.ExportAsync(path, state.Products.Select(x => x.Id).ToArray());
        var other = new SqliteProductStore(Path.Combine(directory, "other.db")); await other.InitializeAsync();
        var preview = await other.PreviewImportAsync(path); Assert.Empty(preview.Errors); Assert.Equal(2, preview.Rows.Count); Assert.Contains(preview.Additions, x => x.StartsWith("Nitelik:"));
        await other.ImportAsync(preview.Rows);
        var imported = await other.GetSnapshotAsync(); Assert.Single(imported.Products); Assert.Equal(6, imported.Balances.Sum(x => x.Quantity)); Assert.Equal("İnce uçlu", Assert.Single(imported.Values).Value);
        Assert.NotEmpty((await store.PreviewImportAsync(path)).Errors);
    }
    [Fact]
    public async Task Pdf_export_creates_pdf_with_turkish_content()
    {
        await store.ImportAsync([Row("P001", "Atölye", 1)]);
        var path = Path.Combine(directory, "report.pdf"); var state = await store.GetSnapshotAsync();
        await store.ExportAsync(path, state.Products.Select(x => x.Id).ToArray());
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString((await File.ReadAllBytesAsync(path)).Take(5).ToArray()));
    }
    [Fact]
    public async Task Preview_with_any_invalid_quantity_has_errors_and_no_writes()
    {
        var path = Path.Combine(directory, "input.csv");
        await File.WriteAllTextAsync(path, "Kod;Ad;Kategori;Konum;Adet;Not\nP001;Pense;Alet;;2;\nP002;Çekiç;Alet;;-1;\n");
        var preview = await store.PreviewImportAsync(path); Assert.NotEmpty(preview.Errors); Assert.Empty((await store.GetSnapshotAsync()).Products);
    }
    [Fact]
    public async Task View_model_keeps_selected_product_and_refreshes_amount_after_stock_change()
    {
        await store.ImportAsync([Row("P001", "", 0)]);
        var model = new MainWindowViewModel(store, store.InitializeAsync); await model.LoadCommand.ExecuteAsync(null);
        model.SelectedProduct = Assert.Single(model.Products); model.QuantityText = "5";
        await model.MoveStockCommand.ExecuteAsync(null);
        Assert.NotNull(model.SelectedProduct); Assert.Equal(5, model.SelectedProduct.Quantity); Assert.Equal(5, Assert.Single(model.Balances).Quantity);
        model.Search = "ince uçlu"; Assert.Single(model.Products);
        model.Search = "olmayan"; Assert.Empty(model.Products);
    }
    [Fact]
    public async Task Legacy_templates_do_not_add_fields_and_existing_product_values_survive()
    {
        var parent = await store.CreateCategoryAsync("Alet", null); var child = await store.CreateCategoryAsync("Pense", parent);
        var attribute = await store.CreateAttributeAsync("Cins"); await store.SetTemplateAsync(parent, attribute);
        await store.SaveProductAsync(Guid.Empty, "Kargaburun", null, child, new Dictionary<Guid, string> { [attribute] = "Uzun" });
        var model = new MainWindowViewModel(store, store.InitializeAsync); await model.LoadCommand.ExecuteAsync(null); model.SelectedProduct = Assert.Single(model.Products);
        Assert.Equal("Uzun", Assert.Single(model.ProductAttributes).Value);
        model.SelectedCategory = model.Categories.First(x => x.Id is null); Assert.Equal("Uzun", Assert.Single(model.ProductAttributes).Value);
        model.NewProductCommand.Execute(null); model.SelectedCategory = model.Categories.Single(x => x.Id == child);
        Assert.Empty(model.ProductAttributes);
    }
}
