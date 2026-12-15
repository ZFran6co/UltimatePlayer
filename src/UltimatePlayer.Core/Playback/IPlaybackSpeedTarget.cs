namespace UltimatePlayer.Core.Playback;

/// <summary>Ce que la machine à états du maintien 2x pilote : la vitesse effective du lecteur.</summary>
public interface IPlaybackSpeedTarget
{
    /// <summary>Vrai pendant la lecture (faux en pause, à l'arrêt, sur une photo).</summary>
    bool IsPlaying { get; }

    /// <summary>Vitesse effective du lecteur.</summary>
    double Speed { get; set; }
}
