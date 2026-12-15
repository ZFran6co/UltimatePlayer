using UltimatePlayer.Core.Cut;

namespace UltimatePlayer.Tests.Helpers;

/// <summary>
/// Localisation de FFmpeg pour les tests : variable ULTIMATEPLAYER_TOOLS, puis dossier tools/ à la racine
/// du dépôt (rempli par build/fetch-tools.ps1 en CI Windows), puis le PATH.
/// </summary>
public static class TestTools
{
    private static readonly Lazy<FfmpegTools?> Located = new(Locate);

    public static FfmpegTools Ffmpeg => Located.Value
        ?? throw new InvalidOperationException(
            "FFmpeg introuvable : installez ffmpeg/ffprobe dans le PATH, ou lancez build/fetch-tools.ps1, ou définissez ULTIMATEPLAYER_TOOLS.");

    /// <summary>Racine du dépôt (dossier contenant UltimatePlayer.sln).</summary>
    public static string RepositoryRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "UltimatePlayer.sln")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName ?? throw new InvalidOperationException("Racine du dépôt introuvable.");
        }
    }

    private static FfmpegTools? Locate()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("ULTIMATEPLAYER_TOOLS");
        if (!string.IsNullOrEmpty(fromEnvironment) && TryDirectory(fromEnvironment) is { } configured)
        {
            return configured;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "UltimatePlayer.sln")))
            {
                var repoTools = TryDirectory(Path.Combine(directory.FullName, "tools"));
                if (repoTools is not null)
                {
                    return repoTools;
                }

                break;
            }

            directory = directory.Parent;
        }

        return FfmpegTools.Locate(string.Empty);
    }

    private static FfmpegTools? TryDirectory(string directory)
    {
        var suffix = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        var ffmpeg = Path.Combine(directory, "ffmpeg" + suffix);
        var ffprobe = Path.Combine(directory, "ffprobe" + suffix);
        return File.Exists(ffmpeg) && File.Exists(ffprobe) ? new FfmpegTools(ffmpeg, ffprobe) : null;
    }
}
