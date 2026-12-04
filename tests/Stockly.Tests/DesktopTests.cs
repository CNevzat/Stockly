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
                var nameInput = window.GetVisualDescendants().OfType<TextBox>().Single(x => x.MaxLength == 200 && x.PlaceholderText is null);
                nameInput.Focus(); window.KeyTextInput("Kargaburun");
                Assert.Equal("Kargaburun", model.ProductName);
                var saveButton = window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, "Ürünü kaydet"));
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
                var tabs = window.GetVisualDescendants().OfType<TabControl>().Single();
                for (var i = 0; i < tabs.Items.Count; i++) { tabs.SelectedIndex = i; Dispatcher.UIThread.RunJobs(); Assert.NotNull(tabs.SelectedContent); }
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
