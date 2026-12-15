namespace UltimatePlayer.Core.Media;

/// <summary>Catégorie d'un fichier, déduite de son extension.</summary>
public enum MediaKind
{
    /// <summary>Extension non gérée.</summary>
    Unsupported,

    /// <summary>Vidéo lue par le moteur multimédia.</summary>
    Video,

    /// <summary>Audio lu par le moteur multimédia (écran sombre avec le nom du fichier).</summary>
    Audio,

    /// <summary>Photo décodée par WIC (ou une bibliothèque de repli).</summary>
    Image,

    /// <summary>
    /// GIF : lu par le moteur vidéo en boucle s'il est animé, affiché comme une photo s'il n'a qu'une image.
    /// </summary>
    Animation,
}
