namespace UltimatePlayer.Core.Timing;

/// <summary>
/// Minuterie à un coup dont le rappel s'exécute sur un thread du pool (pour ce qui n'a pas besoin du thread d'interface).
/// Un rappel déjà parti au moment d'un <see cref="Start"/> peut encore s'exécuter : l'appelant doit le tolérer.
/// </summary>
public sealed class ThreadPoolDelayTimer : IDelayTimer
{
    private readonly object _gate = new();
    private readonly Timer _timer;
    private Action? _callback;
    private bool _disposed;

    public ThreadPoolDelayTimer()
    {
        _timer = new Timer(_ => Fire(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _callback is not null;
            }
        }
    }

    public void Start(TimeSpan delay, Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _callback = callback;
            _timer.Change(delay, Timeout.InfiniteTimeSpan);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _callback = null;
            if (!_disposed)
            {
                _timer.Change(Timeout.Infinite, Timeout.Infinite);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _callback = null;
            _disposed = true;
        }

        _timer.Dispose();
    }

    private void Fire()
    {
        Action? callback;
        lock (_gate)
        {
            callback = _callback;
            _callback = null;
        }

        callback?.Invoke();
    }
}
