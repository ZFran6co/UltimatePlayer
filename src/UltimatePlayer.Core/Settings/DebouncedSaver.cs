namespace UltimatePlayer.Core.Settings;

/// <summary>
/// Regroupe les demandes d'enregistrement rapprochées : l'action n'est exécutée qu'après
/// un court délai sans nouvelle demande (sur un thread du pool), ou immédiatement par <see cref="Flush"/>.
/// </summary>
public sealed class DebouncedSaver : IDisposable
{
    private readonly object _gate = new();
    private readonly Action _save;
    private readonly TimeSpan _delay;
    private readonly Timer _timer;
    private bool _pending;
    private bool _disposed;

    public DebouncedSaver(Action save, TimeSpan? delay = null)
    {
        _save = save ?? throw new ArgumentNullException(nameof(save));
        _delay = delay ?? TimeSpan.FromMilliseconds(400);
        _timer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public bool HasPendingSave
    {
        get
        {
            lock (_gate)
            {
                return _pending;
            }
        }
    }

    public void Request()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _pending = true;
            _timer.Change(_delay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Exécute tout de suite l'enregistrement en attente (à la fermeture de l'application).</summary>
    public void Flush()
    {
        lock (_gate)
        {
            if (!_pending)
            {
                return;
            }

            _pending = false;
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            _save();
        }
    }

    public void Dispose()
    {
        Flush();
        lock (_gate)
        {
            _disposed = true;
        }

        _timer.Dispose();
    }
}
