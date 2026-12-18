using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.Media;

/// <summary>Options d'ouverture d'un média.</summary>
/// <param name="SoftwareDecoding">Accélération matérielle désactivée pour ce fichier.</param>
/// <param name="Loop">Lecture en boucle sans réouverture (GIF animés).</param>
/// <param name="StartPaused">Ouvre sans démarrer la lecture.</param>
/// <param name="Rate">Vitesse appliquée dès l'ouverture.</param>
/// <param name="StartTime">Position de départ.</param>
/// <param name="ExtraOptions">Options LibVLC supplémentaires (réglage avancé).</param>
public sealed record MediaOpenOptions(
    bool SoftwareDecoding = false,
    bool Loop = false,
    bool StartPaused = false,
    double Rate = 1.0,
    TimeSpan? StartTime = null,
    IReadOnlyList<string>? ExtraOptions = null);

/// <summary>État de lecture du média courant.</summary>
public enum MediaState
{
    Idle,
    Opening,
    Playing,
    Paused,
    Ended,
    Stopped,
    Error,
}

/// <summary>Erreur de lecture.</summary>
/// <summary>
/// Taille de l'image décodée (telle qu'enregistrée), forme de ses pixels (SAR) et orientation (vidéos de téléphone
/// enregistrées couchées), connues à la première image.
/// </summary>
public sealed record VideoGeometry(int Width, int Height, int SarNum, int SarDen, VideoOrientation Orientation = VideoOrientation.TopLeft);

public sealed class MediaErrorEventArgs(string path, string message) : EventArgs
{
    public string Path { get; } = path;

    public string Message { get; } = message;
}

/// <summary>
/// Moteur de lecture : mpv (par défaut depuis la v0.5) ou LibVLC (moteur de secours), au choix dans les réglages,
/// sans changer l'interface utilisateur.
/// <para>
/// Toutes les méthodes s'appellent depuis le thread d'interface et ne bloquent jamais : les appels au
/// moteur natif sont exécutés sur un thread dédié. Tous les événements sont levés sur le thread d'interface,
/// et uniquement pour le média courant (ceux d'un média remplacé sont ignorés).
/// </para>
/// </summary>
public interface IMediaEngine : IDisposable
{
    /// <summary>Nom du moteur, pour l'affichage et le journal (« mpv », « LibVLC »).</summary>
    string Name { get; }

    /// <summary>Initialisation du moteur (une seule fois, au démarrage, en parallèle de l'analyse du dossier).</summary>
    Task InitializeAsync();

    bool IsInitialized { get; }

    /// <summary>Attache la sortie vidéo à une fenêtre native.</summary>
    void AttachVideoOutput(IntPtr windowHandle);

    /// <summary>Ouvre et lit un fichier en réutilisant le même lecteur.</summary>
    void Open(string path, MediaOpenOptions options);

    /// <summary>Prépare un fichier voisin à l'avance (lecture anticipée pour le cache disque), sans démarrer la lecture.</summary>
    void Prepare(string path);

    void Play();

    void Pause();

    /// <summary>Arrête la lecture et relâche le fichier courant.</summary>
    void Stop();

    /// <summary>
    /// Se termine quand toutes les commandes déjà demandées ont été exécutées par le moteur natif
    /// (par exemple : après <see cref="Stop"/>, le fichier n'est plus ouvert).
    /// </summary>
    Task WhenIdleAsync();

    /// <summary>Journalise les étapes internes d'une ouverture (journal des performances).</summary>
    bool LogTimings { get; set; }

    /// <summary>
    /// Après un changement de vitesse effectif, relance la piste audio pour jeter le son préparé à l'avance à l'ancienne
    /// vitesse ; la position et la vidéo ne sont pas touchées (voir <c>AppSettings.SpeedChangeResync</c>).
    /// </summary>
    bool ResyncOnRateChange { get; set; }

    /// <summary>Taille de la vidéo courante (null tant qu'elle n'est pas connue, ou pour un son).</summary>
    VideoGeometry? VideoGeometry { get; }

    /// <summary>
    /// Zoom de la vidéo : agrandissement et déplacement de l'image dans la zone d'affichage (mpv), ou recadrage (LibVLC) ;
    /// null revient à l'image entière. Appliqué par la sortie vidéo, sans toucher au décodage. Les demandes rapprochées
    /// sont fusionnées. Chaque ouverture de fichier repart de l'image entière.
    /// </summary>
    void SetZoom(ZoomView? view);

    /// <summary>
    /// Miniature de l'image affichée (fichier PNG temporaire de la largeur demandée), pour la mini-carte du zoom ;
    /// null si elle n'a pas pu être prise. Demandée avant tout recadrage, elle montre l'image entière.
    /// </summary>
    Task<string?> CaptureThumbnailAsync(int width);

    /// <summary>Recommence le média courant depuis le début (boucle du clip).</summary>
    void Restart();

    /// <summary>Déplacement (les demandes rapprochées sont fusionnées).</summary>
    void Seek(TimeSpan position);

    /// <summary>Vitesse de lecture, changée sans interrompre la lecture.</summary>
    void SetRate(double rate);

    /// <summary>
    /// Image par image : met la lecture en pause et affiche l'image suivante (<paramref name="forward"/>) ou précédente.
    /// Les appuis successifs avancent ou reculent d'une image chacun. La lecture ne reprend pas toute seule.
    /// </summary>
    void StepFrame(bool forward);

    /// <summary>Volume de 0 à 100.</summary>
    void SetVolume(int volume);

    void SetMuted(bool muted);

    string? CurrentPath { get; }

    MediaState State { get; }

    bool IsPlaying { get; }

    TimeSpan Position { get; }

    TimeSpan Duration { get; }

    /// <summary>Le média courant a une piste vidéo (faux pour un audio).</summary>
    bool HasVideo { get; }

    event EventHandler? PositionChanged;

    event EventHandler? DurationChanged;

    event EventHandler? StateChanged;

    /// <summary>Première image affichée (ou lecture démarrée pour un audio).</summary>
    event EventHandler? FirstFrame;

    event EventHandler? EndReached;

    event EventHandler<MediaErrorEventArgs>? Error;

    /// <summary>La taille de la vidéo courante est connue (après la première image).</summary>
    event EventHandler? VideoGeometryChanged;
}
