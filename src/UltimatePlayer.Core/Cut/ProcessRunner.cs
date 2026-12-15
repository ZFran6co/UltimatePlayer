using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace UltimatePlayer.Core.Cut;

/// <summary>Résultat d'un processus externe.</summary>
public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>Dernière ligne non vide de la sortie d'erreur (message d'erreur de FFmpeg).</summary>
    public string LastErrorLine
    {
        get
        {
            var lines = StandardError.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return lines.Length == 0 ? string.Empty : lines[^1];
        }
    }
}

/// <summary>Lancement de processus externes (abstrait pour simuler les échecs dans les tests).</summary>
public interface IProcessRunner
{
    /// <summary>
    /// Lance le programme et attend sa fin. L'annulation arrête le processus (et ses enfants)
    /// puis lève <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null,
        bool lowPriority = false,
        CancellationToken cancellationToken = default);
}

/// <summary>Implémentation réelle : sans console visible, arguments échappés par le système.</summary>
public sealed class ProcessRunner : IProcessRunner
{
    private const int MaxCapturedChars = 8 * 1024 * 1024;
    private const int MaxErrorChars = 64 * 1024;

    public static ProcessRunner Instance { get; } = new();

    public async Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null,
        bool lowPriority = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        var output = new StringBuilder();
        var error = new StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            onOutputLine?.Invoke(e.Data);
            lock (output)
            {
                if (output.Length < MaxCapturedChars)
                {
                    output.AppendLine(e.Data);
                }
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (error)
            {
                error.AppendLine(e.Data);
                if (error.Length > MaxErrorChars)
                {
                    error.Remove(0, error.Length - MaxErrorChars / 2);
                }
            }
        };

        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"Impossible de lancer {Path.GetFileName(fileName)}.");
            }
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException($"Impossible de lancer {Path.GetFileName(fileName)} : {ex.Message}", ex);
        }

        if (lowPriority)
        {
            TryLowerPriority(process);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Le processus ne répond pas : on abandonne l'attente.
            }

            throw;
        }

        string capturedOutput;
        string capturedError;
        lock (output)
        {
            capturedOutput = output.ToString();
        }

        lock (error)
        {
            capturedError = error.ToString();
        }

        return new ProcessResult(process.ExitCode, capturedOutput, capturedError);
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // Déjà terminé.
        }
    }

    private static void TryLowerPriority(Process process)
    {
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or PlatformNotSupportedException)
        {
            // Sans importance : l'export tourne simplement en priorité normale.
        }
    }
}
