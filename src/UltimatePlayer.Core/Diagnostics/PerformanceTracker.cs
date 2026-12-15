using System.Diagnostics;

namespace UltimatePlayer.Core.Diagnostics;

/// <summary>
/// Chronomètre « demande d'ouverture → première image ». N'écrit dans le journal que si le réglage
/// « Journal de performance » est actif. Toutes les méthodes s'appellent depuis le thread d'interface.
/// </summary>
public sealed class PerformanceTracker
{
    private readonly IAppLogger _logger;
    private readonly Func<DateTime>? _processStartTime;
    private long _openStarted;
    private string? _currentLabel;
    private bool _firstOpenOfProcess = true;

    public PerformanceTracker(IAppLogger logger, Func<DateTime>? processStartTime = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _processStartTime = processStartTime;
    }

    public bool Enabled { get; set; }

    /// <summary>Dernière mesure ouverture → première image.</summary>
    public TimeSpan? LastOpenDuration { get; private set; }

    /// <summary>Note l'instant de la demande d'ouverture.</summary>
    public void OpenRequested(string label, string origin)
    {
        _openStarted = Stopwatch.GetTimestamp();
        _currentLabel = $"{origin} : {label}";
    }

    /// <summary>Première image affichée (ou lecture démarrée pour un audio, photo décodée).</summary>
    public void FirstFrame()
    {
        if (_currentLabel is null)
        {
            return;
        }

        var elapsed = Stopwatch.GetElapsedTime(_openStarted);
        LastOpenDuration = elapsed;
        if (Enabled)
        {
            var message = $"Perf ouverture → première image : {elapsed.TotalMilliseconds:0} ms ({_currentLabel})";
            if (_firstOpenOfProcess && _processStartTime is not null)
            {
                var sinceStart = DateTime.Now - _processStartTime();
                message += $" ; depuis le lancement du processus : {sinceStart.TotalMilliseconds:0} ms";
            }

            _logger.Info(message);
        }

        _firstOpenOfProcess = false;
        _currentLabel = null;
    }

    /// <summary>Étape du démarrage (fenêtre affichée, surface vidéo prête…), datée depuis le lancement du processus.</summary>
    public void Milestone(string what)
    {
        if (!Enabled)
        {
            return;
        }

        var message = $"Perf étape : {what}";
        if (_processStartTime is not null)
        {
            message += $" ({(DateTime.Now - _processStartTime()).TotalMilliseconds:0} ms depuis le lancement du processus)";
        }

        _logger.Info(message);
    }

    /// <summary>Mesure libre (analyse du dossier…).</summary>
    public void Record(string what, TimeSpan duration)
    {
        if (Enabled)
        {
            _logger.Info($"Perf {what} : {duration.TotalMilliseconds:0} ms");
        }
    }
}
