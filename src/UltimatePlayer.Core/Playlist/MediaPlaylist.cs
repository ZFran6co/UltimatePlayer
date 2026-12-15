using UltimatePlayer.Core.Media;
using UltimatePlayer.Core.Sorting;

namespace UltimatePlayer.Core.Playlist;

/// <summary>
/// Liste de lecture temporaire construite à partir du dossier du fichier ouvert.
/// <para>
/// Elle n'est pas thread-safe : un seul propriétaire (le thread d'interface) la manipule ;
/// l'analyse du dossier et la surveillance tournent ailleurs et lui transmettent leurs résultats.
/// </para>
/// </summary>
public sealed class MediaPlaylist
{
    private const int MaxShuffleHistory = 2000;

    private readonly List<PlaylistItem> _items = [];
    private readonly Random _random;
    private IComparer<PlaylistItem> _comparer;
    private PlaylistSortOrder _sortOrder;
    private int _currentIndex = -1;
    private ShuffleState? _shuffle;
    private bool _loopFolder;

    public MediaPlaylist(PlaylistSortOrder sortOrder = PlaylistSortOrder.Name, Random? random = null)
    {
        _sortOrder = sortOrder;
        _comparer = CreateComparer(sortOrder);
        _random = random ?? new Random();
    }

    /// <summary>Éléments dans l'ordre de tri (nom ou date), indépendamment du mode aléatoire.</summary>
    public IReadOnlyList<PlaylistItem> Items => _items;

    public int Count => _items.Count;

    /// <summary>Index du fichier courant dans <see cref="Items"/>, -1 si la liste est vide.</summary>
    public int CurrentIndex => _currentIndex;

    public PlaylistItem? Current => _currentIndex >= 0 ? _items[_currentIndex] : null;

    /// <summary>Dossier analysé (celui du fichier ouvert).</summary>
    public string? FolderPath { get; private set; }

    /// <summary>Vrai une fois l'analyse du dossier appliquée : la navigation devient possible.</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>« Boucler le dossier » : après le dernier fichier, revient au premier (et inversement).</summary>
    public bool LoopFolder
    {
        get => _loopFolder;
        set
        {
            _loopFolder = value;
            if (_shuffle is not null)
            {
                _shuffle.PendingNext = null;
            }
        }
    }

    public bool IsShuffleEnabled => _shuffle is not null;

    /// <summary>Position affichée, par exemple « 50 / 100 ».</summary>
    public string PositionText => _currentIndex < 0 ? string.Empty : $"{_currentIndex + 1} / {_items.Count}";

    public PlaylistSortOrder SortOrder
    {
        get => _sortOrder;
        set
        {
            if (_sortOrder == value)
            {
                return;
            }

            _sortOrder = value;
            _comparer = CreateComparer(value);
            var current = Current;
            _items.Sort(_comparer);
            _currentIndex = current is null ? -1 : IndexOf(current.Path);
        }
    }

    /// <summary>
    /// Démarre une nouvelle liste avec le seul fichier ouvert, sans attendre l'analyse du dossier :
    /// la lecture commence aussitôt.
    /// </summary>
    public void Start(string filePath, DateTime lastWriteTimeUtc = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        var fullPath = Path.GetFullPath(filePath);
        _items.Clear();
        _items.Add(new PlaylistItem(fullPath, lastWriteTimeUtc));
        _currentIndex = 0;
        FolderPath = Path.GetDirectoryName(fullPath);
        IsLoaded = false;
        if (_shuffle is not null)
        {
            ResetShuffle();
        }
    }

    /// <summary>
    /// Applique le résultat de l'analyse du dossier. Le fichier courant est conservé,
    /// même s'il n'apparaît pas dans <paramref name="entries"/> (fichier masqué par exemple).
    /// </summary>
    public void Load(IEnumerable<FileEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var current = Current;
        var seen = new HashSet<string>(PathComparison.Comparer);
        _items.Clear();
        foreach (var entry in entries)
        {
            if (MediaFormats.IsPlayable(entry.Path) && seen.Add(entry.Path))
            {
                _items.Add(PlaylistItem.From(entry));
            }
        }

        if (current is not null && !seen.Contains(current.Path))
        {
            _items.Add(current);
        }

        _items.Sort(_comparer);
        _currentIndex = current is null ? (_items.Count > 0 ? 0 : -1) : IndexOf(current.Path);
        IsLoaded = true;
        if (_shuffle is not null)
        {
            ResetShuffle();
        }
    }

    /// <summary>Vide la liste (dossier devenu inaccessible).</summary>
    public void Clear()
    {
        _items.Clear();
        _currentIndex = -1;
        IsLoaded = false;
        if (_shuffle is not null)
        {
            ResetShuffle();
        }
    }

    /// <summary>Active ou désactive l'aléatoire. La désactivation reprend l'ordre de tri à partir du fichier courant.</summary>
    public void SetShuffle(bool enabled)
    {
        if (enabled == IsShuffleEnabled)
        {
            return;
        }

        if (enabled)
        {
            _shuffle = new ShuffleState();
            ResetShuffle();
        }
        else
        {
            _shuffle = null;
        }
    }

    public bool CanGoNext => PeekNext() is not null;

    public bool CanGoPrevious => PeekPrevious() is not null;

    /// <summary>Fichier qui serait ouvert par « Suivant », sans se déplacer (pour la préparation à l'avance).</summary>
    public PlaylistItem? PeekNext() => _shuffle is null ? ItemAt(SequentialIndex(+1)) : ItemFor(ShuffleNextPath(commit: false));

    /// <summary>Fichier qui serait ouvert par « Précédent », sans se déplacer.</summary>
    public PlaylistItem? PeekPrevious() => _shuffle is null ? ItemAt(SequentialIndex(-1)) : ItemFor(ShufflePreviousPath(commit: false));

    /// <summary>Passe au fichier suivant. Renvoie <c>null</c> (et ne bouge pas) au bout de la liste sans « Boucler le dossier ».</summary>
    public PlaylistItem? GoNext()
    {
        if (_shuffle is null)
        {
            return MoveTo(SequentialIndex(+1));
        }

        return MoveTo(IndexOfOrMinus(ShuffleNextPath(commit: true)));
    }

    /// <summary>Revient au fichier précédent (en aléatoire : le fichier réellement lu avant).</summary>
    public PlaylistItem? GoPrevious()
    {
        if (_shuffle is null)
        {
            return MoveTo(SequentialIndex(-1));
        }

        return MoveTo(IndexOfOrMinus(ShufflePreviousPath(commit: true)));
    }

    /// <summary>Rend courant un fichier de la liste (par exemple le clip produit par le Cut).</summary>
    public bool GoTo(string path)
    {
        var index = IndexOf(path);
        if (index < 0)
        {
            return false;
        }

        _currentIndex = index;
        if (_shuffle is not null)
        {
            var s = _shuffle;
            if (s.Cursor >= 0 && s.Cursor < s.History.Count && PathComparison.AreSame(s.History[s.Cursor], path))
            {
                return true;
            }

            if (s.Cursor + 1 < s.History.Count)
            {
                s.History.RemoveRange(s.Cursor + 1, s.History.Count - s.Cursor - 1);
            }

            AppendToHistory(path);
            RemoveFromRemaining(path);
        }

        return true;
    }

    public int IndexOf(string path)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (PathComparison.AreSame(_items[i].Path, path))
            {
                return i;
            }
        }

        return -1;
    }

    public bool Contains(string path) => IndexOf(path) >= 0;

    /// <summary>Ajoute un fichier apparu dans le dossier, ou met à jour sa date de modification.</summary>
    public PlaylistUpdate AddOrUpdate(FileEntry entry)
    {
        if (!BelongsToFolder(entry.Path))
        {
            return PlaylistUpdate.None;
        }

        var existing = IndexOf(entry.Path);
        if (existing >= 0)
        {
            if (_items[existing].LastWriteTimeUtc == entry.LastWriteTimeUtc)
            {
                return PlaylistUpdate.None;
            }

            var wasCurrent = existing == _currentIndex;
            RemoveAtAdjustingCurrent(existing);
            var newIndex = Insert(PlaylistItem.From(entry));
            if (wasCurrent)
            {
                _currentIndex = newIndex;
            }

            return new PlaylistUpdate(Changed: true);
        }

        Insert(PlaylistItem.From(entry));
        if (_shuffle is not null)
        {
            _shuffle.Remaining.Add(entry.Path);
        }

        return new PlaylistUpdate(Changed: true);
    }

    /// <summary>
    /// Retire un fichier disparu. S'il s'agissait du fichier courant, la liste passe au suivant
    /// (au précédent s'il était le dernier) et le signale dans le résultat.
    /// </summary>
    public PlaylistUpdate Remove(string path)
    {
        var index = IndexOf(path);
        if (index < 0)
        {
            return PlaylistUpdate.None;
        }

        var removedPath = _items[index].Path;
        var wasCurrent = index == _currentIndex;
        RemoveFromShuffle(removedPath, wasCurrent);
        _items.RemoveAt(index);

        if (!wasCurrent)
        {
            if (index < _currentIndex)
            {
                _currentIndex--;
            }

            return new PlaylistUpdate(Changed: true);
        }

        if (_items.Count == 0)
        {
            _currentIndex = -1;
            return new PlaylistUpdate(Changed: true, CurrentRemoved: true, NewCurrent: null);
        }

        int newIndex;
        _currentIndex = -1;
        if (_shuffle is not null)
        {
            newIndex = IndexOfOrMinus(ShuffleNextPath(commit: true));
            if (newIndex < 0)
            {
                newIndex = Math.Min(index, _items.Count - 1);
                AppendToHistory(_items[newIndex].Path);
                RemoveFromRemaining(_items[newIndex].Path);
            }
        }
        else if (index < _items.Count)
        {
            newIndex = index;
        }
        else
        {
            newIndex = LoopFolder ? 0 : _items.Count - 1;
        }

        _currentIndex = newIndex;
        return new PlaylistUpdate(Changed: true, CurrentRemoved: true, NewCurrent: _items[newIndex]);
    }

    /// <summary>Applique un renommage : le fichier courant renommé reste courant, sans interruption.</summary>
    public PlaylistUpdate Rename(string oldPath, FileEntry newEntry)
    {
        var index = IndexOf(oldPath);
        var newBelongs = BelongsToFolder(newEntry.Path);
        if (index < 0)
        {
            return newBelongs ? AddOrUpdate(newEntry) : PlaylistUpdate.None;
        }

        if (!newBelongs)
        {
            return Remove(oldPath);
        }

        var oldFullPath = _items[index].Path;
        var wasCurrent = index == _currentIndex;
        RemoveAtAdjustingCurrent(index);

        var duplicate = IndexOf(newEntry.Path);
        if (duplicate >= 0)
        {
            if (duplicate == _currentIndex)
            {
                wasCurrent = true;
            }

            RemoveAtAdjustingCurrent(duplicate);
        }

        var newIndex = Insert(PlaylistItem.From(newEntry));
        if (wasCurrent)
        {
            _currentIndex = newIndex;
        }

        if (_shuffle is not null)
        {
            ReplaceInShuffle(oldFullPath, newEntry.Path);
        }

        return new PlaylistUpdate(Changed: true, CurrentRenamed: wasCurrent);
    }

    private bool BelongsToFolder(string path)
    {
        if (!MediaFormats.IsPlayable(path))
        {
            return false;
        }

        return FolderPath is null || PathComparison.AreSame(Path.GetDirectoryName(path), FolderPath);
    }

    private int Insert(PlaylistItem item)
    {
        var position = _items.BinarySearch(item, _comparer);
        if (position < 0)
        {
            position = ~position;
        }

        _items.Insert(position, item);
        if (_currentIndex >= position)
        {
            _currentIndex++;
        }

        return position;
    }

    private void RemoveAtAdjustingCurrent(int index)
    {
        _items.RemoveAt(index);
        if (index < _currentIndex)
        {
            _currentIndex--;
        }
        else if (index == _currentIndex)
        {
            _currentIndex = -1;
        }
    }

    private int SequentialIndex(int step)
    {
        if (_items.Count == 0)
        {
            return -1;
        }

        if (_currentIndex < 0)
        {
            // Plus de fichier courant (supprimé) : on repart d'une extrémité.
            return step > 0 ? 0 : _items.Count - 1;
        }

        if (_items.Count < 2)
        {
            return -1;
        }

        var target = _currentIndex + step;
        if (target >= 0 && target < _items.Count)
        {
            return target;
        }

        if (!LoopFolder)
        {
            return -1;
        }

        return step > 0 ? 0 : _items.Count - 1;
    }

    private PlaylistItem? MoveTo(int index)
    {
        if (index < 0)
        {
            return null;
        }

        _currentIndex = index;
        return _items[index];
    }

    private PlaylistItem? ItemAt(int index) => index >= 0 ? _items[index] : null;

    private PlaylistItem? ItemFor(string? path) => path is null ? null : ItemAt(IndexOf(path));

    private int IndexOfOrMinus(string? path) => path is null ? -1 : IndexOf(path);

    private static IComparer<PlaylistItem> CreateComparer(PlaylistSortOrder order) => order switch
    {
        PlaylistSortOrder.ModifiedDate => Comparer<PlaylistItem>.Create(static (a, b) =>
        {
            var byDate = a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc);
            return byDate != 0 ? byDate : FileNameComparer.Instance.Compare(a.Path, b.Path);
        }),
        _ => Comparer<PlaylistItem>.Create(static (a, b) => FileNameComparer.Instance.Compare(a.Path, b.Path)),
    };

    // ---------------------------------------------------------------- Aléatoire

    private void ResetShuffle()
    {
        var s = _shuffle!;
        s.History.Clear();
        s.Remaining.Clear();
        s.PendingNext = null;
        s.Cursor = -1;
        var current = Current;
        if (current is not null)
        {
            s.History.Add(current.Path);
            s.Cursor = 0;
        }

        foreach (var item in _items)
        {
            if (current is null || !PathComparison.AreSame(item.Path, current.Path))
            {
                s.Remaining.Add(item.Path);
            }
        }
    }

    private string? ShuffleNextPath(bool commit)
    {
        var s = _shuffle!;
        if (s.Cursor + 1 < s.History.Count)
        {
            var redo = s.History[s.Cursor + 1];
            if (commit)
            {
                s.Cursor++;
            }

            return redo;
        }

        if (s.PendingNext is null)
        {
            if (s.Remaining.Count == 0)
            {
                if (!LoopFolder || _items.Count < 2)
                {
                    return null;
                }

                // Nouveau cycle : tout sauf le fichier courant, pour ne pas le rejouer aussitôt.
                var current = Current?.Path;
                foreach (var item in _items)
                {
                    if (!PathComparison.AreSame(item.Path, current))
                    {
                        s.Remaining.Add(item.Path);
                    }
                }
            }

            s.PendingNext = s.Remaining[_random.Next(s.Remaining.Count)];
        }

        var next = s.PendingNext;
        if (commit)
        {
            s.PendingNext = null;
            RemoveFromRemaining(next);
            AppendToHistory(next);
        }

        return next;
    }

    private string? ShufflePreviousPath(bool commit)
    {
        var s = _shuffle!;
        if (s.Cursor <= 0 || s.Cursor > s.History.Count)
        {
            return null;
        }

        var previous = s.History[s.Cursor - 1];
        if (commit)
        {
            s.Cursor--;
        }

        return previous;
    }

    private void AppendToHistory(string path)
    {
        var s = _shuffle!;
        s.History.Add(path);
        s.Cursor = s.History.Count - 1;
        if (s.History.Count > MaxShuffleHistory)
        {
            var excess = s.History.Count - MaxShuffleHistory / 2;
            s.History.RemoveRange(0, excess);
            s.Cursor -= excess;
        }
    }

    private void RemoveFromRemaining(string path)
    {
        var s = _shuffle!;
        var index = s.Remaining.FindIndex(p => PathComparison.AreSame(p, path));
        if (index >= 0)
        {
            s.Remaining.RemoveAt(index);
        }

        if (PathComparison.AreSame(s.PendingNext, path))
        {
            s.PendingNext = null;
        }
    }

    private void RemoveFromShuffle(string path, bool wasCurrent)
    {
        if (_shuffle is null)
        {
            return;
        }

        var s = _shuffle;
        RemoveFromRemaining(path);
        for (var i = s.History.Count - 1; i >= 0; i--)
        {
            if (!PathComparison.AreSame(s.History[i], path))
            {
                continue;
            }

            s.History.RemoveAt(i);
            if (i < s.Cursor || (i == s.Cursor && wasCurrent))
            {
                // Le curseur se replace sur le fichier lu juste avant.
                s.Cursor--;
            }
        }

        s.Cursor = Math.Min(s.Cursor, s.History.Count - 1);
    }

    private void ReplaceInShuffle(string oldPath, string newPath)
    {
        var s = _shuffle!;
        for (var i = 0; i < s.History.Count; i++)
        {
            if (PathComparison.AreSame(s.History[i], oldPath))
            {
                s.History[i] = newPath;
            }
        }

        var remainingIndex = s.Remaining.FindIndex(p => PathComparison.AreSame(p, oldPath));
        if (remainingIndex >= 0)
        {
            s.Remaining[remainingIndex] = newPath;
        }

        if (PathComparison.AreSame(s.PendingNext, oldPath))
        {
            s.PendingNext = newPath;
        }
    }

    private sealed class ShuffleState
    {
        /// <summary>Fichiers réellement lus, dans l'ordre.</summary>
        public List<string> History { get; } = [];

        /// <summary>Position du fichier courant dans <see cref="History"/>.</summary>
        public int Cursor { get; set; } = -1;

        /// <summary>Fichiers pas encore lus dans le cycle en cours (sans répétition jusqu'à épuisement).</summary>
        public List<string> Remaining { get; } = [];

        /// <summary>Prochain tirage, fixé dès qu'on le consulte pour que la préparation et la navigation concordent.</summary>
        public string? PendingNext { get; set; }
    }
}
