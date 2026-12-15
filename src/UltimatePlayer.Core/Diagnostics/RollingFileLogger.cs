using System.Globalization;
using System.Text;

namespace UltimatePlayer.Core.Diagnostics;

/// <summary>
/// Journal texte en rotation : <c>UltimatePlayer.log</c> puis <c>UltimatePlayer.1.log</c> … jusqu'à
/// <c>maxFiles</c> fichiers de <c>maxBytes</c> au plus (par défaut cinq fichiers de 1 Mo).
/// Chaque ligne est transmise au système aussitôt écrite : si LibVLC plante (plantage natif
/// impossible à intercepter en .NET), la dernière ligne écrite reste dans le fichier.
/// </summary>
public sealed class RollingFileLogger : IAppLogger, IDisposable
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object _gate = new();
    private readonly string _directory;
    private readonly string _baseName;
    private readonly long _maxBytes;
    private readonly int _maxFiles;
    private FileStream? _stream;
    private bool _disabled;

    public RollingFileLogger(string directory, string baseName = "UltimatePlayer", long maxBytes = 1024 * 1024, int maxFiles = 5)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFiles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1024);
        _directory = directory;
        _baseName = baseName;
        _maxBytes = maxBytes;
        _maxFiles = maxFiles;
    }

    public string CurrentFilePath => Path.Combine(_directory, _baseName + ".log");

    public void Info(string message) => Write("INFO ", message, null);

    public void Warn(string message) => Write("WARN ", message, null);

    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    /// <summary>Chemin du fichier n° <paramref name="index"/> (0 = courant).</summary>
    public string GetFilePath(int index) =>
        Path.Combine(_directory, index == 0 ? _baseName + ".log" : $"{_baseName}.{index}.log");

    private void Write(string level, string message, Exception? exception)
    {
        var line = new StringBuilder(128)
            .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(' ').Append(level).Append(' ')
            .Append(message);
        if (exception is not null)
        {
            line.Append(Environment.NewLine).Append(exception);
        }

        line.Append(Environment.NewLine);
        var bytes = Utf8NoBom.GetBytes(line.ToString());

        lock (_gate)
        {
            if (_disabled)
            {
                return;
            }

            try
            {
                var stream = EnsureStream();
                if (stream.Length > 0 && stream.Length + bytes.Length > _maxBytes)
                {
                    Rotate();
                    stream = EnsureStream();
                }

                stream.Write(bytes);
                stream.Flush();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Le journal ne doit jamais faire tomber l'application.
                _stream?.Dispose();
                _stream = null;
            }
        }
    }

    private FileStream EnsureStream()
    {
        if (_stream is not null)
        {
            return _stream;
        }

        try
        {
            Directory.CreateDirectory(_directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _disabled = true;
            throw;
        }

        _stream = new FileStream(CurrentFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 4096);
        return _stream;
    }

    private void Rotate()
    {
        _stream?.Dispose();
        _stream = null;

        var oldest = GetFilePath(_maxFiles - 1);
        if (File.Exists(oldest))
        {
            File.Delete(oldest);
        }

        for (var index = _maxFiles - 2; index >= 0; index--)
        {
            var source = GetFilePath(index);
            if (File.Exists(source))
            {
                File.Move(source, GetFilePath(index + 1), overwrite: true);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _stream?.Dispose();
            _stream = null;
            _disabled = true;
        }
    }
}
