using System.Diagnostics;
using UltimatePlayer.Core.Cut;

namespace UltimatePlayer.Tests.Helpers;

/// <summary>Lit le numéro d'image codé dans les clips synthétiques (quatre blocs de 4 bits).</summary>
public static class FrameCode
{
    /// <summary>Numéro de la première image affichée du fichier.</summary>
    public static int ReadFirstFrameNumber(FfmpegTools tools, string file, int width = SyntheticMedia.Width, int height = SyntheticMedia.Height)
    {
        var start = new ProcessStartInfo(tools.FfmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in new[] { "-hide_banner", "-v", "error", "-i", file, "-frames:v", "1", "-f", "rawvideo", "-pix_fmt", "gray", "-" })
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        using var buffer = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(buffer);
        process.WaitForExit();
        var pixels = buffer.ToArray();
        Assert.True(pixels.Length >= width * height, $"Image extraite trop petite ({pixels.Length} octets)");

        var number = 0;
        for (var block = 0; block < 4; block++)
        {
            long sum = 0;
            var count = 0;
            for (var y = 20; y < height / 2 - 20; y++)
            {
                for (var x = block * width / 4 + 10; x < (block + 1) * width / 4 - 10; x++)
                {
                    sum += pixels[y * width + x];
                    count++;
                }
            }

            var mean = (double)sum / count;
            var nibble = Math.Clamp((int)Math.Round((mean - 16) / 14), 0, 15);
            number = number * 16 + nibble;
        }

        return number;
    }

    public static TimeSpan ToTime(int frameNumber) => TimeSpan.FromSeconds((double)frameNumber / SyntheticMedia.FrameRate);
}
