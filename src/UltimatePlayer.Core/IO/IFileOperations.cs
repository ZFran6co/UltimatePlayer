namespace UltimatePlayer.Core.IO;

/// <summary>Opérations disque utilisées par la suppression de l'original (abstraites pour les tests).</summary>
public interface IFileOperations
{
    bool FileExists(string path);

    long GetLength(string path);

    /// <summary>Suppression définitive (sans Corbeille).</summary>
    void DeleteFile(string path);
}

/// <summary>Implémentation réelle sur le disque.</summary>
public sealed class FileOperations : IFileOperations
{
    public static FileOperations Instance { get; } = new();

    public bool FileExists(string path) => File.Exists(path);

    public long GetLength(string path) => new FileInfo(path).Length;

    public void DeleteFile(string path) => File.Delete(path);
}
