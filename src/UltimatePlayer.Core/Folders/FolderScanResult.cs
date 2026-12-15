using UltimatePlayer.Core.Playlist;

namespace UltimatePlayer.Core.Folders;

/// <summary>Résultat de l'analyse d'un dossier : la liste des fichiers ou la raison de l'échec.</summary>
public sealed record FolderScanResult(string FolderPath, IReadOnlyList<FileEntry> Entries, string? Error)
{
    public bool Succeeded => Error is null;
}
