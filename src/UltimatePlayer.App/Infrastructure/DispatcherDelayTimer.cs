using System.Windows.Threading;
using UltimatePlayer.Core.Timing;

namespace UltimatePlayer.App.Infrastructure;

/// <summary>Minuterie à un coup sur le thread d'interface (implémentation WPF de <see cref="IDelayTimer"/>).</summary>
public sealed class DispatcherDelayTimer : IDelayTimer
{
    private readonly DispatcherTimer _timer;
    private Action? _callback;

    public DispatcherDelayTimer(DispatcherPriority priority = DispatcherPriority.Normal)
    {
        _timer = new DispatcherTimer(priority);
        _timer.Tick += OnTick;
    }

    public bool IsRunning => _timer.IsEnabled;

    public void Start(TimeSpan delay, Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        _timer.Stop();
        _callback = callback;
        _timer.Interval = delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
        _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
        _callback = null;
    }

    public void Dispose() => Stop();

    private void OnTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        var callback = _callback;
        _callback = null;
        callback?.Invoke();
    }
}
