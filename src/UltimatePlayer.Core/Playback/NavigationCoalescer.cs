using UltimatePlayer.Core.Timing;

namespace UltimatePlayer.Core.Playback;

/// <summary>
/// Fusion des appuis rapides sur les flèches : le premier appui ouvre aussitôt le fichier demandé ;
/// les appuis suivants rapprochés (ou une flèche maintenue) ne font que mémoriser la cible,
/// et seul le dernier fichier demandé est ouvert quand les appuis cessent.
/// </summary>
public sealed class NavigationCoalescer<T>
    where T : class
{
    public static readonly TimeSpan DefaultQuietPeriod = TimeSpan.FromMilliseconds(180);

    private readonly IDelayTimer _timer;
    private readonly Action<T> _open;
    private T? _pending;

    public NavigationCoalescer(IDelayTimer timer, Action<T> open, TimeSpan? quietPeriod = null)
    {
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        _open = open ?? throw new ArgumentNullException(nameof(open));
        QuietPeriod = quietPeriod ?? DefaultQuietPeriod;
    }

    public TimeSpan QuietPeriod { get; }

    /// <summary>Cible mémorisée qui sera ouverte à la fin de la rafale.</summary>
    public T? Pending => _pending;

    public void Request(T target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!_timer.IsRunning)
        {
            _pending = null;
            _open(target);
            _timer.Start(QuietPeriod, OnQuiet);
            return;
        }

        _pending = target;
        _timer.Start(QuietPeriod, OnQuiet);
    }

    /// <summary>Oublie la cible en attente (fermeture, changement de dossier).</summary>
    public void Reset()
    {
        _pending = null;
        _timer.Stop();
    }

    private void OnQuiet()
    {
        var pending = _pending;
        _pending = null;
        if (pending is null)
        {
            return;
        }

        _open(pending);
        // Nouvelle fenêtre de fusion : si les appuis reprennent aussitôt, ils seront encore regroupés.
        _timer.Start(QuietPeriod, OnQuiet);
    }
}
