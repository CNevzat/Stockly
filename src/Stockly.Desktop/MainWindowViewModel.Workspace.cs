using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stockly.Application;
using Stockly.Domain;
using SkiaSharp;
namespace Stockly.Desktop;

public sealed partial class PhotoRow(ProductPhoto photo) : ObservableObject, IDisposable
{
    public ProductPhoto Photo { get; set; } = photo;
    public Bitmap Preview { get; } = new(new MemoryStream(photo.Thumbnail));
    [ObservableProperty] private bool isCover = photo.IsCover;
    public string Label => IsCover ? "Kapak fotoğrafı" : "Fotoğraf";
    partial void OnIsCoverChanged(bool value) => OnPropertyChanged(nameof(Label));
    public void Dispose() => Preview.Dispose();
}
public sealed record InitialStockRow(Guid LocationId, string Location, int Quantity);

public partial class MainWindowViewModel
{
    private IProductWorkspace Workspace => (IProductWorkspace)store;
    [ObservableProperty] private bool showProductList = true;
    [ObservableProperty] private int productStep;
    [ObservableProperty] private bool showProductDetails;
    [ObservableProperty] private string selectedAttributeValue = "";
    [ObservableProperty] private string newAttributeValue = "";
    [ObservableProperty] private PhotoRow? selectedPhoto;
    [ObservableProperty] private Bitmap? largePhoto;
    [ObservableProperty] private string minimumQuantity = "";
    [ObservableProperty] private string maximumQuantity = "";
    [ObservableProperty] private DateTimeOffset? createdAfter;
    [ObservableProperty] private DateTimeOffset? createdBefore;
    [ObservableProperty] private bool includeDescendants = true;
    [ObservableProperty] private int page = 1;
    private int totalProducts;
    private int movementPage = 1;
    private int totalMovements;
    private int balancePage = 1;
    private int totalBalances;
    public string BalancePageSummary => $"{totalBalances} lokasyon • Sayfa {balancePage} / {Math.Max(1, (totalBalances + 19) / 20)}";
    public bool CanPreviousBalance => balancePage > 1;
    public bool CanNextBalance => balancePage * 20 < totalBalances;
    [RelayCommand] private void PreviousBalance() { if (CanPreviousBalance) { balancePage--; RefreshDetails(); } }
    [RelayCommand] private void NextBalance() { if (CanNextBalance) { balancePage++; RefreshDetails(); } }
    public bool IsProductListEmpty => totalProducts == 0;
    public string SelectedProductSummary => SelectedProduct is null ? "" : $"{SelectedProduct.Category} • Toplam {SelectedProduct.Quantity} adet";
    public string CreatedDateLabel => snapshot?.Products.FirstOrDefault(x => x.Id == SelectedProduct?.Id)?.CreatedUtc is DateTime created
        ? $"Ekleme tarihi: {created.ToLocalTime():dd.MM.yyyy HH:mm}" : "Ekleme tarihi: bilinmiyor (eski kayıt)";
    public string FilterSummary => string.Join(" • ", new[] {
        string.IsNullOrWhiteSpace(Search) ? null : $"Arama: {Search}",
        FilterCategory?.Id is null ? null : FilterCategory.Name,
        FilterLocation?.Id is null ? null : FilterLocation.Name,
        string.IsNullOrWhiteSpace(MinimumQuantity) ? null : $"En az: {MinimumQuantity}",
        string.IsNullOrWhiteSpace(MaximumQuantity) ? null : $"En çok: {MaximumQuantity}",
        CreatedAfter.HasValue ? $"Başlangıç: {CreatedAfter:dd.MM.yyyy}" : null,
        CreatedBefore.HasValue ? $"Bitiş: {CreatedBefore:dd.MM.yyyy}" : null,
        ShowArchive ? "Arşiv" : null
    }.Where(x => x is not null));
    public string FilterError =>
        (!string.IsNullOrWhiteSpace(MinimumQuantity) && (!long.TryParse(MinimumQuantity, out var low) || low < 0)) ||
        (!string.IsNullOrWhiteSpace(MaximumQuantity) && (!long.TryParse(MaximumQuantity, out var high) || high < 0)) ? "Adet filtrelerine sıfır veya pozitif tam sayı girin." :
        long.TryParse(MinimumQuantity, out var min) && long.TryParse(MaximumQuantity, out var max) && min > max ? "En az adet, en çok adetten büyük olamaz." :
        CreatedAfter > CreatedBefore ? "Başlangıç tarihi bitiş tarihinden sonra olamaz." : "";
    public string MovementPageSummary => $"{totalMovements} işlem • Sayfa {movementPage} / {Math.Max(1, (totalMovements + 19) / 20)}";
    public bool CanPreviousMovement => movementPage > 1;
    public bool CanNextMovement => movementPage * 20 < totalMovements;
    [RelayCommand] private void PreviousMovement() { if (CanPreviousMovement) { movementPage--; RefreshDetails(); } }
    [RelayCommand] private void NextMovement() { if (CanNextMovement) { movementPage++; RefreshDetails(); } }
    private Guid[] filteredProductIds = [];
    private bool photoChanges;
    public ObservableCollection<PhotoRow> Photos { get; } = [];
    public ObservableCollection<InitialStockRow> InitialStocks { get; } = [];
    public bool HasPhotos => Photos.Count > 0;
    public bool HasPhotoSelection => SelectedPhoto is not null;
    public string StockActionLabel => OperationIndex == 3 ? "Güncelle" : "İşlemi kaydet";
    public string SaveProductLabel => HasSelectedProduct ? "Güncelle" : "Ürünü oluştur";
    public bool IsInfoStep => !ShowProductDetails && ProductStep == 0;
    public bool IsStockStep => !ShowProductDetails && ProductStep == 1;
    public string PageSummary => $"{totalProducts} ürün • Sayfa {Page} / {Math.Max(1, (totalProducts + 11) / 12)}";
    public bool CanPreviousPage => Page > 1;
    public bool CanNextPage => Page * 12 < totalProducts;
    public bool HasWorkspaceChanges => (!ShowProductList && !HasSelectedProduct && !string.IsNullOrWhiteSpace(QuantityText)) || photoChanges || InitialStocks.Count > 0 || !string.IsNullOrWhiteSpace(NewAttributeName) || !string.IsNullOrWhiteSpace(NewAttributeValue) || !string.IsNullOrWhiteSpace(SelectedAttributeValue);
    partial void OnShowProductDetailsChanged(bool value) { OnPropertyChanged(nameof(IsInfoStep)); OnPropertyChanged(nameof(IsStockStep)); }
    [RelayCommand] private void EditProduct() { ShowProductDetails = false; ProductStep = 0; }
    [RelayCommand] private void OpenStock() { ShowProductDetails = false; ProductStep = 1; }
    partial void OnProductStepChanged(int value) { OnPropertyChanged(nameof(IsInfoStep)); OnPropertyChanged(nameof(IsStockStep)); }
    partial void OnMinimumQuantityChanged(string value) { Page = 1; ApplyFilter(); }
    partial void OnMaximumQuantityChanged(string value) { Page = 1; ApplyFilter(); }
    partial void OnCreatedAfterChanged(DateTimeOffset? value) { Page = 1; ApplyFilter(); }
    partial void OnCreatedBeforeChanged(DateTimeOffset? value) { Page = 1; ApplyFilter(); }
    partial void OnIncludeDescendantsChanged(bool value) { Page = 1; ApplyFilter(); }
    partial void OnSelectedPhotoChanged(PhotoRow? value)
    {
        OnPropertyChanged(nameof(HasPhotoSelection)); OnPropertyChanged(nameof(HasPhotos));
        LargePhoto?.Dispose(); LargePhoto = value is null ? null : new Bitmap(new MemoryStream(value.Photo.Data));
    }
    [RelayCommand] private void PreviousPage() { if (CanPreviousPage) { Page--; ApplyFilter(); } }
    [RelayCommand] private void NextPage() { if (CanNextPage) { Page++; ApplyFilter(); } }
    [RelayCommand] private void ResetFilters() { Search = ""; FilterCategory = null; FilterLocation = null; ShowArchive = false; MinimumQuantity = ""; MaximumQuantity = ""; CreatedAfter = null; CreatedBefore = null; IncludeDescendants = true; Page = 1; ApplyFilter(); }
    [RelayCommand] private void NextProductStep()
    {
        if (IsArchivedSelection) { ProductStep = 1; return; }
        if (string.IsNullOrWhiteSpace(ProductName)) { Status = "Ürün adı zorunludur."; return; }
        if (ProductAttributes.Any(x => string.IsNullOrWhiteSpace(x.Value))) { Status = "Eklenen tüm niteliklerin değerlerini girin."; return; }
        if (!string.IsNullOrWhiteSpace(NewAttributeName) || !string.IsNullOrWhiteSpace(NewAttributeValue) || !string.IsNullOrWhiteSpace(SelectedAttributeValue)) { Status = "Nitelik girişini Ekle ile tamamlayın veya alanları temizleyin."; return; }
        ProductStep = 1; Status = "Lokasyon ve adetleri ekleyin. Son adımda tüm ürün birlikte kaydedilir.";
    }
    [RelayCommand] private void PreviousProductStep() => ProductStep = 0;
    [RelayCommand] private Task BackToProductsAsync() => ExecuteAsync(async () =>
    {
        if ((HasUnsavedChanges || HasWorkspaceChanges) && !await ConfirmAsync("Ürün formundaki değişiklikleri kaydetmeden listeye dönülsün mü?")) return;
        drafts.Remove(SelectedProduct?.Id ?? Guid.Empty); OnSelectedProductChanged(SelectedProduct);
        ClearWorkspaceDraft(); ShowProductList = true;
    });
    private void ClearWorkspaceDraft()
    {
        SelectedPhoto = null; foreach (var photo in Photos) photo.Dispose(); Photos.Clear(); OnPropertyChanged(nameof(HasPhotos));
        InitialStocks.Clear(); photoChanges = false; ShowProductDetails = false; ProductStep = 0; NewAttributeName = ""; NewAttributeValue = ""; SelectedAttributeValue = "";
    }
    [RelayCommand] private Task OpenProductAsync(ProductRow row) => ExecuteAsync(async () =>
    {
        ClearWorkspaceDraft(); balancePage = 1; movementPage = 1; SelectedProduct = row; ShowProductList = false;
        foreach (var photo in await Workspace.ReadPhotosAsync(row.Id)) Photos.Add(new(photo));
        SelectedPhoto = Photos.FirstOrDefault(); ShowProductDetails = true; OnPropertyChanged(nameof(SaveProductLabel));
    });
    [RelayCommand] private void AddInitialStock()
    {
        if (StockLocation?.Id is not Guid id || !int.TryParse(QuantityText, out var qty) || qty < 0) { Status = "Lokasyon seçin ve sıfır veya pozitif tam sayı girin."; return; }
        if (InitialStocks.Any(x => x.LocationId == id)) { Status = "Bu lokasyon zaten eklendi. Satırı kaldırıp yeni adedi ekleyin."; return; }
        InitialStocks.Add(new(id, StockLocation.Name, qty)); QuantityText = ""; Status = "Adet taslağa eklendi; ürün henüz kaydedilmedi.";
    }
    [RelayCommand] private void RemoveInitialStock(InitialStockRow row) => InitialStocks.Remove(row);
    [RelayCommand] private void RemoveDraftAttribute(AttributeRow row) => ProductAttributes.Remove(row);
    [RelayCommand] private Task AddPhotoAsync() => ExecuteAsync(() => ReadPhotoAsync(false));
    [RelayCommand] private Task ReplacePhotoAsync() => ExecuteAsync(() => ReadPhotoAsync(true));
    private async Task ReadPhotoAsync(bool replace)
    {
        if (replace && SelectedPhoto is null) throw new ArgumentException("Değiştirilecek fotoğrafı seçin.");
        if (!replace && Photos.Count >= 8) throw new ArgumentException("Ürün başına en fazla 8 fotoğraf eklenebilir.");
        var path = await ChooseFileAsync("photo", false); if (path is null) return;
        var info = new FileInfo(path);
        if (info.Length > 10 * 1024 * 1024) throw new ArgumentException("Fotoğraf en fazla 10 MB olabilir.");
        await using var input = File.OpenRead(path);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920]; int read;
        while ((read = await input.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > 10 * 1024 * 1024) throw new ArgumentException("Fotoğraf en fazla 10 MB olabilir.");
            buffer.Write(chunk, 0, read);
        }
        var bytes = buffer.ToArray();
        using var data = SKData.CreateCopy(bytes); using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png)) throw new ArgumentException("Geçerli JPEG veya PNG seçin.");
        if ((long)codec.Info.Width * codec.Info.Height > 20_000_000) throw new ArgumentException("Fotoğraf en fazla 20 megapiksel olabilir.");
        using var bitmap = SKBitmap.Decode(codec) ?? throw new ArgumentException("Fotoğraf okunamadı.");
        using var oriented = OrientPhoto(bitmap, codec.EncodedOrigin);
        using var image = SKImage.FromBitmap(oriented);
        using var full = image.Encode(codec.EncodedFormat, 88);
        var ratio = Math.Min(1d, 320d / Math.Max(oriented.Width, oriented.Height));
        using var thumb = oriented.Resize(new SKImageInfo(Math.Max(1, (int)(oriented.Width * ratio)), Math.Max(1, (int)(oriented.Height * ratio))), new SKSamplingOptions(SKFilterMode.Linear));
        using var thumbImage = SKImage.FromBitmap(thumb); using var thumbnail = thumbImage.Encode(SKEncodedImageFormat.Jpeg, 80);
        if (full.Size > 10 * 1024 * 1024) throw new ArgumentException("İşlenmiş fotoğraf 10 MB sınırını aşıyor.");
        var previous = replace ? SelectedPhoto : null;
        var row = new PhotoRow(new(previous?.Photo.Id ?? Guid.NewGuid(), full.ToArray(), thumbnail.ToArray(), previous?.IsCover ?? Photos.Count == 0));
        if (previous is not null) { Photos.Remove(previous); previous.Dispose(); }
        Photos.Add(row); OnPropertyChanged(nameof(HasPhotos)); SelectedPhoto = row; photoChanges = true; Status = "Fotoğraf taslağa eklendi. Kaydettiğinizde ürüne bağlanacak.";
    }
    private static SKBitmap OrientPhoto(SKBitmap source, SKEncodedOrigin origin)
    {
        var swap = (int)origin >= 5;
        var target = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
        using var canvas = new SKCanvas(target);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Translate(source.Width, 0); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: canvas.Translate(source.Width, source.Height); canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Translate(0, source.Height); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.Translate(source.Height, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.Translate(source.Height, source.Width); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, source.Width); canvas.RotateDegrees(270); break;
        }
        canvas.DrawBitmap(source, 0, 0); return target;
    }
    [RelayCommand] private void RemovePhoto()
    {
        if (SelectedPhoto is not { } photo) return;
        Photos.Remove(photo); SelectedPhoto = Photos.FirstOrDefault(); photo.Dispose();
        if (Photos.Count > 0 && Photos.All(x => !x.IsCover)) Photos[0].IsCover = true;
        photoChanges = true;
    }
    [RelayCommand] private void SetCover()
    {
        if (SelectedPhoto is null) return;
        foreach (var photo in Photos) photo.IsCover = photo == SelectedPhoto;
        photoChanges = true;
    }
    private async Task LoadPageCoversAsync()
    {
        if (store is not IProductWorkspace workspace) return;
        var rows = Products.ToArray();
        try
        {
            var covers = await workspace.ReadCoversAsync(rows.Select(x => x.Id).ToArray());
            foreach (var row in rows) if (Products.Contains(row) && covers.TryGetValue(row.Id, out var bytes)) row.Cover = new Bitmap(new MemoryStream(bytes));
        }
        catch (Exception e) { Serilog.Log.Warning(e, "Kapak fotoğrafları yüklenemedi"); }
    }
}
