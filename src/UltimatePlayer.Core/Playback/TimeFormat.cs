using System.Globalization;

namespace UltimatePlayer.Core.Playback;

/// <summary>Affichage et saisie des temps.</summary>
public static class TimeFormat
{
    /// <summary>
    /// Format de l'horloge du lecteur : mm:ss, ou h:mm:ss au-delà d'une heure.
    /// <paramref name="reference"/> (en général la durée) fixe le format pour que temps écoulé et durée concordent.
    /// </summary>
    public static string Clock(TimeSpan time, TimeSpan? reference = null)
    {
        if (time < TimeSpan.Zero)
        {
            time = TimeSpan.Zero;
        }

        var withHours = (reference ?? time) >= TimeSpan.FromHours(1) || time >= TimeSpan.FromHours(1);
        var totalSeconds = (long)Math.Floor(time.TotalSeconds);
        var hours = totalSeconds / 3600;
        var minutes = totalSeconds / 60 % 60;
        var seconds = totalSeconds % 60;
        return withHours
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{totalSeconds / 60:00}:{seconds:00}");
    }

    /// <summary>Format précis du Cut : h:mm:ss.mmm.</summary>
    public static string Precise(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
        {
            time = TimeSpan.Zero;
        }

        var totalMilliseconds = (long)Math.Round(time.TotalMilliseconds, MidpointRounding.AwayFromZero);
        var hours = totalMilliseconds / 3_600_000;
        var minutes = totalMilliseconds / 60_000 % 60;
        var seconds = totalMilliseconds / 1000 % 60;
        var milliseconds = totalMilliseconds % 1000;
        return string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{seconds:00}.{milliseconds:000}");
    }

    /// <summary>
    /// Lit un temps saisi : h:mm:ss.mmm, mm:ss.mmm, ss.mmm ou ss, avec un point ou une virgule
    /// pour les décimales.
    /// </summary>
    public static bool TryParsePrecise(string? text, out TimeSpan time)
    {
        time = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Replace(',', '.').Split(':');
        if (parts.Length > 3)
        {
            return false;
        }

        if (!double.TryParse(parts[^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) || seconds < 0)
        {
            return false;
        }

        long minutes = 0;
        long hours = 0;
        if (parts.Length >= 2)
        {
            if (seconds >= 60 || !long.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out minutes))
            {
                return false;
            }
        }

        if (parts.Length == 3)
        {
            if (minutes >= 60 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours))
            {
                return false;
            }
        }

        var total = hours * 3600 + minutes * 60 + seconds;
        if (total > TimeSpan.MaxValue.TotalSeconds / 2)
        {
            return false;
        }

        time = TimeSpan.FromMilliseconds(Math.Round(total * 1000, MidpointRounding.AwayFromZero));
        return true;
    }

    /// <summary>Secondes au format attendu par FFmpeg (point décimal, 6 décimales).</summary>
    public static string ForFfmpeg(TimeSpan time) =>
        Math.Max(0, time.TotalSeconds).ToString("0.000000", CultureInfo.InvariantCulture);
}
