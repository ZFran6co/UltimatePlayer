using UltimatePlayer.Core.Media;

namespace UltimatePlayer.Core.Playlist;

/// <summary>Élément de la liste de lecture temporaire.</summary>
public sealed record PlaylistItem(string Path, DateTime LastWriteTimeUtc)
{
    public string FileName { get; } = System.IO.Path.GetFileName(Path);

    public MediaKind Kind { get; } = MediaFormats.GetKind(Path);

    public static PlaylistItem From(FileEntry entry) => new(entry.Path, entry.LastWriteTimeUtc);
}
