namespace UltimatePlayer.Core.Playback;

/// <summary>Analyse de la fin de lecture d'un média.</summary>
public static class PlaybackEnd
{
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Vrai si la lecture s'est arrêtée nettement avant la durée annoncée (fichier endommagé ou
    /// mal finalisé) : l'application affiche alors « Lecture interrompue à mm:ss ».
    /// </summary>
    public static bool IsPremature(TimeSpan lastPosition, TimeSpan expectedDuration)
    {
        if (expectedDuration <= TimeSpan.Zero || lastPosition < TimeSpan.Zero)
        {
            return false;
        }

        var margin = TimeSpan.FromTicks(Math.Max(Margin.Ticks, expectedDuration.Ticks / 50));
        return lastPosition < expectedDuration - margin;
    }

    /// <summary>Position après un saut de ±10 s, bornée au début et à la fin du fichier.</summary>
    public static TimeSpan ClampSeek(TimeSpan current, TimeSpan delta, TimeSpan duration)
    {
        var target = current + delta;
        if (target < TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        if (duration > TimeSpan.Zero && target > duration)
        {
            return duration;
        }

        return target;
    }
}
