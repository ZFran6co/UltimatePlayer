using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using Microsoft.Win32;
using UltimatePlayer.Core;
using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Core.Updates;

namespace UltimatePlayer.App.Infrastructure;

/// <summary>
/// Mises à jour depuis les releases GitHub d'Ultimate Player, seulement à la demande (bouton des réglages) : rien n'est
/// envoyé d'autre qu'une requête HTTPS anonyme à GitHub. L'installateur téléchargé n'est lancé que si sa taille et son
/// empreinte SHA-256 correspondent à celles publiées avec la release ; il installe par-dessus la version en place (les
/// réglages, dans %APPDATA%, ne sont pas touchés) puis relance l'application.
/// </summary>
internal sealed class UpdateService(IAppLogger logger, string currentVersion)
{
    /// <summary>Identifiant de l'installateur (AppId d'Inno Setup), pour reconnaître une copie installée.</summary>
    private const string InstallerKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F1D3C2A-8B4E-4F7A-9C21-5D0E8A7B3F64}_is1";

    private static readonly Lazy<HttpClient> Http = new(() =>
    {
        var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("UltimatePlayer-update");
        return client;
    });

    public static string UpdatesDirectory => Path.Combine(AppPaths.LocalDirectory, "updates");

    private static string PendingMarker => Path.Combine(UpdatesDirectory, "installation-en-cours.txt");

    /// <summary>Essai à blanc (tests) : téléchargement et vérification, sans lancer l'installateur.</summary>
    public static bool DryRun => Environment.GetEnvironmentVariable("ULTIMATEPLAYER_UPDATE_DRYRUN") == "1";

    /// <summary>Dernière version stable si elle est plus récente que celle en service, sinon null.</summary>
    public async Task<UpdateRelease?> CheckAsync(CancellationToken cancellation)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) || !Environment.Is64BitOperatingSystem)
        {
            throw new UpdateException(UpdateFailure.Incompatible, "Ce Windows ne peut pas installer les nouvelles versions (Windows 10 1809 x64 ou plus récent requis).");
        }

        string json;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, UpdateCatalog.LatestReleaseApi);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await Http.Value.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                logger.Info("Mises à jour : aucune version publiée.");
                return null;
            }

            response.EnsureSuccessStatusCode();
            json = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellation.IsCancellationRequested)
        {
            throw new UpdateException(UpdateFailure.Connection, "GitHub ne répond pas. Vérifiez la connexion à Internet.", ex);
        }

        // Une version qui n'est pas plus récente n'est pas examinée plus loin (ses fichiers peuvent être en cours d'ajout).
        var published = UpdateCatalog.ReadVersion(json);
        logger.Info($"Mises à jour : dernière version publiée {published}, version en service {currentVersion}.");
        return UpdateCatalog.IsNewer(published, currentVersion) ? UpdateCatalog.Parse(json) : null;
    }

    /// <summary>Télécharge l'installateur, vérifie taille et empreinte, et rend son chemin (supprimé s'il ne correspond pas).</summary>
    public async Task<string> DownloadAsync(UpdateRelease release, IProgress<double> progress, CancellationToken cancellation)
    {
        var folder = Path.Combine(UpdatesDirectory, release.Version);
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, release.InstallerName);
        var partial = target + ".part";
        try
        {
            var checksums = await Http.Value.GetStringAsync(release.ChecksumsUrl, cancellation).ConfigureAwait(false);
            var expected = UpdateCatalog.ExpectedHash(checksums, release.InstallerName)
                ?? throw new UpdateException(UpdateFailure.Verification, $"Aucune empreinte publiée pour {release.InstallerName} : installation refusée.");

            using (var response = await Http.Value.GetAsync(release.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
                await using var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
                var buffer = new byte[1 << 16];
                long done = 0;
                var shown = -1;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
                    done += read;

                    // Un avis par point de pourcentage seulement : un par bloc lu (des milliers) saturerait l'interface.
                    var percent = release.InstallerSize > 0 ? (int)Math.Min(100, done * 100 / release.InstallerSize) : 0;
                    if (percent != shown)
                    {
                        shown = percent;
                        progress.Report(percent / 100.0);
                    }
                }
            }

            var size = new FileInfo(partial).Length;
            if (size != release.InstallerSize)
            {
                throw new UpdateException(UpdateFailure.Verification, $"Taille inattendue de l'installateur ({size} octets au lieu de {release.InstallerSize}).");
            }

            string actual;
            await using (var stream = File.OpenRead(partial))
            {
                actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation).ConfigureAwait(false));
            }

            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                throw new UpdateException(UpdateFailure.Verification, "L'empreinte de l'installateur ne correspond pas à celle publiée : fichier supprimé, rien n'a été installé.");
            }

            File.Move(partial, target, overwrite: true);
            logger.Info($"Mises à jour : {release.InstallerName} téléchargé et vérifié (SHA-256 {actual}).");
            return target;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !cancellation.IsCancellationRequested)
        {
            throw new UpdateException(UpdateFailure.Connection, "Téléchargement interrompu. Réessayez.", ex);
        }
        finally
        {
            TryDelete(partial);
        }
    }

    /// <summary>Vrai si l'application tourne depuis son installation (et non depuis la version portable).</summary>
    public static bool IsInstalledCopy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(InstallerKey);
            var location = key?.GetValue("InstallLocation") as string;
            return !string.IsNullOrEmpty(location)
                && string.Equals(Path.GetFullPath(location).TrimEnd('\\'), Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Lance l'installateur vérifié en mode silencieux : il ferme Ultimate Player si besoin, installe par-dessus la version
    /// en place, puis relance l'application (/relaunch=1). L'ancienne installation n'est remplacée que par l'installateur.
    /// </summary>
    public void StartInstaller(string installer, string version)
    {
        File.WriteAllText(PendingMarker, version);
        var start = new ProcessStartInfo(installer, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /relaunch=1")
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(installer) ?? UpdatesDirectory,
        };
        Process.Start(start);
        logger.Info($"Mises à jour : installateur {version} lancé ; fermeture de l'application.");
    }

    /// <summary>Après une mise à jour : la version installée si elle est en service (l'indicateur est alors effacé).</summary>
    public string? TakeCompletedUpdate()
    {
        try
        {
            if (!File.Exists(PendingMarker))
            {
                return null;
            }

            var expected = File.ReadAllText(PendingMarker).Trim();
            File.Delete(PendingMarker);
            CleanDownloads();
            return UpdateCatalog.CompareVersions(currentVersion, expected) >= 0 ? expected : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void CleanDownloads()
    {
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(UpdatesDirectory))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nettoyage au prochain passage.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Page de la release dans le navigateur (version portable : nouvelle archive à télécharger).</summary>
    public static void OpenPage(Uri page) => Process.Start(new ProcessStartInfo(page.ToString()) { UseShellExecute = true });
}
