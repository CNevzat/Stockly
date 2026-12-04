using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Stockly.Infrastructure;
using Serilog;
namespace Stockly.Desktop;

public partial class App : Avalonia.Application
{
    internal static string? StartupError { get; set; }
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (StartupError is not null)
            {
                desktop.MainWindow = new Avalonia.Controls.Window { Title = "Stockly", Width = 480, Height = 180, Content = new Avalonia.Controls.TextBlock { Text = StartupError, Margin = new Thickness(24), TextWrapping = Avalonia.Media.TextWrapping.Wrap } };
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var dataRoot = AppPaths.Root;
            var path = Path.Combine(dataRoot, "Data", "stockly.db");
            var logPath = Path.Combine(dataRoot, "Logs", "stockly-.log");
            Log.Logger = new LoggerConfiguration().WriteTo.File(logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7).CreateLogger();
            desktop.Exit += (_, _) => Log.CloseAndFlush();
            var firstRun = !File.Exists(path);
            var store = new SqliteProductStore(path);
            var model = new MainWindowViewModel(store, store.InitializeAsync) { ShowWelcome = firstRun };
            desktop.MainWindow = new MainWindow { DataContext = model };
            desktop.MainWindow.Opened += async (_, _) => await model.LoadCommand.ExecuteAsync(null);
        }
        base.OnFrameworkInitializationCompleted();
    }
}

