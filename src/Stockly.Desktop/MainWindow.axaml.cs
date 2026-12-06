using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
namespace Stockly.Desktop;

public partial class MainWindow : Window
{
    private MainWindowViewModel? observedModel;
    private bool closeApproved;
    private bool closePending;
    public MainWindow()
    {
        InitializeComponent();
        Closing += async (_, args) =>
        {
            if (closeApproved || DataContext is not MainWindowViewModel model) return;
            args.Cancel = true;
            if (closePending) return;
            closePending = true;
            try
            {
                if (await model.RequestCloseAsync()) { closeApproved = true; Close(); }
            }
            finally { closePending = false; }
        };
        DataContextChanged += (_, _) =>
        {
            if (observedModel is not null) observedModel.PropertyChanged -= OnModelPropertyChanged;
            observedModel = DataContext as MainWindowViewModel;
            if (observedModel is not null)
            {
                observedModel.ConfirmAsync = ConfirmAsync; observedModel.ChooseFileAsync = ChooseFileAsync; observedModel.RestoreChoiceAsync = RestoreChoiceAsync;
                observedModel.PropertyChanged += OnModelPropertyChanged;
            }
        };
    }
    private void OnModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.ProductStep) or nameof(MainWindowViewModel.ShowProductList) or nameof(MainWindowViewModel.ShowProductDetails))
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (this.FindControl<ScrollViewer>("ProductEditorScroll") is { } scroll) scroll.Offset = default;
            }, Avalonia.Threading.DispatcherPriority.Loaded);
    }
    private async Task<string?> ChooseFileAsync(string format, bool save)
    {
        var extensions = format == "import" ? new[] { "csv", "xlsx" } : format == "photo" ? new[] { "jpg", "jpeg", "png" } : new[] { format };
        var filter = new Avalonia.Platform.Storage.FilePickerFileType(format.ToUpperInvariant()) { Patterns = extensions.Select(x => "*." + x).ToArray() };
        if (save)
        {
            var file = await StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = "Dosyayı kaydet",
                SuggestedFileName = $"Stockly_{DateTime.Now:yyyyMMdd_HHmmss}.{format}",
                DefaultExtension = format,
                ShowOverwritePrompt = true,
                FileTypeChoices = [filter]
            });
            return file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
        }
        var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions { Title = "Dosya seç", AllowMultiple = false, FileTypeFilter = [filter] });
        return files.Count == 0 ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(files[0]);
    }
    private async Task<int> RestoreChoiceAsync()
    {
        var dialog = new Window { Title = "Mevcut envanter değiştirilecek", Width = 560, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var cancel = new Button { Content = "İptal" }; var backup = new Button { Content = "Önce yedek al" }; var restore = new Button { Content = "Geri yükle" };
        cancel.Click += (_, _) => dialog.Close(0); backup.Click += (_, _) => dialog.Close(1); restore.Click += (_, _) => dialog.Close(2);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 18,
            Children =
        {
            new TextBlock { Text = "Yedek, mevcut ürünlerin ve işlem geçmişinin yerini alacak. Veriler birleştirilmez. İsterseniz önce mevcut envanteri elle yedekleyebilirsiniz.", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { cancel, backup, restore } }
        }
        };
        return await dialog.ShowDialog<int>(this);
    }
    private async Task<bool> ConfirmAsync(string message)
    {
        var dialog = new Window { Title = "İşlem onayı", Width = 460, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var cancel = new Button { Content = "İptal" };
        var confirm = new Button { Content = "Onayla" };
        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 18,
            Children =
        {
            new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { cancel, confirm } }
        }
        };
        return await dialog.ShowDialog<bool>(this);
    }
}
