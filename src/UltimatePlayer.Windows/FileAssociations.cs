using System.Diagnostics;
using Microsoft.Win32;
using UltimatePlayer.Core.Media;

namespace UltimatePlayer.Windows;

/// <summary>État d'une extension : Ultimate Player est-il le programme qui l'ouvre par défaut ?</summary>
public sealed record ExtensionDefault(string Extension, MediaKind Kind, bool IsDefault, string? CurrentHandler);

/// <summary>Résultat de l'enregistrement des associations.</summary>
public sealed record AssociationRegistration(bool Succeeded, int ExtensionCount, string? Error);

/// <summary>
/// Associations de fichiers, pour l'utilisateur courant (HKCU), par les mécanismes officiels de Windows :
/// ProgID, « Ouvrir avec », Capabilities et RegisteredApplications (voir <see cref="FileAssociationPlan"/>).
/// <para>
/// Windows 10 et 11 interdisent à une application de se déclarer lecteur par défaut (clé UserChoice protégée) :
/// Ultimate Player prépare ses associations, ouvre la page des applications par défaut, puis lit (sans rien écrire)
/// ce que Windows a réellement retenu pour chaque extension.
/// </para>
/// </summary>
public static class FileAssociations
{
    public const string RegisteredAppName = FileAssociationPlan.RegisteredAppName;
    public const string CapabilitiesKey = FileAssociationPlan.CapabilitiesKey;

    /// <summary>Extensions gérées, regroupées pour l'affichage.</summary>
    public static IReadOnlyList<(string Category, IReadOnlyList<string> Extensions)> Groups { get; } =
    [
        ("Vidéo", [.. MediaFormats.VideoExtensions.Order(StringComparer.Ordinal)]),
        ("Animation", [.. MediaFormats.AnimationExtensions]),
        ("Audio", [.. MediaFormats.AudioExtensions.Order(StringComparer.Ordinal)]),
        ("Image", [.. MediaFormats.ImageExtensions.Order(StringComparer.Ordinal)]),
    ];

    /// <summary>Vrai si l'application est enregistrée auprès de Windows (installateur ou bouton des réglages).</summary>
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

    /// <summary>AppId de l'installateur (Inno Setup) : clé de désinstallation « {AppId}_is1 » sous HKCU.</summary>
    public const string InstallerUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F1D3C2A-8B4E-4F7A-9C21-5D0E8A7B3F64}_is1";

    /// <summary>Vrai si cet exécutable est celui de l'installation (et non une copie portable).</summary>
    public static bool IsInstalledCopy(string executablePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(InstallerUninstallKey);
            if (key?.GetValue("InstallLocation") is not string location || string.IsNullOrWhiteSpace(location))
            {
                return false;
            }

            var directory = Path.GetDirectoryName(Path.GetFullPath(executablePath)) ?? string.Empty;
            return string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(location)),
                Path.TrimEndingDirectorySeparator(directory),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Extensions qu'Ultimate Player peut réellement ouvrir sur cet ordinateur : toutes celles de l'installateur, plus
    /// HEIC et AVIF si un décodeur Windows (WIC) les prend en charge.
    /// </summary>
    public static IReadOnlyList<string> SupportedExtensions()
    {
        var codecs = ImageCodecs.DecoderExtensions();
        return [.. MediaFormats.AllExtensions.Where(e => !MediaFormats.CodecDependentExtensions.Contains(e) || codecs.Contains(e))];
    }

    /// <summary>Écrit l'enregistrement complet sous HKCU pour cet exécutable, puis prévient l'Explorateur.</summary>
    public static AssociationRegistration Register(string executablePath, IReadOnlyList<string> extensions)
    {
        try
        {
            foreach (var value in FileAssociationPlan.Build(executablePath, extensions))
            {
                using var key = Registry.CurrentUser.CreateSubKey(value.Subkey, writable: true);
                key.SetValue(value.Name, value.Data, RegistryValueKind.String);
            }

            NotifyShell();
            return new AssociationRegistration(true, extensions.Count, null);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
        {
            return new AssociationRegistration(false, 0, ex.Message);
        }
    }

    /// <summary>Lit, pour chaque extension, le programme que Windows utilise réellement (aucune écriture).</summary>
    public static IReadOnlyList<ExtensionDefault> GetDefaults(IEnumerable<string> extensions, string ourExecutablePath)
    {
        var result = new List<ExtensionDefault>();
        foreach (var extension in extensions)
        {
            var progId = Query(NativeMethods.ASSOCSTR_PROGID, extension);
            var executable = Query(NativeMethods.ASSOCSTR_EXECUTABLE, extension);
            var isDefault = FileAssociationPlan.IsOurHandler(progId, executable, ourExecutablePath);
            result.Add(new ExtensionDefault(extension, MediaFormats.GetKind(extension), isDefault, progId ?? executable));
        }

        return result;
    }

    /// <summary>
    /// Ouvre les Applications par défaut de Windows, si possible directement sur la page d'Ultimate Player
    /// (Windows 11), sinon sur la page générale. Renvoie faux si aucune page n'a pu s'ouvrir.
    /// </summary>
    public static bool OpenDefaultAppsSettings()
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
                return true;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // Essai suivant.
            }
        }

        return false;
    }

    /// <summary>Prévient l'Explorateur que les associations ont changé.</summary>
    public static void NotifyShell() =>
        NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);

    private static unsafe string? Query(uint what, string extension)
    {
        const int E_POINTER = unchecked((int)0x80004003);
        var size = 512u;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var buffer = new char[size];
            fixed (char* pointer = buffer)
            {
                var length = size;
                var hr = NativeMethods.AssocQueryString(
                    NativeMethods.ASSOCF_NOTRUNCATE | NativeMethods.ASSOCF_INIT_IGNOREUNKNOWN, what, extension, null, pointer, ref length);
                if (hr == 0)
                {
                    var text = new string(buffer, 0, (int)Math.Max(0, length - 1));
                    return string.IsNullOrWhiteSpace(text) ? null : text;
                }

                if (hr != E_POINTER)
                {
                    return null; // Pas d'association (ou type inconnu de Windows).
                }

                size = Math.Max(length, size * 4);
            }
        }

        return null;
    }
}
