namespace UltimatePlayer.Core.Cut;

/// <summary>Flux d'un fichier, d'après ffprobe.</summary>
public sealed record StreamProbe(
    int Index,
    string CodecType,
    string? CodecName,
    TimeSpan? StartTime,
    TimeSpan? Duration,
    bool IsAttachedPicture,
    string? ColorTransfer)
{
    public bool IsVideo => CodecType == "video" && !IsAttachedPicture;

    public bool IsAudio => CodecType == "audio";
}

/// <summary>Analyse d'un fichier par ffprobe.</summary>
public sealed record MediaProbe(TimeSpan Duration, TimeSpan StartTime, IReadOnlyList<StreamProbe> Streams)
{
    public int VideoStreamCount => Streams.Count(s => s.IsVideo);

    public int AudioStreamCount => Streams.Count(s => s.IsAudio);

    public StreamProbe? FirstVideo => Streams.FirstOrDefault(s => s.IsVideo);

    /// <summary>Source HDR (PQ ou HLG) : non garantie en mode précis.</summary>
    public bool IsHdr => FirstVideo?.ColorTransfer is "smpte2084" or "arib-std-b67";

    /// <summary>Plus grand écart entre les débuts des flux vidéo et audio.</summary>
    public TimeSpan StreamStartSpread
    {
        get
        {
            var starts = Streams.Where(s => s.IsVideo || s.IsAudio).Select(s => s.StartTime ?? TimeSpan.Zero).ToList();
            return starts.Count < 2 ? TimeSpan.Zero : starts.Max() - starts.Min();
        }
    }
}
