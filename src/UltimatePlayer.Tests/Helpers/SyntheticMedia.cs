using System.Diagnostics;
using UltimatePlayer.Core.Cut;

namespace UltimatePlayer.Tests.Helpers;

/// <summary>
/// Clips synthétiques générés une fois par exécution avec FFmpeg.
/// Chaque image porte son numéro, codé en quatre blocs de gris dans la moitié haute (lisible par
/// <see cref="FrameCode"/>), et son horodatage écrit en clair dans la moitié basse.
/// </summary>
public sealed class SyntheticMedia : IDisposable
{
    public const int Width = 320;
    public const int Height = 240;
    public const int FrameRate = 30;
    public const int GopFrames = 60; // une image clé toutes les 2 s

    private readonly TempDirectory _directory = new("media");

    public SyntheticMedia()
    {
        Tools = TestTools.Ffmpeg;

        // Clip type ShadowPlay : MP4 H.264 avec images B, deux pistes audio AAC (jeu + micro), 20 s.
        Standard = Generate("standard.mp4", 20, audioTracks: 2, bFrames: true, extraVideoArgs: [], damaged: false);

        // Timestamps volontairement abîmés : trou de 0,5 s à 10 s, gigue de 4 ms, audio décalé de 0,25 s.
        Damaged = Generate("damaged.mp4", 20, audioTracks: 1, bFrames: false, extraVideoArgs: [], damaged: true);

        // Clip plus long et plus lourd pour l'annulation pendant un export précis.
        LongClip = Generate("long.mp4", 90, audioTracks: 1, bFrames: true, extraVideoArgs: [], damaged: false, size: "1280x720");

        // WebM (VP9 + Opus) : le mode précis y est refusé, le mode rapide fonctionne.
        WebM = Generate("clip.webm", 8, audioTracks: 1, bFrames: false, extraVideoArgs: [], damaged: false, webm: true);
    }

    public FfmpegTools Tools { get; }

    public string Standard { get; }

    public string Damaged { get; }

    public string LongClip { get; }

    public string WebM { get; }

    /// <summary>Copie un clip dans un dossier de test (l'original généré reste intact).</summary>
    public static string CopyTo(string source, string directory, string? name = null)
    {
        var target = Path.Combine(directory, name ?? Path.GetFileName(source));
        File.Copy(source, target);
        return target;
    }

    private string Generate(string name, int seconds, int audioTracks, bool bFrames, string[] extraVideoArgs, bool damaged, string size = "320x240", bool webm = false)
    {
        try
        {
            return Generate(name, seconds, audioTracks, bFrames, extraVideoArgs, damaged, size, webm, withText: true);
        }
        catch (InvalidOperationException)
        {
            // Horodatage visuel facultatif : certaines versions de FFmpeg n'ont pas de police par défaut (drawtext).
            return Generate(name, seconds, audioTracks, bFrames, extraVideoArgs, damaged, size, webm, withText: false);
        }
    }

    private string Generate(string name, int seconds, int audioTracks, bool bFrames, string[] extraVideoArgs, bool damaged, string size, bool webm, bool withText)
    {
        var output = _directory.File(name);
        var (w, h) = size == "320x240" ? (Width, Height) : (1280, 720);
        var video =
            $"nullsrc=s={w}x{h}:r={FrameRate}:d={seconds},format=gray," +
            "geq=lum='if(lt(Y,H/2),16+14*mod(floor(N/pow(16,3-floor(X*4/W))),16),40)'," +
            "format=yuv420p";
        if (withText)
        {
            var font = OperatingSystem.IsWindows() && File.Exists(@"C:\Windows\Fonts\arial.ttf") ? ":fontfile='C\\:/Windows/Fonts/arial.ttf'" : string.Empty;
            video += $",drawtext=text='%{{pts\\:hms}}'{font}:fontsize={h / 7}:x=10:y=H-{h / 5}:fontcolor=white";
        }

        var args = new List<string> { "-hide_banner", "-v", "error", "-y", "-f", "lavfi", "-i", video };
        for (var track = 0; track < audioTracks; track++)
        {
            args.AddRange(["-f", "lavfi", "-i", $"sine=frequency={440 * (track + 1)}:sample_rate=48000:duration={seconds}"]);
        }

        for (var input = 0; input <= audioTracks; input++)
        {
            args.AddRange(["-map", $"{input}"]);
        }

        if (webm)
        {
            args.AddRange(["-c:v", "libvpx-vp9", "-deadline", "realtime", "-cpu-used", "8", "-g", $"{GopFrames}", "-c:a", "libopus"]);
        }
        else
        {
            args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-g", $"{GopFrames}", "-keyint_min", $"{GopFrames}", "-sc_threshold", "0"]);
            if (!bFrames)
            {
                args.AddRange(["-bf", "0"]);
            }

            args.AddRange(["-c:a", "aac"]);
        }

        args.AddRange(extraVideoArgs);

        if (!damaged)
        {
            args.Add(output);
            Run(args);
            return output;
        }

        var clean = _directory.File("clean_" + name);
        args.Add(clean);
        Run(args);

        // Réécriture des timestamps vidéo (trou + gigue) et décalage de l'audio.
        Run(
        [
            "-hide_banner", "-v", "error", "-y",
            "-i", clean,
            "-itsoffset", "0.25", "-i", clean,
            "-map", "0:v", "-map", "1:a",
            "-c", "copy",
            "-bsf:v", "setts=ts='TS+if(gte(N,300),0.5/TB,0)+if(eq(mod(N,10),5),0.004/TB,0)'",
            output,
        ]);
        return output;
    }

    private void Run(IReadOnlyList<string> args)
    {
        var start = new ProcessStartInfo(Tools.FfmpegPath) { RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Génération du clip de test impossible : {error}");
        }
    }

    public void Dispose() => _directory.Dispose();
}

[CollectionDefinition(Name)]
public sealed class SyntheticMediaCollection : ICollectionFixture<SyntheticMedia>
{
    public const string Name = "Clips synthétiques FFmpeg";
}
