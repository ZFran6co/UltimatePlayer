namespace UltimatePlayer.Tests.Helpers;

/// <summary>Dossier temporaire supprimé à la fin du test.</summary>
public sealed class TempDirectory : IDisposable
{
    public TempDirectory(string? name = null)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "UltimatePlayerTests", (name ?? "t") + "_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>Crée un fichier (contenu factice) avec une date de modification optionnelle.</summary>
    public string Touch(string name, DateTime? lastWriteUtc = null, string content = "x")
    {
        var path = File(name);
        System.IO.File.WriteAllText(path, content);
        if (lastWriteUtc is { } date)
        {
            System.IO.File.SetLastWriteTimeUtc(path, date);
        }

        return path;
    }

    public string[] FileNames() => Directory.GetFiles(Path).Select(System.IO.Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray()!;

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
