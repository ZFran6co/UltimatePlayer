namespace UltimatePlayer.Media.Images;

/// <summary>
/// Décodage en arrière-plan de la photo courante, de la suivante et de la précédente.
/// Trois images au plus sont gardées en mémoire ; les autres décodages sont annulés.
/// </summary>
public sealed class ImagePreloader : IDisposable
{
    public const int MaxCachedImages = 3;

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Taille maximale de décodage (côté le plus long), en général la taille de l'écran.</summary>
    public int MaxDecodePixels { get; set; } = 3840;

    /// <summary>Renvoie l'image (déjà décodée si elle a été préchargée).</summary>
    public Task<LoadedImage> GetAsync(string path, bool fullResolution = false)
    {
        lock (_gate)
        {
            var key = Key(path, fullResolution);
            if (_entries.TryGetValue(key, out var existing) && !existing.Task.IsFaulted && !existing.Task.IsCanceled)
            {
                return existing.Task;
            }

            var cancellation = new CancellationTokenSource();
            var maxPixels = fullResolution ? (int?)null : MaxDecodePixels;
            var task = Task.Run(() => ImageLoader.Load(path, maxPixels, cancellation.Token), cancellation.Token);
            _entries[key] = new Entry(path, task, cancellation);
            return task;
        }
    }

    /// <summary>Lance le décodage à l'avance sans attendre le résultat.</summary>
    public void Preload(string path)
    {
        var task = GetAsync(path);
        // Une erreur de préchargement sera de nouveau rencontrée (et affichée) à l'ouverture.
        task.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>Ne garde que les images des chemins donnés (courante, suivante, précédente).</summary>
    public void Retain(IEnumerable<string?> paths)
    {
        var keep = new HashSet<string>(paths.Where(p => p is not null)!, StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            foreach (var (key, entry) in _entries.ToList())
            {
                if (!keep.Contains(entry.Path))
                {
                    entry.Cancellation.Cancel();
                    entry.Cancellation.Dispose();
                    _entries.Remove(key);
                }
            }

            // Ne garder qu'une résolution par chemin au-delà de la limite.
            while (_entries.Count > MaxCachedImages + 1)
            {
                var reduced = _entries.FirstOrDefault(e => !e.Key.EndsWith("|full", StringComparison.Ordinal) && _entries.ContainsKey(e.Value.Path + "|full"));
                if (reduced.Key is null)
                {
                    break;
                }

                _entries.Remove(reduced.Key);
            }
        }
    }

    public void Clear() => Retain([]);

    public void Dispose() => Clear();

    private static string Key(string path, bool fullResolution) => fullResolution ? path + "|full" : path;

    private sealed record Entry(string Path, Task<LoadedImage> Task, CancellationTokenSource Cancellation);
}
