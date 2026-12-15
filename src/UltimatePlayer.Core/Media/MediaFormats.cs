using System.Collections.Frozen;

namespace UltimatePlayer.Core.Media;

/// <summary>
/// Extensions gérées, par catégorie, et règles d'exclusion des fichiers temporaires.
/// La reconnaissance de l'extension ne vaut pas compatibilité : seule la lecture réelle le prouve.
/// </summary>
public static class MediaFormats
{
    /// <summary>
    /// Vidéos. Les conteneurs ajoutés en 0.2 (.mts, .m2ts, .3gp, .vob, .ogv, .asf) sont vérifiés par un décodage réel
    /// dans le test de fumée Windows (première image affichée par LibVLC).
    /// </summary>
    public static FrozenSet<string> VideoExtensions { get; } = Create(
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".mpg", ".mpeg", ".ts", ".m4v",
        ".mts", ".m2ts", ".3gp", ".vob", ".ogv", ".asf");

    public static FrozenSet<string> AnimationExtensions { get; } = Create(".gif");

    public static FrozenSet<string> AudioExtensions { get; } = Create(
        ".mp3", ".m4a", ".aac", ".flac", ".wav", ".ogg", ".opus", ".wma");

    public static FrozenSet<string> ImageExtensions { get; } = Create(
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".avif", ".heic");

    /// <summary>
    /// Images lisibles seulement si Windows a le codec correspondant (extensions HEIF et AV1 du Microsoft Store) :
    /// elles ne sont associées que si le codec est présent sur l'ordinateur.
    /// </summary>
    public static FrozenSet<string> CodecDependentExtensions { get; } = Create(".avif", ".heic");

    /// <summary>
    /// Extensions découpables par le Cut : les conteneurs vidéo couverts par les tests du Cut (copie et réencodage).
    /// Les conteneurs plus rares (.vob, .asf, .ogv, .3gp, .mts, .m2ts) se lisent mais ne se découpent pas.
    /// </summary>
    public static FrozenSet<string> CuttableExtensions { get; } = Create(
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".mpg", ".mpeg", ".ts", ".m4v");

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
    public static bool IsCuttable(string path) =>
        GetKind(path) == MediaKind.Video && CuttableExtensions.Contains(Path.GetExtension(path));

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
