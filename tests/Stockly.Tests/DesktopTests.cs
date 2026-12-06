using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stockly.Desktop;
using Stockly.Infrastructure;
using Xunit;
namespace Stockly.Tests;

public sealed class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
public sealed class DesktopTests
{
    [Fact]
    public async Task Photo_picker_validation_cover_replacement_and_wizard_save()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(async () =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "StocklyTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var store = new SqliteProductStore(Path.Combine(directory, "images.db"));
            var model = new MainWindowViewModel(store, store.InitializeAsync);
            var window = new MainWindow { DataContext = model };
            try
            {
                window.Show(); await model.LoadCommand.ExecuteAsync(null); model.NewProductCommand.Execute(null); model.ProductName = "Fotoğraflı pense";
                var path = Path.Combine(directory, "photo.png");
                using (var bitmap = new SkiaSharp.SKBitmap(80, 60))
                {
                    bitmap.Erase(SkiaSharp.SKColors.SteelBlue);
                    using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
                    using var encoded = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                    File.WriteAllBytes(path, encoded.ToArray());
                }
                model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(path);
                await model.AddPhotoCommand.ExecuteAsync(null); await model.AddPhotoCommand.ExecuteAsync(null);
                Assert.Equal(2, model.Photos.Count); model.SetCoverCommand.Execute(null);
                var coverId = model.SelectedPhoto!.Photo.Id;
                Assert.Equal(coverId, Assert.Single(model.Photos, x => x.IsCover).Photo.Id);
                await model.ReplacePhotoCommand.ExecuteAsync(null); Assert.Equal(coverId, model.SelectedPhoto!.Photo.Id); Assert.Equal(2, model.Photos.Count);
                var bad = Path.Combine(directory, "bad.png"); await File.WriteAllTextAsync(bad, "not an image");
                model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(bad); await model.AddPhotoCommand.ExecuteAsync(null);
                Assert.Equal(2, model.Photos.Count); Assert.Contains("JPEG", model.Status);
                var large = Path.Combine(directory, "too-big.png"); using (var file = File.Create(large)) file.SetLength(10 * 1024 * 1024 + 1);
                model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(large); await model.AddPhotoCommand.ExecuteAsync(null);
                Assert.Equal(2, model.Photos.Count); Assert.Contains("10 MB", model.Status);
                model.NextProductStepCommand.Execute(null); await model.AddCommand.ExecuteAsync(null);
                Assert.True(model.ShowProductList); var product = Assert.Single(model.Products);
                Assert.Equal(2, (await store.ReadPhotosAsync(product.Id)).Count);
                await model.OpenProductCommand.ExecuteAsync(product); Assert.NotNull(model.LargePhoto); Assert.Equal("Güncelle", model.SaveProductLabel);
                Dispatcher.UIThread.RunJobs();
                using (var frame = window.CaptureRenderedFrame())
                {
                    var output = Environment.GetEnvironmentVariable("STOCKLY_DETAIL_SCREENSHOT");
                    if (frame is not null && output is not null) frame.Save(output, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                }
                Assert.True(model.ShowProductDetails); model.EditProductCommand.Execute(null); Assert.True(model.IsInfoStep);
                model.RemovePhotoCommand.Execute(null); Assert.Single(model.Photos); Assert.True(model.Photos[0].IsCover);
                model.NextProductStepCommand.Execute(null); await model.AddCommand.ExecuteAsync(null);
                Assert.Single(await store.ReadPhotosAsync(product.Id)); Assert.False(model.HasUnsavedChanges);
                await model.OpenProductCommand.ExecuteAsync(Assert.Single(model.Products)); model.EditProductCommand.Execute(null);
                model.ChooseFileAsync = (_, _) => Task.FromResult<string?>(path); await model.AddPhotoCommand.ExecuteAsync(null);
                Assert.Equal(2, model.Photos.Count); Assert.True(model.HasUnsavedChanges);
                await model.ArchiveCommand.ExecuteAsync(null); Assert.False(Assert.Single((await store.GetSnapshotAsync()).Products).IsArchived);
                model.ConfirmAsync = _ => Task.FromResult(true); await model.BackToProductsCommand.ExecuteAsync(null);
                Assert.Single(await store.ReadPhotosAsync(product.Id)); Assert.False(model.HasUnsavedChanges);
                window.Close(); return true;
            }
            finally { window.Close(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
        }, CancellationToken.None);
    }
    [Fact]
    public async Task Window_loads_tabs_and_stock_updates_without_losing_selection()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(async () =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "StocklyTests", Guid.NewGuid().ToString("N"));
            var store = new SqliteProductStore(Path.Combine(directory, "ui.db"));
            var model = new MainWindowViewModel(store, store.InitializeAsync);
            var window = new MainWindow { DataContext = model };
            try
            {
                window.Show(); await model.LoadCommand.ExecuteAsync(null);
                Dispatcher.UIThread.RunJobs();
                model.NewProductCommand.Execute(null); Dispatcher.UIThread.RunJobs();
                var nameInput = window.FindControl<TextBox>("ProductNameInput")!;
                nameInput.Focus(); window.KeyTextInput("Kargaburun");
                Assert.Equal("Kargaburun", model.ProductName);
                model.NextProductStepCommand.Execute(null); Dispatcher.UIThread.RunJobs();
                Assert.Empty((await store.GetSnapshotAsync()).Products);
                var saveButton = window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, "Ürünü oluştur"));
                saveButton.BringIntoView(); saveButton.Focus();
                window.KeyPress(Avalonia.Input.Key.Space, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Space, " "); window.KeyRelease(Avalonia.Input.Key.Space, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Space, " ");
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(model.AddCommand.ExecutionTask);
                await model.AddCommand.ExecutionTask!;
                model.SelectedProduct = Assert.Single(model.Products);
                model.QuantityText = "5"; await model.MoveStockCommand.ExecuteAsync(null);
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(model.SelectedProduct); Assert.Equal(5, model.SelectedProduct.Quantity); Assert.Single(model.Movements);
                Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), x => x.Text == "Kargaburun");
                using (var bitmap = window.CaptureRenderedFrame())
                {
                    Assert.NotNull(bitmap);
                    var output = Environment.GetEnvironmentVariable("STOCKLY_TEST_SCREENSHOT");
                    if (!string.IsNullOrWhiteSpace(output)) bitmap.Save(output, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                }
                var tabs = window.FindControl<TabControl>("MainNavigation")!;
                for (var i = 0; i < tabs.Items.Count; i++) { tabs.SelectedIndex = i; Dispatcher.UIThread.RunJobs(); Assert.NotNull(tabs.SelectedContent); }
                model.CategoryEditor.AddCommand.Execute(null); model.CategoryEditor.Name = "El aletleri"; await model.CategoryEditor.SaveCommand.ExecuteAsync(null);
                tabs.SelectedIndex = 1; Dispatcher.UIThread.RunJobs();
                var categoryTabs = window.GetVisualDescendants().OfType<TabControl>().First(x => !ReferenceEquals(x, tabs));
                categoryTabs.SelectedIndex = 1; Dispatcher.UIThread.RunJobs();
                Assert.False(model.ChildCategoryEditor.CanAdd);
                model.ChildCategoryEditor.Parent = Assert.Single(model.ChildCategoryEditor.Parents);
                model.ChildCategoryEditor.AddCommand.Execute(null); Dispatcher.UIThread.RunJobs();
                Assert.True(model.ChildCategoryEditor.IsEditing);
                using (var frame = window.CaptureRenderedFrame())
                {
                    var output = Environment.GetEnvironmentVariable("STOCKLY_CATEGORY_SCREENSHOT");
                    if (frame is not null && output is not null) frame.Save(output, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                }
                model.ChildCategoryEditor.CancelCommand.Execute(null);
                model.Note = "Çıkış öncesi taslak";
                window.Close(); Dispatcher.UIThread.RunJobs();
                var cancelDialog = Assert.Single(window.OwnedWindows);
                cancelDialog.Close(false); Dispatcher.UIThread.RunJobs();
                Assert.True(window.IsVisible);
                window.Close(); Dispatcher.UIThread.RunJobs();
                Assert.Single(window.OwnedWindows).Close(true); Dispatcher.UIThread.RunJobs();
                Assert.False(window.IsVisible);
                return true;
            }
            finally { window.Close(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }, CancellationToken.None);
    }
}
