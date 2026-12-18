using UltimatePlayer.Core.Playlist;

namespace UltimatePlayer.Core.Settings;

public enum AppTheme
{
    Dark,
    Light,
}

public enum DecodingMode
{
    /// <summary>Accélération matérielle quand elle est disponible.</summary>
    Auto,

    /// <summary>Accélération matérielle désactivée.</summary>
    Software,
}

/// <summary>Moteur de lecture (pris en compte au lancement suivant).</summary>
public enum PlaybackEngine
{
    /// <summary>mpv (libmpv) : par défaut depuis la v0.5.</summary>
    Mpv,

    /// <summary>LibVLC 3 : moteur de secours (moteur unique jusqu'à la v0.4).</summary>
    LibVlc,
}

public enum PreciseEncoder
{
    /// <summary>NVENC si la carte NVIDIA l'accepte (vérifié au lancement de l'export), sinon libx264.</summary>
    Auto,

    /// <summary>Toujours le processeur (libx264).</summary>
    Cpu,
}

/// <summary>
/// Réglages persistants (%APPDATA%\UltimatePlayer\settings.json).
/// La vitesse de lecture n'en fait pas partie : elle ne dure que la session.
/// </summary>
public sealed class AppSettings
{
    public static readonly int[] AllowedHideDelays = [2, 3, 5];

    public int Volume { get; set; } = 80;

    public bool AutoPlayNext { get; set; }

    public bool LoopClip { get; set; }

    public bool LoopFolder { get; set; }

    public bool Shuffle { get; set; }

    public PlaylistSortOrder SortOrder { get; set; } = PlaylistSortOrder.Name;

    public AppTheme Theme { get; set; } = AppTheme.Dark;

    public DecodingMode Decoding { get; set; } = DecodingMode.Auto;

    /// <summary>Moteur de lecture ; mpv par défaut, LibVLC en secours (aussi utilisé si mpv est absent).</summary>
    public PlaybackEngine Engine { get; set; } = PlaybackEngine.Mpv;

    public PreciseEncoder PreciseEncoder { get; set; } = PreciseEncoder.Auto;

    /// <summary>Boutons −10 s et +30 s affichés.</summary>
    public bool ShowSeekButtons { get; set; } = true;

    /// <summary>
    /// En mode fenêtré, la hauteur de la fenêtre suit la forme des vidéos horizontales (pas de bandes noires sur les côtés).
    /// </summary>
    public bool FitWindowToVideo { get; set; } = true;

    /// <summary>Boutons Précédent et Suivant affichés.</summary>
    public bool ShowNavigationButtons { get; set; } = true;

    /// <summary>
    /// Badge de vitesse permanent : quand la vitesse n'est pas 1x, un petit badge reste visible
    /// même lorsque les contrôles sont masqués.
    /// </summary>
    public bool PersistentSpeedBadge { get; set; } = true;

    /// <summary>Délai de masquage des contrôles, en secondes : 2, 3 ou 5.</summary>
    public int ControlsHideDelaySeconds { get; set; } = 3;

    /// <summary>Journal de performance : chronos d'ouverture écrits dans le journal.</summary>
    public bool PerformanceLog { get; set; }

    /// <summary>
    /// Réglage avancé, absent du panneau : coupe le son au-delà de 2x si le rendu à 3x et 4x
    /// s'avère inutilisable lors des tests (le son est conservé par défaut, avec correction de hauteur).
    /// </summary>
    public bool MuteAboveTwoX { get; set; }

    /// <summary>
    /// Réglage avancé, absent du panneau (activé par défaut) : après un changement de vitesse, la piste audio est relancée
    /// (la vidéo et la position ne sont pas touchées). LibVLC 3 envoie le son jusqu'à 2 s à l'avance ; sans cette relance,
    /// ce son déjà préparé à l'ancienne vitesse se désynchronise et LibVLC le rattrape pendant 0,5 à 1 s (son déformé ou
    /// coupé). Voir docs/DECODAGE.md.
    /// </summary>
    public bool SpeedChangeResync { get; set; } = true;

    /// <summary>
    /// Réglage avancé, absent du panneau : options LibVLC ajoutées à chaque média (par exemple
    /// « :demux=avformat »), pour régler la tolérance sur les clips difficiles sans recompiler.
    /// Voir docs/DECODAGE.md.
    /// </summary>
    public List<string> AdvancedLibVlcOptions { get; set; } = [];

    /// <summary>Dernière position de la fenêtre (non affiché dans les réglages).</summary>
    public WindowPlacement? Window { get; set; }

    /// <summary>Corrige les valeurs hors limites (fichier modifié à la main, version ancienne).</summary>
    public AppSettings Normalize()
    {
        Volume = Math.Clamp(Volume, 0, 100);
        if (Array.IndexOf(AllowedHideDelays, ControlsHideDelaySeconds) < 0)
        {
            ControlsHideDelaySeconds = 3;
        }

        if (!Enum.IsDefined(SortOrder))
        {
            SortOrder = PlaylistSortOrder.Name;
        }

        if (!Enum.IsDefined(Theme))
        {
            Theme = AppTheme.Dark;
        }

        if (!Enum.IsDefined(Decoding))
        {
            Decoding = DecodingMode.Auto;
        }

        if (!Enum.IsDefined(PreciseEncoder))
        {
            PreciseEncoder = PreciseEncoder.Auto;
        }

        AdvancedLibVlcOptions ??= [];
        AdvancedLibVlcOptions.RemoveAll(string.IsNullOrWhiteSpace);

        if (Window is { } w && (!double.IsFinite(w.Width) || !double.IsFinite(w.Height) || w.Width < 200 || w.Height < 150
            || !double.IsFinite(w.Left) || !double.IsFinite(w.Top)))
        {
            Window = null;
        }

        return this;
    }

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.Window = Window is null ? null : Window with { };
        copy.AdvancedLibVlcOptions = [.. AdvancedLibVlcOptions];
        return copy;
    }
}

/// <summary>Position et taille de la fenêtre principale.</summary>
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized);
