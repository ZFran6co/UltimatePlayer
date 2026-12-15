using System.Diagnostics;
using System.Windows.Threading;
using UltimatePlayer.Core.Diagnostics;

namespace UltimatePlayer.App.Infrastructure;

/// <summary>
/// Détecte les gels du thread d'interface (journal des performances) : toutes les 100 ms, un thread de fond
/// dépose une opération vide à la priorité des entrées (clavier, souris) et mesure le temps avant son exécution.
/// Au-delà de <see cref="Threshold"/>, la durée du gel est journalisée.
/// </summary>
internal sealed class UiStallMonitor : IDisposable
{
    private static readonly TimeSpan Threshold = TimeSpan.FromMilliseconds(100);
    private readonly Dispatcher _dispatcher;
    private readonly IAppLogger _logger;
    private readonly Func<bool> _enabled;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stop = new(false);

    public UiStallMonitor(Dispatcher dispatcher, IAppLogger logger, Func<bool> enabled)
    {
        _dispatcher = dispatcher;
        _logger = logger;
        _enabled = enabled;
        _thread = new Thread(Run) { IsBackground = true, Name = "Détection des gels", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop.Set();
        _thread.Join(TimeSpan.FromSeconds(1));
        _stop.Dispose();
    }

    private void Run()
    {
        while (!_stop.Wait(100))
        {
            if (!_enabled() || _dispatcher.HasShutdownStarted)
            {
                continue;
            }

            var started = Stopwatch.GetTimestamp();
            var operation = _dispatcher.BeginInvoke(DispatcherPriority.Input, static () => { });
            while (operation.Status is DispatcherOperationStatus.Pending or DispatcherOperationStatus.Executing)
            {
                if (_stop.Wait(10))
                {
                    return;
                }
            }

            var elapsed = Stopwatch.GetElapsedTime(started);
            if (elapsed > Threshold && operation.Status == DispatcherOperationStatus.Completed)
            {
                _logger.Info($"Perf gel de l'interface : {elapsed.TotalMilliseconds:0} ms");
            }
        }
    }
}
