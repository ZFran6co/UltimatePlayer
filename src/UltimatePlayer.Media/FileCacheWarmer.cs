using System.IO;
using UltimatePlayer.Core.Diagnostics;

namespace UltimatePlayer.Media;

/// <summary>
/// Préparation d'un fichier voisin : ses premiers et derniers mégaoctets sont lus en arrière-plan pour que l'ouverture
/// suivante trouve le fichier dans le cache disque (l'index d'un MP4 ShadowPlay est souvent à la fin). Aucun moteur de
/// lecture n'intervient (la v0.1 demandait une pré-analyse à LibVLC, qui pouvait corrompre sa mémoire).
/// </summary>
internal sealed class FileCacheWarmer(IAppLogger logger)
{
    private const int Head = 4 * 1024 * 1024;
    private const int Tail = 2 * 1024 * 1024;
    private const int Remembered = 16;

    private readonly object _gate = new();
    private readonly HashSet<string> _warmed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _order = new();

    public void Prepare(string path)
    {
        lock (_gate)
        {
            if (!_warmed.Add(path))
            {
                return;
            }

            _order.Enqueue(path);
            while (_order.Count > Remembered)
            {
                _warmed.Remove(_order.Dequeue());
            }
        }

        _ = Task.Run(() => WarmUp(path));
    }

    private void WarmUp(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            var buffer = new byte[1 << 16];
            var read = 0;
            while (read < Head)
            {
                var count = stream.Read(buffer, 0, buffer.Length);
                if (count <= 0)
                {
                    return;
                }

                read += count;
            }

            if (stream.Length > Head + Tail)
            {
                stream.Seek(-Tail, SeekOrigin.End);
                while (stream.Read(buffer, 0, buffer.Length) > 0)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.Warn($"Préparation impossible ({ex.Message}) : {path}");
        }
    }
}
