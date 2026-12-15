using System.Diagnostics;
using Microsoft.Win32;
using UltimatePlayer.Core.Media;

namespace UltimatePlayer.Windows;

/// <summary>
/// Associations de fichiers. L'installateur enregistre UltimatePlayer comme application capable d'ouvrir
/// les extensions gérées (ProgID, Capabilities, RegisteredApplications dans HKCU). Windows 10 et 11
/// interdisent à une application de se déclarer lecteur par défaut : l'utilisateur le choisit dans
/// les Applications par défaut, que ce service ouvre.
/// </summary>
public static class FileAssociations
{
    public const string RegisteredAppName = "UltimatePlayer";
    public const string CapabilitiesKey = @"Software\UltimatePlayer\Capabilities";

    /// <summary>Extensions déclarées, regroupées pour l'affichage dans les réglages.</summary>
    public static IReadOnlyList<(string Category, IReadOnlyList<string> Extensions)> Groups { get; } =
    [
        ("Vidéo", [.. MediaFormats.VideoExtensions.Order(StringComparer.Ordinal)]),
        ("Animation", [.. MediaFormats.AnimationExtensions]),
        ("Audio", [.. MediaFormats.AudioExtensions.Order(StringComparer.Ordinal)]),
        ("Image", [.. MediaFormats.ImageExtensions.Order(StringComparer.Ordinal)]),
    ];

    /// <summary>Vrai si l'installateur a enregistré l'application (absent pour la version portable).</summary>
    public static bool IsRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications");
            return key?.GetValue(RegisteredAppName) is string;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Ouvre les Applications par défaut de Windows, si possible directement sur la page d'UltimatePlayer
    /// (Windows 11), sinon sur la page générale.
    /// </summary>
    public static void OpenDefaultAppsSettings()
    {
        var uris = new[]
        {
            $"ms-settings:defaultapps?registeredAppUser={Uri.EscapeDataString(RegisteredAppName)}",
            "ms-settings:defaultapps",
        };

        foreach (var uri in uris)
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                return;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // Essai suivant.
            }
        }
    }

    /// <summary>Prévient l'Explorateur que les associations ont changé.</summary>
    public static void NotifyShell() =>
        NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
}
