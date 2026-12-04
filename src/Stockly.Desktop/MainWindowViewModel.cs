using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stockly.Application;
using Stockly.Domain;

namespace Stockly.Desktop;

public sealed record Choice(Guid? Id, string Name)
{
    public override string ToString() => Name;
}
public sealed record ProductRow(Guid Id, string Name, string Code, string Category, long Quantity, bool Archived)
{
    public string Summary => $"{Category} • {Quantity} adet";
}
public sealed partial class AttributeRow(Guid id, string name, string value) : ObservableObject
{
    public Guid Id { get; } = id;
    public string Name { get; } = name;
    [ObservableProperty] private string value = value;
}
public sealed record BalanceRow(string Location, int Quantity);
public sealed record MovementRow(string Description);

public partial class MainWindowViewModel(IInventoryStore store, Func<CancellationToken, Task> initialize) : ObservableObject
{
    private InventorySnapshot? snapshot;
    private sealed record EditorDraft(string Name, string? Note, Guid? Category, Dictionary<Guid, string> Values);
    private readonly Dictionary<Guid, EditorDraft> drafts = [];
    private bool rebuildingSelection;
    private void RememberDraft(Guid id)
    {
        var draft = CaptureDraft();
        if (IsChanged(id, draft)) drafts[id] = draft;
        else drafts.Remove(id);
    }
    private EditorDraft CaptureDraft() => new(ProductName, Note, SelectedCategory?.Id, ProductAttributes.ToDictionary(x => x.Id, x => x.Value));
    private bool IsChanged(Guid id, EditorDraft draft)
    {
        var saved = snapshot?.Products.FirstOrDefault(x => x.Id == id);
        if (draft.Name != (saved?.Name ?? "") || (draft.Note ?? "") != (saved?.Note ?? "") || draft.Category != saved?.CategoryId) return true;
        var values = snapshot?.Values.Where(x => x.ProductId == id).ToDictionary(x => x.AttributeId, x => x.Value) ?? [];
        return values.Any(x => !draft.Values.TryGetValue(x.Key, out var value) || value != x.Value)
            || draft.Values.Any(x => !values.ContainsKey(x.Key) && !string.IsNullOrEmpty(x.Value));
    }
    public bool HasUnsavedChanges => IsChanged(SelectedProduct?.Id ?? Guid.Empty, CaptureDraft())
        || drafts.Any(x => x.Key != (SelectedProduct?.Id ?? Guid.Empty) && IsChanged(x.Key, x.Value));
    public async Task<bool> RequestCloseAsync()
    {
        if (IsBusy) { Status = "İşlem sürüyor. Tamamlandıktan sonra pencereyi kapatabilirsiniz."; return false; }
        return !HasUnsavedChanges || await ConfirmAsync("Kaydedilmemiş ürün değişiklikleri var. Kaydetmeden çıkılsın mı?");
    }
    [RelayCommand]
    private Task DiscardDraftAsync() => ExecuteAsync(async () =>
    {
        if (!await ConfirmAsync("Bu ürün formundaki kaydedilmemiş değişiklikler geri alınsın mı?")) return;
        drafts.Remove(SelectedProduct?.Id ?? Guid.Empty);
        OnSelectedProductChanged(SelectedProduct);
        Status = "Ürün formu kayıtlı haline döndürüldü.";
    });
    partial void OnSelectedProductChanging(ProductRow? oldValue, ProductRow? newValue)
    {
        if (!rebuildingSelection && snapshot is not null) RememberDraft(oldValue?.Id ?? Guid.Empty);
    }

    public Func<string, bool, Task<string?>> ChooseFileAsync { get; set; } = (_, _) => Task.FromResult<string?>(null);
    public Func<Task<int>> RestoreChoiceAsync { get; set; } = () => Task.FromResult(0);
    private ImportPreview? importPreview;
    [ObservableProperty] private string importSummary = "Henüz dosya seçilmedi.";
    [ObservableProperty] private bool canImport;
    [ObservableProperty] private bool showWelcome;
    public bool ShowWorkspace => !ShowWelcome;
    partial void OnShowWelcomeChanged(bool value) { OnPropertyChanged(nameof(ShowWorkspace)); OnPropertyChanged(nameof(NeedsRecovery)); }
    public string[] ExportFormats { get; } = ["csv", "xlsx", "pdf"];
    [ObservableProperty] private string exportFormat = "xlsx";
    [ObservableProperty] private string templateFormat = "xlsx";
    private bool refreshing;
    public ObservableCollection<ProductRow> Products { get; } = [];
    public ObservableCollection<Choice> Categories { get; } = [];
    public ObservableCollection<Choice> CategoryFilters { get; } = [];
    public ObservableCollection<Choice> Locations { get; } = [];
    public ObservableCollection<Choice> ParentLocations { get; } = [];
    public ObservableCollection<Choice> LocationFilters { get; } = [];
    public ObservableCollection<Choice> Attributes { get; } = [];
    public ObservableCollection<AttributeRow> ProductAttributes { get; } = [];
    public ObservableCollection<BalanceRow> Balances { get; } = [];
    public ObservableCollection<MovementRow> Movements { get; } = [];
    public string[] Operations { get; } = ["Ekle", "Azalt", "Taşı", "Sayımı düzelt"];
    public Func<string, Task<bool>> ConfirmAsync { get; set; } = _ => Task.FromResult(false);
    [ObservableProperty] private string productName = "";
    [ObservableProperty] private string? note;
    [ObservableProperty] private string status = "Veriler yükleniyor…";
    [ObservableProperty] private bool isReady;
    [ObservableProperty] private bool isBusy;
    public bool CanInteract => IsReady && !IsBusy;
    public bool NeedsRecovery => !IsReady && !ShowWelcome;
    partial void OnIsReadyChanged(bool value) { OnPropertyChanged(nameof(CanInteract)); OnPropertyChanged(nameof(NeedsRecovery)); }
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanInteract));
    [ObservableProperty] private ProductRow? selectedProduct;
    [ObservableProperty] private Choice? selectedCategory;
    [ObservableProperty] private Choice? selectedAttribute;
    [ObservableProperty] private string search = "";
    [ObservableProperty] private bool showArchive;
    [ObservableProperty] private Choice? filterCategory;
    [ObservableProperty] private Choice? filterLocation;
    [ObservableProperty] private Choice? editingCategory;
    [ObservableProperty] private Choice? editingLocation;
    [ObservableProperty] private Choice? editingAttribute;
    partial void OnEditingCategoryChanged(Choice? value)
    {
        var item = snapshot?.Categories.FirstOrDefault(x => x.Id == value?.Id);
        CategoryName = item?.Name ?? ""; ParentCategory = Categories.FirstOrDefault(x => x.Id == item?.ParentId);
    }
    partial void OnEditingLocationChanged(Choice? value)
    {
        var item = snapshot?.Locations.FirstOrDefault(x => x.Id == value?.Id);
        LocationName = item?.Name ?? ""; ParentLocation = ParentLocations.FirstOrDefault(x => x.Id == item?.ParentId);
    }
    partial void OnEditingAttributeChanged(Choice? value) => AttributeName = value?.Name ?? "";
    [ObservableProperty] private string categoryName = "";
    [ObservableProperty] private Choice? parentCategory;
    [ObservableProperty] private string locationName = "";
    [ObservableProperty] private Choice? parentLocation;
    [ObservableProperty] private string newAttributeName = "";
    [ObservableProperty] private string attributeName = "";
    [ObservableProperty] private Choice? templateCategory;
    [ObservableProperty] private Choice? templateAttribute;
    [ObservableProperty] private string templateSummary = "";
    [ObservableProperty] private Choice? stockLocation;
    [ObservableProperty] private Choice? destinationLocation;
    [ObservableProperty] private int operationIndex;
    [ObservableProperty] private string quantityText = "1";
    [ObservableProperty] private string? movementNote;
    [ObservableProperty] private string detailTitle = "Yeni ürün";
    public bool HasSelectedProduct => SelectedProduct is not null;
    public bool IsActiveSelection => SelectedProduct is { Archived: false };
    public bool IsArchivedSelection => SelectedProduct is { Archived: true };
    public bool CanEditProduct => SelectedProduct?.Archived != true;
    public bool IsTransfer => OperationIndex == 2;
    partial void OnOperationIndexChanged(int value) => OnPropertyChanged(nameof(IsTransfer));
    partial void OnSearchChanged(string value) => ApplyFilter();
    partial void OnShowArchiveChanged(bool value) => ApplyFilter();
    partial void OnFilterCategoryChanged(Choice? value) => ApplyFilter();
    partial void OnFilterLocationChanged(Choice? value) => ApplyFilter();
    partial void OnSelectedCategoryChanged(Choice? value) => AddTemplateFields();
    partial void OnTemplateCategoryChanged(Choice? value) => UpdateTemplateSummary();
    partial void OnSelectedProductChanged(ProductRow? value)
    {
        if (rebuildingSelection) return;
        OnPropertyChanged(nameof(HasSelectedProduct));
        OnPropertyChanged(nameof(IsActiveSelection));
        OnPropertyChanged(nameof(IsArchivedSelection));
        OnPropertyChanged(nameof(CanEditProduct));
        var product = snapshot?.Products.FirstOrDefault(x => x.Id == value?.Id);
        ProductName = product?.Name ?? "";
        Note = product?.Note;
        ProductAttributes.Clear();
        SelectedCategory = Categories.FirstOrDefault(x => x.Id == product?.CategoryId);
        if (product is not null && snapshot is not null)
            foreach (var item in snapshot.Values.Where(x => x.ProductId == product.Id))
                ProductAttributes.Add(new AttributeRow(item.AttributeId, snapshot.Attributes.Single(x => x.Id == item.AttributeId).Name, item.Value));
        // Reconcile after adding saved values to avoid duplicate inherited fields.
        var duplicates = ProductAttributes.GroupBy(x => x.Id).Where(x => x.Count() > 1).ToList();
        foreach (var group in duplicates) foreach (var row in group.Take(group.Count() - 1).ToList()) ProductAttributes.Remove(row);
        if (drafts.TryGetValue(value?.Id ?? Guid.Empty, out var draft))
        {
            ProductName = draft.Name; Note = draft.Note;
            SelectedCategory = Categories.FirstOrDefault(x => x.Id == draft.Category);
            ProductAttributes.Clear();
            foreach (var pair in draft.Values)
            {
                var definition = snapshot?.Attributes.FirstOrDefault(x => x.Id == pair.Key);
                if (definition is not null) ProductAttributes.Add(new(pair.Key, definition.Name, pair.Value));
            }
        }
        AddTemplateFields();
        DetailTitle = product is null ? "Yeni ürün" : $"{product.Name} • {product.Code}";
        RefreshDetails();
    }
    private string CategoryPath(Guid? id) => id is null ? "Kategorisiz" : BuildPath(id.Value, snapshot!.Categories.Select(x => (x.Id, x.Name, x.ParentId)));
    private string LocationPath(Guid id) => BuildPath(id, snapshot!.Locations.Select(x => (x.Id, x.Name, x.ParentId)));
    private static string BuildPath(Guid id, IEnumerable<(Guid Id, string Name, Guid? ParentId)> nodes)
    {
        var map = nodes.ToDictionary(x => x.Id);
        var parts = new List<string>(); var seen = new HashSet<Guid>(); Guid? current = id;
        while (current.HasValue && map.TryGetValue(current.Value, out var node) && seen.Add(current.Value)) { parts.Add(node.Name); current = node.ParentId; }
        parts.Reverse(); return string.Join(" / ", parts);
    }
    private HashSet<Guid> CategoryAncestors(Guid? id)
    {
        var result = new HashSet<Guid>();
        while (id.HasValue && result.Add(id.Value)) id = snapshot?.Categories.FirstOrDefault(x => x.Id == id)?.ParentId;
        return result;
    }
    private void AddTemplateFields()
    {
        if (snapshot is null) return;
        var ancestors = CategoryAncestors(SelectedCategory?.Id);
        foreach (var id in snapshot.Templates.Where(x => ancestors.Contains(x.CategoryId)).Select(x => x.AttributeId).Distinct())
            if (ProductAttributes.All(x => x.Id != id)) ProductAttributes.Add(new AttributeRow(id, snapshot.Attributes.Single(x => x.Id == id).Name, ""));
    }
    private void UpdateTemplateSummary()
    {
        if (snapshot is null) return;
        var ancestors = CategoryAncestors(TemplateCategory?.Id);
        var ids = snapshot.Templates.Where(x => ancestors.Contains(x.CategoryId)).Select(x => x.AttributeId).ToHashSet();
        TemplateSummary = "Şablondaki nitelikler (üst kategoriler dahil): " + string.Join(", ", snapshot.Attributes.Where(x => ids.Contains(x.Id)).Select(x => x.Name));
    }
    private void RefreshDetails()
    {
        Balances.Clear(); Movements.Clear();
        if (snapshot is null || SelectedProduct is null) return;
        foreach (var balance in snapshot.Balances.Where(x => x.ProductId == SelectedProduct.Id)) Balances.Add(new(LocationPath(balance.LocationId), balance.Quantity));
        foreach (var movement in snapshot.Movements.Where(x => x.ProductId == SelectedProduct.Id))
            Movements.Add(new($"{movement.CreatedUtc.ToLocalTime():dd.MM.yyyy HH:mm} • {Operations[(int)movement.Operation]} • {movement.Quantity} adet\n{LocationPath(movement.LocationId)}{(movement.DestinationId.HasValue ? " → " + LocationPath(movement.DestinationId.Value) : "")} • {movement.PreviousQuantity} → {movement.ResultQuantity}\n{movement.Note}"));
    }
    private void ApplyFilter()
    {
        if (snapshot is null || refreshing) return;
        var previous = SelectedProduct?.Id;
        var categoryId = FilterCategory?.Id;
        var locationIds = new HashSet<Guid>();
        if (FilterLocation?.Id is Guid locationId)
        {
            locationIds.Add(locationId);
            bool changed;
            do { changed = false; foreach (var location in snapshot.Locations) if (location.ParentId.HasValue && locationIds.Contains(location.ParentId.Value)) changed |= locationIds.Add(location.Id); } while (changed);
        }
        var balancesByProduct = snapshot.Balances.ToLookup(x => x.ProductId);
        var valuesByProduct = snapshot.Values.ToLookup(x => x.ProductId);
        var attributeNames = snapshot.Attributes.ToDictionary(x => x.Id, x => x.Name);
        var query = snapshot.Products.Where(x => x.IsArchived == ShowArchive);
        if (categoryId == Guid.Empty) query = query.Where(x => x.CategoryId is null);
        else if (categoryId.HasValue) query = query.Where(x => CategoryAncestors(x.CategoryId).Contains(categoryId.Value));
        if (locationIds.Count > 0) query = query.Where(x => balancesByProduct[x.Id].Any(b => b.Quantity > 0 && locationIds.Contains(b.LocationId)));
        if (!string.IsNullOrWhiteSpace(Search))
        {
            bool Contains(string? text) => CultureInfo.GetCultureInfo("tr-TR").CompareInfo.IndexOf(text ?? "", Search.Trim(), CompareOptions.IgnoreCase) >= 0;
            query = query.Where(x => Contains(x.Name) || Contains(x.Code) || Contains(x.Note) || valuesByProduct[x.Id].Any(v => Contains(v.Value) || Contains(attributeNames.GetValueOrDefault(v.AttributeId))));
        }
        RememberDraft(previous ?? Guid.Empty);
        rebuildingSelection = true;
        SelectedProduct = null;
        Products.Clear();
        foreach (var product in query) Products.Add(new(product.Id, product.Name, product.Code, CategoryPath(product.CategoryId), balancesByProduct[product.Id].Sum(x => (long)x.Quantity), product.IsArchived));
        SelectedProduct = Products.FirstOrDefault(x => x.Id == previous);
        rebuildingSelection = false;
        OnSelectedProductChanged(SelectedProduct);
    }
    private async Task RefreshAsync(CancellationToken ct)
    {
        var editorId = SelectedProduct?.Id ?? Guid.Empty;
        if (snapshot is not null) RememberDraft(editorId);
        snapshot = await store.GetSnapshotAsync(ct);
        refreshing = true;
        var categoryId = SelectedCategory?.Id;
        var templateCategoryId = TemplateCategory?.Id;
        var templateAttributeId = TemplateAttribute?.Id;
        var editingCategoryId = EditingCategory?.Id;
        var editingLocationId = EditingLocation?.Id;
        var editingAttributeId = EditingAttribute?.Id;
        var parentCategoryId = ParentCategory?.Id;
        var parentLocationId = ParentLocation?.Id;
        var filterId = FilterCategory?.Id;
        Categories.Clear(); Categories.Add(new(null, "Kategorisiz / Üst kategori yok"));
        foreach (var category in snapshot.Categories.OrderBy(x => CategoryPath(x.Id))) Categories.Add(new(category.Id, CategoryPath(category.Id)));
        SelectedCategory = Categories.FirstOrDefault(x => x.Id == categoryId);
        CategoryFilters.Clear(); CategoryFilters.Add(new(null, "Tüm kategoriler")); CategoryFilters.Add(new(Guid.Empty, "Kategorisiz"));
        foreach (var choice in Categories.Where(x => x.Id.HasValue)) CategoryFilters.Add(choice);
        FilterCategory = CategoryFilters.FirstOrDefault(x => x.Id == filterId);
        var stockId = StockLocation?.Id;
        var locationFilterId = FilterLocation?.Id;
        var destinationId = DestinationLocation?.Id;
        Locations.Clear(); ParentLocations.Clear(); LocationFilters.Clear();
        ParentLocations.Add(new(null, "Üst konum yok")); LocationFilters.Add(new(null, "Tüm konumlar"));
        foreach (var location in snapshot.Locations.OrderBy(x => LocationPath(x.Id)))
        {
            var choice = new Choice(location.Id, LocationPath(location.Id)); Locations.Add(choice); LocationFilters.Add(choice);
            if (location.Id != Location.UnspecifiedId) ParentLocations.Add(choice);
        }
        StockLocation = Locations.FirstOrDefault(x => x.Id == stockId) ?? Locations.First(x => x.Id == Location.UnspecifiedId);
        DestinationLocation = Locations.FirstOrDefault(x => x.Id == destinationId) ?? Locations.FirstOrDefault();
        FilterLocation = LocationFilters.FirstOrDefault(x => x.Id == locationFilterId) ?? LocationFilters.First();
        Attributes.Clear(); foreach (var attribute in snapshot.Attributes) Attributes.Add(new(attribute.Id, attribute.Name));
        TemplateCategory = Categories.FirstOrDefault(x => x.Id == templateCategoryId);
        TemplateAttribute = Attributes.FirstOrDefault(x => x.Id == templateAttributeId);
        EditingCategory = Categories.FirstOrDefault(x => x.Id == editingCategoryId);
        EditingLocation = Locations.FirstOrDefault(x => x.Id == editingLocationId);
        EditingAttribute = Attributes.FirstOrDefault(x => x.Id == editingAttributeId);
        ParentCategory = Categories.FirstOrDefault(x => x.Id == parentCategoryId);
        ParentLocation = ParentLocations.FirstOrDefault(x => x.Id == parentLocationId);
        refreshing = false;
        OnSelectedProductChanged(SelectedProduct);
        ApplyFilter(); UpdateTemplateSummary();
    }
    private async Task ExecuteAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await action(); }
        catch (ArgumentException exception) { Status = exception.Message; }
        catch (FluentValidation.ValidationException exception) { Status = string.Join("\n", exception.Errors.Select(x => x.ErrorMessage)); }
        catch (OverflowException) { Status = "Adet desteklenen sınırı aşıyor."; }
        catch (Exception exception) { Serilog.Log.Error(exception, "Envanter işlemi başarısız"); Status = "İşlem tamamlanamadı. Veriler yenilenmedi; tekrar deneyebilirsiniz."; }
        finally { IsBusy = false; }
    }
    [RelayCommand] private Task LoadAsync(CancellationToken ct) => ExecuteAsync(async () => { if (ShowWelcome) { IsReady = true; Status = "Başlamak için bir yöntem seçin."; return; } await initialize(ct); await RefreshAsync(ct); IsReady = true; Status = "Envanter hazır."; });
    [RelayCommand] private Task StartNewAsync(CancellationToken ct) => ExecuteAsync(async () => { await initialize(ct); await RefreshAsync(ct); ShowWelcome = false; IsReady = true; Status = "Boş envanter hazır. Ürün ekleyebilir veya Veri dosyaları bölümünden içe aktarabilirsiniz."; });
    private IInventoryFiles Files => (IInventoryFiles)store;
    [RelayCommand]
    private Task BackupAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        var path = await ChooseFileAsync("stocklybackup", true); if (path is null) return;
        await Task.Run(() => Files.BackupAsync(path, ct), ct); Status = "Yedek kaydedildi: " + path;
    });
    [RelayCommand]
    private Task RestoreAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        var source = await ChooseFileAsync("stocklybackup", false); if (source is null) return;
        if (HasUnsavedChanges && !await ConfirmAsync("Kaydedilmemiş ürün değişiklikleri yedeğe dahil değildir ve geri yükleme sonrası kaybolur. Devam edilsin mi?")) return;
        if (!ShowWelcome)
        {
            var choice = await RestoreChoiceAsync(); if (choice == 0) return;
            if (choice == 1)
            {
                var backup = await ChooseFileAsync("stocklybackup", true); if (backup is null) return;
                if (Path.GetFullPath(backup) == Path.GetFullPath(source)) throw new ArgumentException("Yeni yedek, geri yüklenecek dosyanın üzerine yazılamaz.");
                await Task.Run(() => Files.BackupAsync(backup, ct), ct);
            }
        }
        await Task.Run(() => Files.RestoreAsync(source, ct), ct);
        drafts.Clear();
        rebuildingSelection = true; SelectedProduct = null; rebuildingSelection = false;
        snapshot = null; ProductName = ""; Note = null; ProductAttributes.Clear();
        Search = ""; ShowArchive = false; importPreview = null; CanImport = false; ImportSummary = "Henüz dosya seçilmedi.";
        await RefreshAsync(ct); ShowWelcome = false; IsReady = true; Status = "Yedek geri yüklendi. Önceki envanterin yerini aldı.";
    });
    [RelayCommand]
    private Task ExportAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        var path = await ChooseFileAsync(ExportFormat, true); if (path is null) return;
        var ids = Products.Select(x => x.Id).ToArray();
        await Task.Run(() => Files.ExportAsync(path, ids, ct), ct); Status = $"{ids.Length} ürün dışa aktarıldı: {path}";
    });
    [RelayCommand]
    private Task TemplateAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (TemplateFormat == "pdf") throw new ArgumentException("Şablon için CSV veya XLSX seçin.");
        var path = await ChooseFileAsync(TemplateFormat, true); if (path is null) return;
        await Task.Run(() => Files.WriteTemplateAsync(path, ct), ct); Status = "İçe aktarma şablonu kaydedildi.";
    });
    [RelayCommand]
    private Task PreviewImportAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        CanImport = false; importPreview = null;
        var path = await ChooseFileAsync("import", false); if (path is null) return;
        importPreview = await Task.Run(() => Files.PreviewImportAsync(path, ct), ct);
        CanImport = importPreview.Errors.Count == 0 && importPreview.Rows.Count > 0;
        ImportSummary = $"{importPreview.Rows.Count} satır • {importPreview.Errors.Count} hata\n\n" +
            string.Join("\n", importPreview.Errors) + "\nYeni tanımlar:\n" + string.Join("\n", importPreview.Additions) +
            "\n\nÜrün önizlemesi:\n" + string.Join("\n", importPreview.Rows.Select(x => $"Satır {x.Line}: {x.Code} | {x.Name} | {x.Category} | {x.Location} | {x.Quantity} adet | {x.Note} | " + string.Join(", ", x.Attributes.Select(a => $"{a.Key}: {a.Value}"))));
        Status = CanImport ? "Önizlemeyi kontrol edin; onayladığınızda tüm satırlar birlikte aktarılacak." : "Hatalar düzeltilmeden aktarım yapılamaz.";
    });
    [RelayCommand]
    private Task ImportAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (!CanImport || importPreview is null) return;
        if (!await ConfirmAsync($"{importPreview.Rows.Count} satır ve önizlemede gösterilen yeni tanımlar içe aktarılacak. Onaylıyor musunuz?")) return;
        await Task.Run(() => Files.ImportAsync(importPreview.Rows, ct), ct);
        CanImport = false; importPreview = null; ImportSummary = "Aktarım tamamlandı."; await RefreshAsync(ct); Status = "Dosyanın tamamı içe aktarıldı.";
    });
    [RelayCommand] private void NewProduct() { SelectedProduct = null; OnSelectedProductChanged(null); }
    [RelayCommand]
    private Task AddAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        await store.SaveProductAsync(SelectedProduct?.Id ?? Guid.Empty, ProductName, Note, SelectedCategory?.Id, ProductAttributes.ToDictionary(x => x.Id, x => x.Value), ct);
        snapshot = await store.GetSnapshotAsync(ct);
        drafts.Remove(SelectedProduct?.Id ?? Guid.Empty);
        OnSelectedProductChanged(SelectedProduct);
        await RefreshAsync(ct); Status = "Ürün kaydedildi."; NewProduct();
    });
    [RelayCommand]
    private void AttachAttribute()
    {
        if (SelectedAttribute?.Id is Guid id && ProductAttributes.All(x => x.Id != id)) ProductAttributes.Add(new(id, SelectedAttribute.Name, ""));
    }
    [RelayCommand]
    private Task UpdateCategoryAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (EditingCategory?.Id is not Guid id) throw new ArgumentException("Düzenlenecek kategoriyi seçin.");
        await store.UpdateCategoryAsync(id, CategoryName, ParentCategory?.Id, ct); await RefreshAsync(ct); Status = "Kategori güncellendi.";
    });
    [RelayCommand]
    private Task DeleteCategoryAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (EditingCategory?.Id is not Guid id || !await ConfirmAsync("Seçilen kategori silinsin mi?")) return;
        await store.DeleteCategoryAsync(id, ct); EditingCategory = null; await RefreshAsync(ct); Status = "Kategori silindi.";
    });
    [RelayCommand]
    private Task UpdateLocationAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (EditingLocation?.Id is not Guid id) throw new ArgumentException("Düzenlenecek konumu seçin.");
        await store.UpdateLocationAsync(id, LocationName, ParentLocation?.Id, ct); await RefreshAsync(ct); Status = "Konum güncellendi.";
    });
    [RelayCommand]
    private Task DeleteLocationAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (EditingLocation?.Id is not Guid id || !await ConfirmAsync("Seçilen konum silinsin mi?")) return;
        await store.DeleteLocationAsync(id, ct); EditingLocation = null; await RefreshAsync(ct); Status = "Konum silindi.";
    });
    [RelayCommand]
    private Task RenameAttributeAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (EditingAttribute?.Id is not Guid id) throw new ArgumentException("Düzenlenecek niteliği seçin.");
        await store.RenameAttributeAsync(id, AttributeName, ct); await RefreshAsync(ct); Status = "Nitelik güncellendi.";
    });
    [RelayCommand]
    private Task DeleteAttributeAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (EditingAttribute?.Id is not Guid id || !await ConfirmAsync("Seçilen nitelik silinsin mi?")) return;
        await store.DeleteAttributeAsync(id, ct); EditingAttribute = null; await RefreshAsync(ct); Status = "Nitelik silindi.";
    });
    [RelayCommand]
    private Task RemoveTemplateAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (TemplateCategory?.Id is not Guid category || TemplateAttribute?.Id is not Guid attribute) throw new ArgumentException("Kategori ve nitelik seçin.");
        await store.RemoveTemplateAsync(category, attribute, ct); await RefreshAsync(ct); Status = "Bu kategorinin bağlantısı kaldırıldı. Üst kategoriden gelen nitelikler üst kategoride kaldırılmalıdır; ürün değerleri korunur.";
    });
    [RelayCommand]
    private Task RemoveAttributeAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (SelectedAttribute?.Id is not Guid attribute) throw new ArgumentException("Kaldırılacak niteliği seçin.");
        if (SelectedProduct is not null)
        {
            if (!await ConfirmAsync("Bu ürünün seçilen nitelik değeri silinsin mi?")) return;
            await store.RemoveProductAttributeAsync(SelectedProduct.Id, attribute, ct);
            if (snapshot is not null) snapshot = snapshot with { Values = snapshot.Values.Where(x => x.ProductId != SelectedProduct.Id || x.AttributeId != attribute).ToList() };
        }
        foreach (var row in ProductAttributes.Where(x => x.Id == attribute).ToList()) ProductAttributes.Remove(row);
        Status = "Nitelik bağlantısı kaldırıldı. Kategori şablonundaki alan sonraki açılışta boş olarak görünür.";
    });
    [RelayCommand]
    private Task CreateAndAttachAttributeAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        var draftName = ProductName; var draftNote = Note; var categoryId = SelectedCategory?.Id;
        var values = ProductAttributes.Select(x => new AttributeRow(x.Id, x.Name, x.Value)).ToList();
        var id = await store.CreateAttributeAsync(NewAttributeName, ct);
        await RefreshAsync(ct);
        ProductName = draftName; Note = draftNote; SelectedCategory = Categories.FirstOrDefault(x => x.Id == categoryId);
        ProductAttributes.Clear(); foreach (var row in values) ProductAttributes.Add(row);
        SelectedAttribute = Attributes.First(x => x.Id == id); AttachAttribute();
        NewAttributeName = ""; Status = "Nitelik forma eklendi. Değerini girip ürünü kaydedin.";
    });
    [RelayCommand] private Task CreateCategoryAsync(CancellationToken ct) => ExecuteAsync(async () => { await store.CreateCategoryAsync(CategoryName, ParentCategory?.Id, ct); CategoryName = ""; await RefreshAsync(ct); Status = "Kategori oluşturuldu."; });
    [RelayCommand] private Task CreateLocationAsync(CancellationToken ct) => ExecuteAsync(async () => { await store.CreateLocationAsync(LocationName, ParentLocation?.Id, ct); LocationName = ""; await RefreshAsync(ct); Status = "Konum oluşturuldu."; });
    [RelayCommand] private Task CreateAttributeAsync(CancellationToken ct) => ExecuteAsync(async () => { await store.CreateAttributeAsync(AttributeName, ct); AttributeName = ""; await RefreshAsync(ct); Status = "Nitelik hazır."; });
    [RelayCommand]
    private Task SetTemplateAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (TemplateCategory?.Id is not Guid category || TemplateAttribute?.Id is not Guid attribute) throw new ArgumentException("Kategori ve nitelik seçin.");
        await store.SetTemplateAsync(category, attribute, ct); await RefreshAsync(ct); Status = "Kategori şablonuna nitelik eklendi.";
    });
    [RelayCommand]
    private Task MoveStockAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (SelectedProduct is null || StockLocation?.Id is not Guid location) throw new ArgumentException("Ürün ve konum seçin.");
        if (!int.TryParse(QuantityText, out var quantity)) throw new ArgumentException("Adet tam sayı olmalıdır.");
        await store.MoveStockAsync(SelectedProduct.Id, (StockOperation)OperationIndex, location, DestinationLocation?.Id, quantity, MovementNote, ct);
        await RefreshAsync(ct); MovementNote = null; Status = "Stok işlemi kaydedildi.";
    });
    [RelayCommand]
    private Task ArchiveAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (SelectedProduct is null) return;
        if (IsChanged(SelectedProduct.Id, CaptureDraft())) throw new ArgumentException("Arşiv durumunu değiştirmeden önce ürün değişikliklerini kaydedin veya geri alın.");
        await store.SetArchivedAsync(SelectedProduct.Id, !SelectedProduct.Archived, ct); await RefreshAsync(ct); Status = "Arşiv durumu güncellendi.";
    });
    [RelayCommand]
    private Task DeleteAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (SelectedProduct is not { Archived: true } product) return;
        if (!await ConfirmAsync($"{product.Name} ve tüm işlem geçmişi kalıcı silinecek. Bu işlem geri alınamaz. Devam edilsin mi?")) return;
        await store.DeleteProductAsync(product.Id, ct); await RefreshAsync(ct); Status = "Ürün ve geçmişi kalıcı silindi.";
    });
}
