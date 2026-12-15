using UltimatePlayer.Core.Timing;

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
    private readonly IDelayTimer _timer;
    private bool _pending;
    private bool _disposed;

    public DebouncedSaver(Action save, TimeSpan? delay = null)
        : this(save, new ThreadPoolDelayTimer(), delay)
    {
    }

    /// <summary>Variante dont la minuterie est fournie (les tests la pilotent à la main).</summary>
    public DebouncedSaver(Action save, IDelayTimer timer, TimeSpan? delay = null)
    {
        _save = save ?? throw new ArgumentNullException(nameof(save));
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        _delay = delay ?? TimeSpan.FromMilliseconds(400);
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
            _timer.Start(_delay, Flush);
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
            _timer.Stop();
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
