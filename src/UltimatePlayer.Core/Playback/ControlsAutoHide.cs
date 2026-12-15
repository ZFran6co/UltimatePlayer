using UltimatePlayer.Core.Timing;

namespace UltimatePlayer.Core.Playback;

/// <summary>Raisons de garder les contrôles affichés.</summary>
[Flags]
public enum ControlsPin
{
    None = 0,

    /// <summary>La souris survole les contrôles.</summary>
    Hover = 1,

    /// <summary>Un menu ou un panneau est ouvert.</summary>
    Menu = 2,

    /// <summary>Lecture en pause (vidéo et audio uniquement).</summary>
    Paused = 4,

    /// <summary>Mode Cut, message d'erreur, export en cours…</summary>
    Panel = 8,
}

/// <summary>
/// Masquage automatique des contrôles : ils disparaissent après le délai réglé (3 s par défaut)
/// sans mouvement de souris et réapparaissent au moindre mouvement. Ils restent affichés tant
/// qu'une raison de les garder est active.
/// </summary>
public sealed class ControlsAutoHide
{
    private readonly IDelayTimer _timer;
    private ControlsPin _pins;

    public ControlsAutoHide(IDelayTimer timer, TimeSpan? hideDelay = null)
    {
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        HideDelay = hideDelay ?? TimeSpan.FromSeconds(3);
    }

    public TimeSpan HideDelay { get; set; }

    public bool IsVisible { get; private set; } = true;

    public ControlsPin Pins => _pins;

    public event EventHandler? VisibilityChanged;

    /// <summary>Mouvement de souris : affiche et relance le délai.</summary>
    public void Activity()
    {
        SetVisible(true);
        Restart();
    }

    public void SetPin(ControlsPin pin, bool active)
    {
        var before = _pins;
        _pins = active ? _pins | pin : _pins & ~pin;
        if (_pins == before)
        {
            return;
        }

        if (_pins != ControlsPin.None)
        {
            _timer.Stop();
            SetVisible(true);
        }
        else
        {
            Restart();
        }
    }

    /// <summary>Masque immédiatement si rien ne retient les contrôles.</summary>
    public void HideNow()
    {
        if (_pins == ControlsPin.None)
        {
            _timer.Stop();
            SetVisible(false);
        }
    }

    private void Restart()
    {
        if (_pins == ControlsPin.None)
        {
            _timer.Start(HideDelay, OnDelayElapsed);
        }
    }

    private void OnDelayElapsed()
    {
        if (_pins == ControlsPin.None)
        {
            SetVisible(false);
        }
    }

    private void SetVisible(bool visible)
    {
        if (IsVisible == visible)
        {
            return;
        }

        IsVisible = visible;
        VisibilityChanged?.Invoke(this, EventArgs.Empty);
    }
}
