using Avalonia;
namespace Stockly.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        FileStream? instanceLock = null;
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            instanceLock = new FileStream(Path.Combine(AppPaths.Root, "stockly.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) { App.StartupError = "Stockly aynı envanter için zaten açık olabilir. Diğer pencereyi kapatıp tekrar deneyin."; }
        catch (UnauthorizedAccessException) { App.StartupError = "Stockly veri klasörüne erişemiyor. Klasör izinlerini kontrol edin."; }
        try { BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); }
        finally { instanceLock?.Dispose(); }
    }
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}

