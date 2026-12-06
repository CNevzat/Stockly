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
public sealed partial class ProductRow(Guid id, string name, string code, string category, long quantity, bool archived) : ObservableObject
{
    public Guid Id { get; } = id;
    public string Name { get; } = name;
    public string Code { get; } = code;
    public string Category { get; } = category;
    public long Quantity { get; } = quantity;
    public bool Archived { get; } = archived;
    [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? cover;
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
    private sealed record EditorDraft(string Name, string? Note, Guid? Category, Dictionary<Guid, string> Values, Dictionary<Guid, string> Names);
    private readonly Dictionary<Guid, EditorDraft> drafts = [];
    private bool rebuildingSelection;
    private void RememberDraft(Guid id)
    {
        var draft = CaptureDraft();
        if (IsChanged(id, draft)) drafts[id] = draft;
        else drafts.Remove(id);
    }
    private EditorDraft CaptureDraft() => new(ProductName, Note, SelectedCategory?.Id, ProductAttributes.ToDictionary(x => x.Id, x => x.Value), ProductAttributes.ToDictionary(x => x.Id, x => x.Name));
    private bool IsChanged(Guid id, EditorDraft draft)
    {
        var saved = snapshot?.Products.FirstOrDefault(x => x.Id == id);
        if (draft.Name != (saved?.Name ?? "") || (draft.Note ?? "") != (saved?.Note ?? "") || draft.Category != saved?.CategoryId) return true;
        var values = snapshot?.Values.Where(x => x.ProductId == id).ToDictionary(x => x.AttributeId, x => x.Value) ?? [];
        return values.Any(x => !draft.Values.TryGetValue(x.Key, out var value) || value != x.Value)
            || draft.Values.Any(x => !values.ContainsKey(x.Key) && !string.IsNullOrEmpty(x.Value));
    }
    public bool HasUnsavedChanges => HasWorkspaceChanges || IsChanged(SelectedProduct?.Id ?? Guid.Empty, CaptureDraft())
        || drafts.Any(x => x.Key != (SelectedProduct?.Id ?? Guid.Empty) && IsChanged(x.Key, x.Value))
        || new[] { categoryEditor, childCategoryEditor, locationEditor, childLocationEditor, attributeEditor }.Any(x => x?.HasUnsavedChanges == true);
    public async Task<bool> RequestCloseAsync()
    {
        if (IsBusy) { Status = "İşlem sürüyor. Tamamlandıktan sonra pencereyi kapatabilirsiniz."; return false; }
        return !HasUnsavedChanges || await ConfirmAsync("Kaydedilmemiş değişiklikler var. Kaydetmeden çıkılsın mı?");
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
    partial void OnOperationIndexChanged(int value) { OnPropertyChanged(nameof(IsTransfer)); OnPropertyChanged(nameof(StockActionLabel)); }
    partial void OnSearchChanged(string value) { Page = 1; ApplyFilter(); }
    partial void OnShowArchiveChanged(bool value) { Page = 1; ApplyFilter(); }
    partial void OnFilterCategoryChanged(Choice? value) { Page = 1; ApplyFilter(); }
    partial void OnFilterLocationChanged(Choice? value) { Page = 1; ApplyFilter(); }
    partial void OnSelectedCategoryChanged(Choice? value) { }
    partial void OnTemplateCategoryChanged(Choice? value) => UpdateTemplateSummary();
    partial void OnSelectedProductChanged(ProductRow? value)
    {
        if (rebuildingSelection) return;
        OnPropertyChanged(nameof(HasSelectedProduct));
        OnPropertyChanged(nameof(IsActiveSelection));
        OnPropertyChanged(nameof(IsArchivedSelection));
        OnPropertyChanged(nameof(CanEditProduct));
        OnPropertyChanged(nameof(SelectedProductSummary)); OnPropertyChanged(nameof(CreatedDateLabel));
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
                ProductAttributes.Add(new(pair.Key, definition?.Name ?? draft.Names[pair.Key], pair.Value));
            }
        }
        AddTemplateFields();
        DetailTitle = product is null ? "Yeni ürün" : product.Name;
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
    private void AddTemplateFields() { }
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
        var stock = snapshot.Balances.Where(x => x.ProductId == SelectedProduct.Id).OrderBy(x => LocationPath(x.LocationId)).ToArray();
        totalBalances = stock.Length; balancePage = Math.Clamp(balancePage, 1, Math.Max(1, (totalBalances + 19) / 20));
        OnPropertyChanged(nameof(BalancePageSummary)); OnPropertyChanged(nameof(CanPreviousBalance)); OnPropertyChanged(nameof(CanNextBalance));
        foreach (var balance in stock.Skip((balancePage - 1) * 20).Take(20)) Balances.Add(new(LocationPath(balance.LocationId), balance.Quantity));
        var history = snapshot.Movements.Where(x => x.ProductId == SelectedProduct.Id).ToArray();
        totalMovements = history.Length; movementPage = Math.Clamp(movementPage, 1, Math.Max(1, (totalMovements + 19) / 20));
        OnPropertyChanged(nameof(MovementPageSummary)); OnPropertyChanged(nameof(CanPreviousMovement)); OnPropertyChanged(nameof(CanNextMovement));
        foreach (var movement in history.Skip((movementPage - 1) * 20).Take(20))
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
            do { changed = false; if (!IncludeDescendants) break; foreach (var location in snapshot.Locations) if (location.ParentId.HasValue && locationIds.Contains(location.ParentId.Value)) changed |= locationIds.Add(location.Id); } while (changed);
        }
        var balancesByProduct = snapshot.Balances.ToLookup(x => x.ProductId);
        var valuesByProduct = snapshot.Values.ToLookup(x => x.ProductId);
        var attributeNames = snapshot.Attributes.ToDictionary(x => x.Id, x => x.Name);
        var query = snapshot.Products.Where(x => x.IsArchived == ShowArchive);
        if (categoryId == Guid.Empty) query = query.Where(x => x.CategoryId is null);
        else if (categoryId.HasValue) query = query.Where(x => (IncludeDescendants ? CategoryAncestors(x.CategoryId).Contains(categoryId.Value) : x.CategoryId == categoryId.Value));
        if (locationIds.Count > 0) query = query.Where(x => balancesByProduct[x.Id].Any(b => b.Quantity > 0 && locationIds.Contains(b.LocationId)));
        if (!string.IsNullOrWhiteSpace(Search))
        {
            bool Contains(string? text) => CultureInfo.GetCultureInfo("tr-TR").CompareInfo.IndexOf(text ?? "", Search.Trim(), CompareOptions.IgnoreCase) >= 0;
            query = query.Where(x => Contains(x.Name) || Contains(x.Code) || Contains(x.Note) || valuesByProduct[x.Id].Any(v => Contains(v.Value) || Contains(attributeNames.GetValueOrDefault(v.AttributeId))));
        }
        if (long.TryParse(MinimumQuantity, out var minimum)) query = query.Where(x => balancesByProduct[x.Id].Sum(b => (long)b.Quantity) >= minimum);
        if (long.TryParse(MaximumQuantity, out var maximum)) query = query.Where(x => balancesByProduct[x.Id].Sum(b => (long)b.Quantity) <= maximum);
        if (CreatedAfter.HasValue) query = query.Where(x => x.CreatedUtc?.ToLocalTime().Date >= CreatedAfter.Value.Date);
        if (CreatedBefore.HasValue) query = query.Where(x => x.CreatedUtc?.ToLocalTime().Date <= CreatedBefore.Value.Date);
        OnPropertyChanged(nameof(FilterSummary)); OnPropertyChanged(nameof(FilterError));
        if (FilterError.Length > 0) query = Enumerable.Empty<Product>();
        var matches = query.OrderBy(x => x.Name).ThenBy(x => x.Id).ToArray();
        filteredProductIds = matches.Select(x => x.Id).ToArray(); totalProducts = matches.Length;
        Page = Math.Clamp(Page, 1, Math.Max(1, (totalProducts + 11) / 12));
        OnPropertyChanged(nameof(IsProductListEmpty));
        OnPropertyChanged(nameof(PageSummary)); OnPropertyChanged(nameof(CanPreviousPage)); OnPropertyChanged(nameof(CanNextPage));
        RememberDraft(previous ?? Guid.Empty);
        rebuildingSelection = true;
        SelectedProduct = null;
        foreach (var row in Products) row.Cover?.Dispose();
        Products.Clear();
        foreach (var product in matches.Skip((Page - 1) * 12).Take(12)) Products.Add(new(product.Id, product.Name, product.Code, CategoryPath(product.CategoryId), balancesByProduct[product.Id].Sum(x => (long)x.Quantity), product.IsArchived));
        SelectedProduct = Products.FirstOrDefault(x => x.Id == previous);
        rebuildingSelection = false;
        OnSelectedProductChanged(SelectedProduct);
        _ = LoadPageCoversAsync();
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
        Categories.Clear(); Categories.Add(new(null, "Kategorisiz"));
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
        RefreshDefinitionEditors(snapshot);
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
        if (HasUnsavedChanges && !await ConfirmAsync("Kaydedilmemiş değişiklikler yedeğe dahil değildir ve geri yükleme sonrası kaybolur. Devam edilsin mi?")) return;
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
        ClearWorkspaceDraft(); ShowProductList = true;
        drafts.Clear();
        rebuildingSelection = true; SelectedProduct = null; rebuildingSelection = false;
        snapshot = null; ProductName = ""; Note = null; ProductAttributes.Clear();
        Search = ""; ShowArchive = false; importPreview = null; CanImport = false; ImportSummary = "Henüz dosya seçilmedi.";
        await RefreshAsync(ct); ShowWelcome = false; IsReady = true; Status = "Yedek geri yüklendi. Önceki envanterin yerini aldı.";
    });
    [RelayCommand]
    private Task ExportAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (FilterError.Length > 0) throw new ArgumentException(FilterError);
        var path = await ChooseFileAsync(ExportFormat, true); if (path is null) return;
        var ids = filteredProductIds;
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
    [RelayCommand] private void NewProduct() { ClearWorkspaceDraft(); SelectedProduct = null; OnSelectedProductChanged(null); ShowProductList = false; QuantityText = ""; OnPropertyChanged(nameof(SaveProductLabel)); }
    [RelayCommand]
    private Task AddAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (ProductAttributes.Any(x => string.IsNullOrWhiteSpace(x.Value))) throw new ArgumentException("Her niteliğin değeri zorunludur.");
        if (!string.IsNullOrWhiteSpace(NewAttributeName) || !string.IsNullOrWhiteSpace(NewAttributeValue) || !string.IsNullOrWhiteSpace(SelectedAttributeValue)) throw new ArgumentException("Nitelik girişini tamamlayın veya temizleyin.");
        var oldId = SelectedProduct?.Id ?? Guid.Empty;
        if (oldId == Guid.Empty && !ShowProductList && !string.IsNullOrWhiteSpace(QuantityText)) throw new ArgumentException("Girdiğiniz adedi önce ‘Lokasyon ve adedi ekle’ ile listeye ekleyin.");
        await Workspace.SaveEditAsync(new(oldId, ProductName, Note, SelectedCategory?.Id,
            ProductAttributes.ToDictionary(x => x.Name, x => x.Value),
            InitialStocks.Select(x => new InitialStock(x.LocationId, x.Quantity)).ToArray(),
            Photos.Select(x => x.Photo with { IsCover = x.IsCover }).ToArray()), ct);
        snapshot = await store.GetSnapshotAsync(ct); drafts.Remove(oldId);
        ClearWorkspaceDraft(); OnSelectedProductChanged(SelectedProduct);
        await RefreshAsync(ct); ShowProductList = true; Status = "Ürün ve tüm bilgileri kaydedildi.";
    });
    [RelayCommand]
    private void AttachAttribute()
    {
        if (SelectedAttribute?.Id is not Guid id || string.IsNullOrWhiteSpace(SelectedAttributeValue)) { Status = "Nitelik seçin ve değerini girin."; return; }
        if (ProductAttributes.Any(x => x.Name.Equals(SelectedAttribute.Name, StringComparison.CurrentCultureIgnoreCase))) { Status = "Bu nitelik zaten eklendi."; return; }
        ProductAttributes.Add(new(id, SelectedAttribute.Name, SelectedAttributeValue.Trim())); SelectedAttributeValue = ""; SelectedAttribute = null;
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
        if (string.IsNullOrWhiteSpace(NewAttributeName) || string.IsNullOrWhiteSpace(NewAttributeValue)) throw new ArgumentException("Nitelik adı ve değerini birlikte girin.");
        if (ProductAttributes.Any(x => x.Name.Equals(NewAttributeName.Trim(), StringComparison.CurrentCultureIgnoreCase))) throw new ArgumentException("Bu nitelik zaten eklendi.");
        var existing = Attributes.FirstOrDefault(x => x.Name.Equals(NewAttributeName.Trim(), StringComparison.CurrentCultureIgnoreCase));
        ProductAttributes.Add(new(existing?.Id ?? Guid.NewGuid(), NewAttributeName.Trim(), NewAttributeValue.Trim()));
        NewAttributeName = ""; NewAttributeValue = ""; Status = "Nitelik ve değeri taslağa eklendi.";
        await Task.CompletedTask;
    });
    [RelayCommand] private Task CreateCategoryAsync(CancellationToken ct) => ExecuteAsync(async () => { var id = await store.CreateCategoryAsync(CategoryName, ParentCategory?.Id, ct); CategoryName = ""; await RefreshAsync(ct); SelectedCategory = Categories.First(x => x.Id == id); Status = "Kategori oluşturuldu."; });
    [RelayCommand] private Task CreateLocationAsync(CancellationToken ct) => ExecuteAsync(async () => { var id = await store.CreateLocationAsync(LocationName, ParentLocation?.Id, ct); LocationName = ""; await RefreshAsync(ct); StockLocation = Locations.First(x => x.Id == id); Status = "Konum oluşturuldu."; });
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
        if (IsChanged(SelectedProduct.Id, CaptureDraft()) || HasWorkspaceChanges) throw new ArgumentException("Arşiv durumunu değiştirmeden önce ürün değişikliklerini kaydedin veya geri alın.");
        await store.SetArchivedAsync(SelectedProduct.Id, !SelectedProduct.Archived, ct); await RefreshAsync(ct); ClearWorkspaceDraft(); ShowProductList = true; Status = "Arşiv durumu güncellendi.";
    });
    [RelayCommand]
    private Task DeleteAsync(CancellationToken ct) => ExecuteAsync(async () =>
    {
        if (SelectedProduct is not { Archived: true } product) return;
        if (!await ConfirmAsync($"{product.Name} ve tüm işlem geçmişi kalıcı silinecek. Bu işlem geri alınamaz. Devam edilsin mi?")) return;
        await store.DeleteProductAsync(product.Id, ct); await RefreshAsync(ct); ClearWorkspaceDraft(); ShowProductList = true; Status = "Ürün ve geçmişi kalıcı silindi.";
    });
}
