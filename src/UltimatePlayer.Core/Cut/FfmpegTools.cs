namespace UltimatePlayer.Core.Cut;

/// <summary>Emplacement de ffmpeg et ffprobe (dossier <c>tools</c> de l'application, sinon le PATH).</summary>
public sealed record FfmpegTools(string FfmpegPath, string FfprobePath)
{
    private static string ExecutableName(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;

    /// <summary>
    /// Cherche <c>tools\ffmpeg.exe</c> et <c>tools\ffprobe.exe</c> à côté de l'application, puis dans le PATH.
    /// Renvoie <c>null</c> si l'un des deux manque : le Cut est alors désactivé, la lecture n'est pas affectée.
    /// </summary>
    public static FfmpegTools? Locate(string applicationDirectory)
    {
        var ffmpeg = Find(applicationDirectory, ExecutableName("ffmpeg"));
        var ffprobe = Find(applicationDirectory, ExecutableName("ffprobe"));
        return ffmpeg is null || ffprobe is null ? null : new FfmpegTools(ffmpeg, ffprobe);
    }

    private static string? Find(string applicationDirectory, string executable)
    {
        if (!string.IsNullOrEmpty(applicationDirectory))
        {
            var bundled = Path.Combine(applicationDirectory, "tools", executable);
            if (File.Exists(bundled))
            {
                return bundled;
            }
        }

        var pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathVariable))
        {
            return null;
        }

        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim('"'), executable);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // Entrée du PATH invalide : ignorée.
            }
        }

        return null;
    }
}
