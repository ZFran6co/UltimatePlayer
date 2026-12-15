using UltimatePlayer.Core.Playlist;

namespace UltimatePlayer.Core.Folders;

public enum FolderChangeKind
{
    /// <summary>Fichier apparu ou modifié : <see cref="FolderChange.Entry"/> est renseigné.</summary>
    AddedOrUpdated,

    /// <summary>Fichier disparu.</summary>
    Removed,

    /// <summary>Fichier renommé : <see cref="FolderChange.OldPath"/> devient <see cref="FolderChange.Entry"/>.</summary>
    Renamed,
}

/// <summary>Changement constaté dans le dossier surveillé, après vérification sur le disque.</summary>
public sealed record FolderChange(FolderChangeKind Kind, string Path, FileEntry? Entry = null, string? OldPath = null)
{
    /// <summary>Applique le changement à la liste de lecture.</summary>
    public PlaylistUpdate ApplyTo(MediaPlaylist playlist)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        return Kind switch
        {
            FolderChangeKind.AddedOrUpdated => playlist.AddOrUpdate(Entry!.Value),
            FolderChangeKind.Removed => playlist.Remove(Path),
            FolderChangeKind.Renamed => playlist.Rename(OldPath!, Entry!.Value),
            _ => PlaylistUpdate.None,
        };
    }
}
