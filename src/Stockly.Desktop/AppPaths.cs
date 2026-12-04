namespace Stockly.Desktop;

internal static class AppPaths
{
    public static string Root => Environment.GetEnvironmentVariable("STOCKLY_DATA_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Stockly");
}
