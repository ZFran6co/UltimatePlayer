using System.Globalization;

namespace UltimatePlayer.Core.Cut;

/// <summary>
/// Lecture de la sortie <c>-progress pipe:1</c> de FFmpeg (lignes clé=valeur, bloc terminé par « progress= »).
/// Le temps restant vient de la vitesse d'encodage mesurée en direct (ligne speed).
/// </summary>
public sealed class FfmpegProgressParser
{
    private readonly TimeSpan _totalDuration;
    private TimeSpan _outTime;
    private double? _speed;

    public FfmpegProgressParser(TimeSpan totalDuration)
    {
        _totalDuration = totalDuration;
    }

    /// <summary>Traite une ligne ; renvoie un avancement à chaque fin de bloc.</summary>
    public CutProgress? Feed(string line)
    {
        if (string.IsNullOrEmpty(line))
        {
            return null;
        }

        var separator = line.IndexOf('=', StringComparison.Ordinal);
        if (separator <= 0)
        {
            return null;
        }

        var key = line[..separator].Trim();
        var value = line[(separator + 1)..].Trim();
        switch (key)
        {
            case "out_time_us":
            case "out_time_ms": // Malgré son nom, FFmpeg l'exprime aussi en microsecondes.
                if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var microseconds) && microseconds >= 0)
                {
                    _outTime = TimeSpan.FromTicks(microseconds * 10);
                }

                return null;

            case "out_time":
                if (TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var parsed) && parsed >= TimeSpan.Zero)
                {
                    _outTime = parsed;
                }

                return null;

            case "speed":
                var number = value.TrimEnd('x', 'X').Trim();
                _speed = double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var speed) && speed > 0 ? speed : null;
                return null;

            case "progress":
                return Current(value == "end");

            default:
                return null;
        }
    }

    private CutProgress Current(bool finished)
    {
        if (finished)
        {
            return new CutProgress(CutPhase.Exporting, 1.0, TimeSpan.Zero, _speed);
        }

        double? fraction = null;
        TimeSpan? remaining = null;
        if (_totalDuration > TimeSpan.Zero)
        {
            fraction = Math.Clamp(_outTime / _totalDuration, 0, 1);
            if (_speed is > 0)
            {
                var left = _totalDuration - _outTime;
                remaining = left <= TimeSpan.Zero ? TimeSpan.Zero : TimeSpan.FromSeconds(left.TotalSeconds / _speed.Value);
            }
        }

        return new CutProgress(CutPhase.Exporting, fraction, remaining, _speed);
    }
}
