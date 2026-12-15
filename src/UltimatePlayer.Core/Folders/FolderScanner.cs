using System.IO.Enumeration;
using UltimatePlayer.Core.Media;
using UltimatePlayer.Core.Playlist;

namespace UltimatePlayer.Core.Folders;

/// <summary>
/// Analyse du dossier du fichier ouvert : vidéos, audios et images, sans les sous-dossiers,
/// sans les fichiers temporaires. Ne lit que les noms et dates (ni miniatures ni durées).
/// À appeler hors du thread d'interface.
/// </summary>
public static class FolderScanner
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,
        AttributesToSkip = 0,
        MatchType = MatchType.Simple,
    };

    /// <summary>Liste les fichiers lisibles du dossier. Les fichiers masqués ou système sont ignorés, sauf <paramref name="alwaysInclude"/>.</summary>
    public static FolderScanResult Scan(string folderPath, string? alwaysInclude = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(folderPath);
        try
        {
            var entries = new List<FileEntry>(capacity: 256);
            var enumerable = new FileSystemEnumerable<FileEntry>(
                folderPath,
                static (ref FileSystemEntry entry) => new FileEntry(entry.ToFullPath(), entry.LastWriteTimeUtc.UtcDateTime),
                Options)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                {
                    if (entry.IsDirectory)
                    {
                        return false;
                    }

                    var name = entry.FileName.ToString();
                    if (!MediaFormats.IsPlayable(name))
                    {
                        return false;
                    }

                    if ((entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                    {
                        return alwaysInclude is not null && PathComparison.AreSame(entry.ToFullPath(), alwaysInclude);
                    }

                    return true;
                },
            };

            foreach (var entry in enumerable)
            {
                cancellationToken.ThrowIfCancellationRequested();
                entries.Add(entry);
            }

            return new FolderScanResult(folderPath, entries, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            return new FolderScanResult(folderPath, [], DescribeError(ex));
        }
    }

    internal static string DescribeError(Exception ex) => ex switch
    {
        DirectoryNotFoundException => "Dossier introuvable ou inaccessible (clé USB retirée, disque réseau coupé ?).",
        UnauthorizedAccessException => "Accès au dossier refusé.",
        _ => $"Dossier inaccessible : {ex.Message}",
    };
}
