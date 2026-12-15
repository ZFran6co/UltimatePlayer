using UltimatePlayer.Core.Media;
using UltimatePlayer.Core.Playlist;

namespace UltimatePlayer.Core.Folders;

/// <summary>
/// Surveille le dossier de la liste de lecture et regroupe les événements du système de fichiers.
/// Après un court délai sans événement, l'état réel du disque est vérifié pour chaque chemin concerné,
/// puis <see cref="ChangesDetected"/> est levé (sur un thread du pool : à remettre sur le thread d'interface).
/// </summary>
public sealed class FolderWatcher : IDisposable
{
    private readonly object _gate = new();
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _flushTimer;
    private readonly TimeSpan _quietPeriod;
    private readonly HashSet<string> _pathsToCheck = new(PathComparison.Comparer);
    private readonly List<(string OldPath, string NewPath)> _renames = [];
    private bool _disposed;

    public FolderWatcher(string folderPath, TimeSpan? quietPeriod = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(folderPath);
        FolderPath = folderPath;
        _quietPeriod = quietPeriod ?? TimeSpan.FromMilliseconds(250);
        _flushTimer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(folderPath)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
        };
        _watcher.Created += (_, e) => Queue(e.FullPath);
        _watcher.Changed += (_, e) => Queue(e.FullPath);
        _watcher.Deleted += (_, e) => Queue(e.FullPath);
        _watcher.Renamed += (_, e) => QueueRename(e.OldFullPath, e.FullPath);
        _watcher.Error += (_, e) => Error?.Invoke(this, e.GetException());
    }

    public string FolderPath { get; }

    /// <summary>Changements vérifiés, regroupés.</summary>
    public event EventHandler<IReadOnlyList<FolderChange>>? ChangesDetected;

    /// <summary>
    /// Erreur de surveillance : dépassement du tampon (il faut réanalyser le dossier)
    /// ou dossier devenu inaccessible.
    /// </summary>
    public event EventHandler<Exception>? Error;

    public void Start() => _watcher.EnableRaisingEvents = true;

    /// <summary>Force le traitement immédiat des événements en attente (utile après un Cut).</summary>
    public void Flush()
    {
        string[] paths;
        (string OldPath, string NewPath)[] renames;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            paths = [.. _pathsToCheck];
            renames = [.. _renames];
            _pathsToCheck.Clear();
            _renames.Clear();
        }

        if (paths.Length == 0 && renames.Length == 0)
        {
            return;
        }

        var changes = ComputeChanges(paths, renames);
        if (changes.Count > 0)
        {
            ChangesDetected?.Invoke(this, changes);
        }
    }

    /// <summary>Calcule les changements réels à partir de l'état du disque.</summary>
    internal static List<FolderChange> ComputeChanges(IReadOnlyCollection<string> paths, IReadOnlyList<(string OldPath, string NewPath)> renames)
    {
        var changes = new List<FolderChange>();
        var handled = new HashSet<string>(PathComparison.Comparer);

        foreach (var (oldPath, newPath) in renames)
        {
            var oldEligible = IsEligible(oldPath);
            var newEligible = IsEligible(newPath);
            var newEntry = newEligible ? FileEntry.FromDisk(newPath) : null;
            var oldStillThere = File.Exists(oldPath);

            if (oldEligible && newEntry is not null && !oldStillThere)
            {
                changes.Add(new FolderChange(FolderChangeKind.Renamed, newPath, newEntry, oldPath));
            }
            else
            {
                // Renommage depuis ou vers un nom ignoré (ex. fichier temporaire du Cut) : simple ajout ou retrait.
                if (oldEligible && !oldStillThere)
                {
                    changes.Add(new FolderChange(FolderChangeKind.Removed, oldPath));
                }

                if (newEntry is not null)
                {
                    changes.Add(new FolderChange(FolderChangeKind.AddedOrUpdated, newPath, newEntry));
                }
            }

            handled.Add(oldPath);
            handled.Add(newPath);
        }

        foreach (var path in paths)
        {
            if (handled.Contains(path) || !IsEligible(path))
            {
                continue;
            }

            var entry = FileEntry.FromDisk(path);
            changes.Add(entry is null
                ? new FolderChange(FolderChangeKind.Removed, path)
                : new FolderChange(FolderChangeKind.AddedOrUpdated, path, entry));
        }

        return changes;
    }

    private static bool IsEligible(string path) => MediaFormats.IsPlayable(path);

    private void Queue(string path)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _pathsToCheck.Add(path);
            _flushTimer.Change(_quietPeriod, Timeout.InfiniteTimeSpan);
        }
    }

    private void QueueRename(string oldPath, string newPath)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _pathsToCheck.Remove(oldPath);
            _pathsToCheck.Remove(newPath);
            _renames.Add((oldPath, newPath));
            _flushTimer.Change(_quietPeriod, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
        _flushTimer.Dispose();
    }
}
