using System.Globalization;
using System.Text.Json;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.Core.Cut;

/// <summary>Interrogation de ffprobe : durée, flux, images clés.</summary>
public sealed class FfprobeClient
{
    private readonly string _ffprobePath;
    private readonly IProcessRunner _runner;

    public FfprobeClient(string ffprobePath, IProcessRunner? runner = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(ffprobePath);
        _ffprobePath = ffprobePath;
        _runner = runner ?? ProcessRunner.Instance;
    }

    /// <summary>Analyse le fichier. Lève <see cref="InvalidDataException"/> si ffprobe échoue.</summary>
    public async Task<MediaProbe> ProbeAsync(string path, CancellationToken cancellationToken = default)
    {
        var result = await _runner.RunAsync(
            _ffprobePath,
            ["-v", "error", "-print_format", "json", "-show_format", "-show_streams", "-i", path],
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            throw new InvalidDataException(string.IsNullOrEmpty(result.LastErrorLine)
                ? $"ffprobe a échoué (code {result.ExitCode})."
                : result.LastErrorLine);
        }

        return Parse(result.StandardOutput);
    }

    /// <summary>
    /// Image clé la plus proche au plus tard à <paramref name="time"/> (temps relatif au début du fichier,
    /// comme dans le lecteur et pour l'option -ss de FFmpeg). <c>null</c> si aucune n'est trouvée.
    /// </summary>
    public async Task<TimeSpan?> FindKeyframeAtOrBeforeAsync(string path, TimeSpan time, TimeSpan fileStartTime, CancellationToken cancellationToken = default)
    {
        var absolute = fileStartTime + time;
        var windowStart = absolute - TimeSpan.FromSeconds(30);
        if (windowStart < TimeSpan.Zero)
        {
            windowStart = TimeSpan.Zero;
        }

        var windowEnd = absolute + TimeSpan.FromMilliseconds(50);
        var found = await FindKeyframeInWindowAsync(path, $"{TimeFormat.ForFfmpeg(windowStart)}%{TimeFormat.ForFfmpeg(windowEnd)}", absolute, cancellationToken).ConfigureAwait(false);
        if (found is null && windowStart > TimeSpan.Zero)
        {
            // GOP très long ou fichier mal indexé : on relit depuis le début.
            found = await FindKeyframeInWindowAsync(path, $"%{TimeFormat.ForFfmpeg(windowEnd)}", absolute, cancellationToken).ConfigureAwait(false);
        }

        if (found is null)
        {
            return null;
        }

        var relative = found.Value - fileStartTime;
        return relative < TimeSpan.Zero ? TimeSpan.Zero : relative;
    }

    private async Task<TimeSpan?> FindKeyframeInWindowAsync(string path, string interval, TimeSpan absoluteTarget, CancellationToken cancellationToken)
    {
        var result = await _runner.RunAsync(
            _ffprobePath,
            [
                "-v", "error",
                "-select_streams", "v:0",
                // Drapeau « K » des paquets : l'index du conteneur, celui qu'utilise FFmpeg pour -ss.
                // (Le décodage avec -skip_frame nokey n'est pas fiable : le décodeur VP9 l'ignore.)
                "-show_entries", "packet=pts_time,dts_time,flags",
                "-of", "csv=p=0",
                "-read_intervals", interval,
                "-i", path,
            ],
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            return null;
        }

        return PickKeyframe(result.StandardOutput, absoluteTarget);
    }

    /// <summary>
    /// Choisit, parmi les paquets listés (« pts_time,dts_time,flags »), le plus grand temps d'image clé
    /// inférieur ou égal à la cible (à 1 ms près).
    /// </summary>
    internal static TimeSpan? PickKeyframe(string csv, TimeSpan absoluteTarget)
    {
        var limit = absoluteTarget.TotalSeconds + 0.001;
        double? best = null;
        foreach (var rawLine in csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = rawLine.Split(',', StringSplitOptions.TrimEntries);
            if (fields.Length < 3 || !fields[2].StartsWith('K'))
            {
                continue;
            }

            double? time = null;
            for (var i = 0; i < 2 && time is null; i++)
            {
                if (double.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
                {
                    time = seconds;
                }
            }

            if (time is { } t && t <= limit && (best is null || t > best))
            {
                best = t;
            }
        }

        return best is null ? null : TimeSpan.FromSeconds(best.Value);
    }

    /// <summary>Lit la sortie JSON de ffprobe.</summary>
    internal static MediaProbe Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var streams = new List<StreamProbe>();
        TimeSpan? longestStream = null;
        if (root.TryGetProperty("streams", out var streamsElement) && streamsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var stream in streamsElement.EnumerateArray())
            {
                var duration = ReadSeconds(stream, "duration");
                if (duration is { } d && (longestStream is null || d > longestStream))
                {
                    longestStream = d;
                }

                var attached = stream.TryGetProperty("disposition", out var disposition)
                    && disposition.TryGetProperty("attached_pic", out var attachedPic)
                    && attachedPic.ValueKind == JsonValueKind.Number
                    && attachedPic.GetInt32() == 1;

                streams.Add(new StreamProbe(
                    Index: stream.TryGetProperty("index", out var index) && index.ValueKind == JsonValueKind.Number ? index.GetInt32() : streams.Count,
                    CodecType: ReadString(stream, "codec_type") ?? "unknown",
                    CodecName: ReadString(stream, "codec_name"),
                    StartTime: ReadSeconds(stream, "start_time"),
                    Duration: duration,
                    IsAttachedPicture: attached,
                    ColorTransfer: ReadString(stream, "color_transfer")));
            }
        }

        TimeSpan formatDuration = TimeSpan.Zero;
        TimeSpan startTime = TimeSpan.Zero;
        if (root.TryGetProperty("format", out var format))
        {
            formatDuration = ReadSeconds(format, "duration") ?? longestStream ?? TimeSpan.Zero;
            startTime = ReadSeconds(format, "start_time") ?? TimeSpan.Zero;
        }
        else if (longestStream is not null)
        {
            formatDuration = longestStream.Value;
        }

        return new MediaProbe(formatDuration, startTime, streams);
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static TimeSpan? ReadSeconds(JsonElement element, string name)
    {
        var text = ReadString(element, name);
        if (text is null || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            || double.IsNaN(seconds) || double.IsInfinity(seconds))
        {
            return null;
        }

        return TimeSpan.FromSeconds(seconds);
    }
}
