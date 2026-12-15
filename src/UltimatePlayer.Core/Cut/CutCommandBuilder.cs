using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.Core.Cut;

/// <summary>Arguments FFmpeg du Cut. L'option -n garantit qu'aucun fichier existant n'est écrasé.</summary>
public static class CutCommandBuilder
{
    public const string CopyEncoder = "copy";
    public const string CpuEncoder = "libx264";
    public const string NvencEncoder = "h264_nvenc";

    /// <summary>
    /// Le mode précis réencode la vidéo en H.264 dans le même conteneur : impossible en WebM,
    /// qui n'accepte que VP8, VP9 et AV1.
    /// </summary>
    public static bool SupportsPreciseMode(string path) =>
        !string.Equals(Path.GetExtension(path), ".webm", StringComparison.OrdinalIgnoreCase);

    /// <summary>Mode rapide : copie des flux à partir de l'image clé <paramref name="keyframe"/>.</summary>
    public static List<string> BuildFast(string source, string output, TimeSpan keyframe, TimeSpan end)
    {
        // On vise 1 ms après l'image clé : FFmpeg recule toujours jusqu'à l'image clé précédente
        // la plus proche, qui est donc exactement celle annoncée à l'utilisateur.
        var seek = keyframe + TimeSpan.FromMilliseconds(1);
        var duration = end - seek;
        var args = CommonPrefix();
        args.AddRange(["-ss", TimeFormat.ForFfmpeg(seek), "-i", source, "-t", TimeFormat.ForFfmpeg(duration)]);
        AddMapping(args);
        args.AddRange(["-c", "copy"]);
        AddMuxerOptions(args, output);
        args.Add(output);
        return args;
    }

    /// <summary>Mode précis : vidéo réencodée en H.264 (libx264 CRF 18 preset medium, ou NVENC qualité constante), audio copié.</summary>
    public static List<string> BuildPrecise(string source, string output, TimeSpan start, TimeSpan end, string videoEncoder)
    {
        var args = CommonPrefix();
        args.AddRange(["-ss", TimeFormat.ForFfmpeg(start), "-i", source, "-t", TimeFormat.ForFfmpeg(end - start)]);
        AddMapping(args);
        if (videoEncoder == NvencEncoder)
        {
            args.AddRange(["-c:v", NvencEncoder, "-preset", "p5", "-tune", "hq", "-rc", "vbr", "-cq", "19", "-b:v", "0", "-profile:v", "high"]);
        }
        else
        {
            args.AddRange(["-c:v", CpuEncoder, "-preset", "medium", "-crf", "18"]);
        }

        args.AddRange(["-pix_fmt", "yuv420p", "-c:a", "copy"]);
        AddMuxerOptions(args, output);
        args.Add(output);
        return args;
    }

    /// <summary>Décodage d'essai complet : le fichier doit se lire jusqu'au bout.</summary>
    public static List<string> BuildDecodeTest(string file) =>
        ["-hide_banner", "-nostdin", "-v", "error", "-i", file, "-map", "0:V:0", "-map", "0:a?", "-f", "null", "-"];

    /// <summary>Encodage minuscule pour vérifier que NVENC est accepté par la carte.</summary>
    public static List<string> BuildNvencProbe() =>
        ["-hide_banner", "-nostdin", "-v", "error", "-f", "lavfi", "-i", "color=c=black:s=256x144:r=30:d=0.2", "-c:v", NvencEncoder, "-f", "null", "-"];

    private static List<string> CommonPrefix() =>
        ["-hide_banner", "-nostdin", "-n", "-v", "error", "-progress", "pipe:1", "-nostats"];

    private static void AddMapping(List<string> args)
    {
        // Première vidéo (hors pochette) et toutes les pistes audio.
        args.AddRange(["-map", "0:V:0", "-map", "0:a?", "-map_metadata", "0", "-map_chapters", "-1", "-max_muxing_queue_size", "4096"]);
    }

    private static void AddMuxerOptions(List<string> args, string output)
    {
        switch (Path.GetExtension(output).ToLowerInvariant())
        {
            case ".mp4":
            case ".mov":
                args.AddRange(["-movflags", "+faststart"]);
                break;
            case ".m4v":
                // Le muxer « ipod » associé par défaut à .m4v est trop restrictif.
                args.AddRange(["-f", "mp4", "-movflags", "+faststart"]);
                break;
        }
    }
}
