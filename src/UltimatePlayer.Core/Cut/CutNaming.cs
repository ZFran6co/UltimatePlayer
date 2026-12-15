namespace UltimatePlayer.Core.Cut;

/// <summary>
/// Noms des fichiers produits par le Cut : <c>Clip.mp4</c> donne <c>Clip_cut.mp4</c>, puis
/// <c>Clip_cut_2.mp4</c>, <c>Clip_cut_3.mp4</c>… Un fichier existant n'est jamais écrasé.
/// Le fichier temporaire, dans le même dossier, est <c>Clip_cut.tmp.mp4</c> (ignoré par la liste de lecture).
/// </summary>
public static class CutNaming
{
    public const string Suffix = "_cut";

    /// <summary>Premier nom libre pour le clip découpé, dans le dossier de l'original, avec la même extension.</summary>
    public static string GetAvailableOutputPath(string sourcePath, Func<string, bool> exists)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourcePath);
        ArgumentNullException.ThrowIfNull(exists);
        var directory = Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(sourcePath);
        var extension = Path.GetExtension(sourcePath);

        var candidate = Path.Combine(directory, stem + Suffix + extension);
        for (var n = 2; exists(candidate); n++)
        {
            candidate = Path.Combine(directory, $"{stem}{Suffix}_{n}{extension}");
        }

        return candidate;
    }

    /// <summary>Fichier temporaire libre pour <paramref name="outputPath"/> : <c>nom.tmp.ext</c>, sinon <c>nom.2.tmp.ext</c>…</summary>
    public static string GetTemporaryPath(string outputPath, Func<string, bool> exists)
    {
        ArgumentException.ThrowIfNullOrEmpty(outputPath);
        ArgumentNullException.ThrowIfNull(exists);
        var directory = Path.GetDirectoryName(outputPath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(outputPath);
        var extension = Path.GetExtension(outputPath);

        var candidate = Path.Combine(directory, $"{stem}.tmp{extension}");
        for (var n = 2; exists(candidate); n++)
        {
            candidate = Path.Combine(directory, $"{stem}.{n}.tmp{extension}");
        }

        return candidate;
    }
}
