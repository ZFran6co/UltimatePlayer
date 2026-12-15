namespace UltimatePlayer.Core;

/// <summary>Emplacements des fichiers de l'application (réglages, journal).</summary>
public static class AppPaths
{
    public const string AppName = "UltimatePlayer";

    /// <summary>%APPDATA%\UltimatePlayer</summary>
    public static string RoamingDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    /// <summary>%LOCALAPPDATA%\UltimatePlayer</summary>
    public static string LocalDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);

    /// <summary>%APPDATA%\UltimatePlayer\settings.json</summary>
    public static string SettingsFile => Path.Combine(RoamingDirectory, "settings.json");

    /// <summary>%LOCALAPPDATA%\UltimatePlayer\logs</summary>
    public static string LogDirectory => Path.Combine(LocalDirectory, "logs");
}
