namespace UltimatePlayer.Core.Playlist;

/// <summary>Fichier trouvé dans le dossier : chemin complet et date de modification (pour le tri par date).</summary>
public readonly record struct FileEntry(string Path, DateTime LastWriteTimeUtc)
{
    /// <summary>Lit la date de modification sur le disque ; <c>null</c> si le fichier n'existe plus.</summary>
    public static FileEntry? FromDisk(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileEntry(info.FullName, info.LastWriteTimeUtc) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
