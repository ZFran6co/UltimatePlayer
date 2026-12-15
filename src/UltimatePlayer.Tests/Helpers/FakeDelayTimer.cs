using UltimatePlayer.Core.Timing;

namespace UltimatePlayer.Tests.Helpers;

/// <summary>Minuterie pilotée à la main : le test fait « avancer le temps ».</summary>
public sealed class FakeDelayTimer : IDelayTimer
{
    private Action? _callback;
    private TimeSpan _remaining;

    public bool IsRunning => _callback is not null;

    public TimeSpan? LastDelay { get; private set; }

    public int StartCount { get; private set; }

    public void Start(TimeSpan delay, Action callback)
    {
        _callback = callback;
        _remaining = delay;
        LastDelay = delay;
        StartCount++;
    }

    public void Stop() => _callback = null;

    /// <summary>Fait avancer le temps ; déclenche le rappel si le délai est écoulé.</summary>
    public void Advance(TimeSpan elapsed)
    {
        if (_callback is null)
        {
            return;
        }

        _remaining -= elapsed;
        if (_remaining <= TimeSpan.Zero)
        {
            var callback = _callback;
            _callback = null;
            callback();
        }
    }

    public void AdvanceMs(int milliseconds) => Advance(TimeSpan.FromMilliseconds(milliseconds));

    public void Dispose() => Stop();
}
