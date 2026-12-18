using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UltimatePlayer.Core.Updates;

/// <summary>Cause d'un échec de mise à jour, pour un message clair.</summary>
public enum UpdateFailure
{
    /// <summary>GitHub injoignable, délai dépassé, téléchargement interrompu.</summary>
    Connection,

    /// <summary>Réponse inattendue, empreinte absente ou différente, taille incorrecte.</summary>
    Verification,

    /// <summary>Aucun installateur Windows x64 dans la version publiée, ou système trop ancien.</summary>
    Incompatible,
}

public sealed class UpdateException(UpdateFailure failure, string message, Exception? inner = null) : Exception(message, inner)
{
    public UpdateFailure Failure { get; } = failure;
}

/// <summary>Dernière version publiée, telle que décrite par GitHub.</summary>
/// <param name="Version">Numéro (« 0.5.0 »).</param>
/// <param name="PageUrl">Page de la release (notes de version).</param>
/// <param name="InstallerName">« UltimatePlayer-Setup-0.5.0.exe ».</param>
/// <param name="InstallerUrl">Adresse de téléchargement de l'installateur (github.com, ce dépôt).</param>
/// <param name="InstallerSize">Taille annoncée, vérifiée après téléchargement.</param>
/// <param name="ChecksumsUrl">SHA256SUMS.txt de la même release.</param>
public sealed record UpdateRelease(string Version, Uri PageUrl, string InstallerName, Uri InstallerUrl, long InstallerSize, Uri ChecksumsUrl);

/// <summary>
/// Source officielle des mises à jour : les releases publiques du dépôt GitHub d'Ultimate Player (installateur Inno Setup
/// par utilisateur et empreintes SHA-256 produits par la CI). Aucune autre source n'est acceptée.
/// </summary>
public static partial class UpdateCatalog
{
    public const string Owner = "ZFran6co";
    public const string Repository = "UltimatePlayer";
    public const string ChecksumsFile = "SHA256SUMS.txt";

    /// <summary>Dernière version stable (GitHub exclut les brouillons et les préversions de « latest »).</summary>
    public static Uri LatestReleaseApi { get; } = new($"https://api.github.com/repos/{Owner}/{Repository}/releases/latest");

    private static readonly string DownloadPrefix = $"/{Owner}/{Repository}/releases/download/";

    /// <summary>Numéro de la version annoncée (sans vérifier ses fichiers), pour savoir s'il faut aller plus loin.</summary>
    public static string ReadVersion(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var tag = document.RootElement.GetProperty("tag_name").GetString() ?? string.Empty;
            var version = tag.StartsWith('v') ? tag[1..] : tag;
            return VersionPattern().IsMatch(version)
                ? version
                : throw new UpdateException(UpdateFailure.Verification, $"Numéro de version inattendu : « {tag} ».");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new UpdateException(UpdateFailure.Verification, "Réponse de GitHub illisible.", ex);
        }
    }

    /// <summary>Lit la réponse de GitHub et vérifie qu'elle décrit une version installable, venue de ce dépôt.</summary>
    public static UpdateRelease Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.TryGetProperty("draft", out var draft) && draft.GetBoolean()
                || root.TryGetProperty("prerelease", out var pre) && pre.GetBoolean())
            {
                throw new UpdateException(UpdateFailure.Verification, "La version annoncée n'est pas une version stable.");
            }

            var tag = root.GetProperty("tag_name").GetString() ?? string.Empty;
            var version = tag.StartsWith('v') ? tag[1..] : tag;
            if (!VersionPattern().IsMatch(version))
            {
                throw new UpdateException(UpdateFailure.Verification, $"Numéro de version inattendu : « {tag} ».");
            }

            var page = new Uri(root.GetProperty("html_url").GetString() ?? string.Empty);
            var installerName = $"UltimatePlayer-Setup-{version}.exe";
            JsonElement? installer = null;
            JsonElement? checksums = null;
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString();
                if (string.Equals(name, installerName, StringComparison.Ordinal))
                {
                    installer = asset;
                }
                else if (string.Equals(name, ChecksumsFile, StringComparison.Ordinal))
                {
                    checksums = asset;
                }
            }

            if (installer is not { } setup)
            {
                throw new UpdateException(UpdateFailure.Incompatible, $"La version {version} ne contient pas d'installateur Windows ({installerName}).");
            }

            if (checksums is not { } sums)
            {
                throw new UpdateException(UpdateFailure.Verification, $"La version {version} ne publie pas d'empreintes ({ChecksumsFile}) : installation refusée.");
            }

            return new UpdateRelease(
                version,
                page,
                installerName,
                CheckDownloadUrl(setup.GetProperty("browser_download_url").GetString()),
                setup.GetProperty("size").GetInt64(),
                CheckDownloadUrl(sums.GetProperty("browser_download_url").GetString()));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or UriFormatException)
        {
            throw new UpdateException(UpdateFailure.Verification, "Réponse de GitHub illisible.", ex);
        }
    }

    /// <summary>Seuls les fichiers des releases de ce dépôt, en HTTPS sur github.com, sont téléchargés.</summary>
    private static Uri CheckDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith(DownloadPrefix, StringComparison.Ordinal))
        {
            throw new UpdateException(UpdateFailure.Verification, $"Adresse de téléchargement refusée : {url}");
        }

        return uri;
    }

    /// <summary>Vrai si <paramref name="candidate"/> est plus récente que <paramref name="current"/>.</summary>
    public static bool IsNewer(string candidate, string current) => CompareVersions(candidate, current) > 0;

    /// <summary>
    /// Comparaison de versions (1.2.3, 1.2.3-beta.1) : numéros, puis une préversion passe avant la version finale
    /// (0.0.0-ci.15 et 0.0.0-dev sont plus anciennes que toute version publiée).
    /// </summary>
    public static int CompareVersions(string a, string b)
    {
        var (coreA, preA) = Split(a);
        var (coreB, preB) = Split(b);
        for (var i = 0; i < 3; i++)
        {
            var c = coreA[i].CompareTo(coreB[i]);
            if (c != 0)
            {
                return c;
            }
        }

        if (preA.Length == 0 || preB.Length == 0)
        {
            return preB.Length.CompareTo(preA.Length) switch { > 0 => 1, < 0 => -1, _ => 0 };
        }

        var partsA = preA.Split('.');
        var partsB = preB.Split('.');
        for (var i = 0; i < Math.Min(partsA.Length, partsB.Length); i++)
        {
            var numericA = long.TryParse(partsA[i], NumberStyles.None, CultureInfo.InvariantCulture, out var na);
            var numericB = long.TryParse(partsB[i], NumberStyles.None, CultureInfo.InvariantCulture, out var nb);
            var c = (numericA, numericB) switch
            {
                (true, true) => na.CompareTo(nb),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(partsA[i], partsB[i]),
            };
            if (c != 0)
            {
                return Math.Sign(c);
            }
        }

        return partsA.Length.CompareTo(partsB.Length);

        static (int[] Core, string Pre) Split(string version)
        {
            var text = version.Trim().TrimStart('v').Split('+')[0];
            var dash = text.IndexOf('-', StringComparison.Ordinal);
            var core = dash >= 0 ? text[..dash] : text;
            var pre = dash >= 0 ? text[(dash + 1)..] : string.Empty;
            var numbers = new int[3];
            var parts = core.Split('.');
            for (var i = 0; i < 3 && i < parts.Length; i++)
            {
                _ = int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]);
            }

            return (numbers, pre);
        }
    }

    /// <summary>Empreinte SHA-256 annoncée pour <paramref name="fileName"/> dans un fichier SHA256SUMS (« empreinte  nom »).</summary>
    public static string? ExpectedHash(string checksums, string fileName)
    {
        foreach (var line in checksums.Split('\n'))
        {
            var match = ChecksumLine().Match(line.Trim());
            if (match.Success && string.Equals(match.Groups[2].Value, fileName, StringComparison.Ordinal))
            {
                return match.Groups[1].Value.ToLowerInvariant();
            }
        }

        return null;
    }

    [GeneratedRegex(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^([0-9a-fA-F]{64}) [ *]?(.+)$")]
    private static partial Regex ChecksumLine();
}
