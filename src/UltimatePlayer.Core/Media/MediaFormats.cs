using System.Collections.Frozen;

namespace UltimatePlayer.Core.Media;

/// <summary>
/// Extensions gérées, par catégorie, et règles d'exclusion des fichiers temporaires.
/// La reconnaissance de l'extension ne vaut pas compatibilité : seule la lecture réelle le prouve.
/// </summary>
public static class MediaFormats
{
    public static FrozenSet<string> VideoExtensions { get; } = Create(
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".mpg", ".mpeg", ".ts", ".m4v");

    public static FrozenSet<string> AnimationExtensions { get; } = Create(".gif");

    public static FrozenSet<string> AudioExtensions { get; } = Create(
        ".mp3", ".m4a", ".aac", ".flac", ".wav", ".ogg", ".opus", ".wma");

    public static FrozenSet<string> ImageExtensions { get; } = Create(
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".avif", ".heic");

    /// <summary>Extensions découpables par le Cut (vidéos uniquement, pas les GIF ni l'audio).</summary>
    public static FrozenSet<string> CuttableExtensions => VideoExtensions;

    /// <summary>Toutes les extensions gérées, dans l'ordre vidéo, animation, audio, image.</summary>
    public static IReadOnlyList<string> AllExtensions { get; } =
    [
        .. VideoExtensions.Order(StringComparer.Ordinal),
        .. AnimationExtensions.Order(StringComparer.Ordinal),
        .. AudioExtensions.Order(StringComparer.Ordinal),
        .. ImageExtensions.Order(StringComparer.Ordinal),
    ];

    private static readonly FrozenSet<string> TemporaryExtensions = Create(".tmp", ".part", ".crdownload");

    /// <summary>Catégorie d'un chemin ou d'un nom de fichier, d'après son extension.</summary>
    public static MediaKind GetKind(string pathOrFileName)
    {
        ArgumentNullException.ThrowIfNull(pathOrFileName);
        var extension = Path.GetExtension(pathOrFileName);
        if (extension.Length == 0)
        {
            return MediaKind.Unsupported;
        }

        if (VideoExtensions.Contains(extension))
        {
            return MediaKind.Video;
        }

        if (AnimationExtensions.Contains(extension))
        {
            return MediaKind.Animation;
        }

        if (AudioExtensions.Contains(extension))
        {
            return MediaKind.Audio;
        }

        return ImageExtensions.Contains(extension) ? MediaKind.Image : MediaKind.Unsupported;
    }

    /// <summary>Vrai si l'extension est gérée et que le nom n'est pas celui d'un fichier temporaire.</summary>
    public static bool IsPlayable(string pathOrFileName) =>
        GetKind(pathOrFileName) != MediaKind.Unsupported && !IsTemporaryOrPartial(pathOrFileName);

    /// <summary>Vrai pour une vidéo que le Cut peut découper.</summary>
    public static bool IsCuttable(string path) => GetKind(path) == MediaKind.Video;

    /// <summary>
    /// Fichiers temporaires ou en cours d'écriture, toujours ignorés : <c>.tmp</c>, <c>.part</c>,
    /// <c>.crdownload</c> et les noms <c>*.tmp.*</c> produits par le Cut.
    /// </summary>
    public static bool IsTemporaryOrPartial(string pathOrFileName)
    {
        ArgumentNullException.ThrowIfNull(pathOrFileName);
        var fileName = Path.GetFileName(pathOrFileName);
        if (TemporaryExtensions.Contains(Path.GetExtension(fileName)))
        {
            return true;
        }

        return fileName.Contains(".tmp.", StringComparison.OrdinalIgnoreCase);
    }

    private static FrozenSet<string> Create(params string[] extensions) =>
        extensions.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
