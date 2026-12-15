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
/// Visibilité centralisée du HUD (tous les contrôles superposés à la vidéo).
/// <list type="bullet">
/// <item>Les contrôles disparaissent après le délai réglé (3 s par défaut) sans mouvement de souris, et restent
/// affichés tant qu'une raison de les garder est active (<see cref="ControlsPin"/>).</item>
/// <item>Une fois masqués, ils ne réapparaissent qu'après un vrai déplacement (<see cref="WakeDistance"/>) :
/// une souris presque immobile ne les fait pas clignoter.</item>
/// <item>Clic droit (<see cref="HideByUser"/>) : tout disparaît aussitôt, même ce qui était retenu (pause, menu…),
/// jusqu'à un déplacement plus net (<see cref="UserHiddenWakeDistance"/>) ou une action au clavier.</item>
/// </list>
/// </summary>
public sealed class ControlsAutoHide
{
    /// <summary>Déplacement (unités d'interface) qui fait réapparaître des contrôles masqués par le délai.</summary>
    public const double WakeDistance = 3;

    /// <summary>Déplacement qui fait réapparaître des contrôles masqués par un clic droit.</summary>
    public const double UserHiddenWakeDistance = 8;

    private readonly IDelayTimer _timer;
    private ControlsPin _pins;
    private bool _hasAnchor;
    private double _anchorX;
    private double _anchorY;

    public ControlsAutoHide(IDelayTimer timer, TimeSpan? hideDelay = null)
    {
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        HideDelay = hideDelay ?? TimeSpan.FromSeconds(3);
    }

    public TimeSpan HideDelay { get; set; }

    public bool IsVisible { get; private set; } = true;

    public ControlsPin Pins => _pins;

    /// <summary>Vrai après un clic droit, jusqu'au prochain vrai mouvement ou à une action au clavier.</summary>
    public bool IsHiddenByUser { get; private set; }

    /// <summary>Changement de <see cref="IsVisible"/> ou de <see cref="IsHiddenByUser"/>.</summary>
    public event EventHandler? VisibilityChanged;

    /// <summary>Action explicite (clavier, clic) : affiche et relance le délai, même après un clic droit.</summary>
    public void Activity()
    {
        var changed = IsHiddenByUser;
        IsHiddenByUser = false;
        if (!SetVisible(true) && changed)
        {
            VisibilityChanged?.Invoke(this, EventArgs.Empty);
        }

        Restart();
    }

    /// <summary>
    /// Mouvement de souris (position à l'écran, unités d'interface). Contrôles affichés : le délai repart.
    /// Contrôles masqués : ils ne réapparaissent qu'après un déplacement suffisant depuis la dernière position connue.
    /// </summary>
    public void PointerMoved(double x, double y)
    {
        if (IsVisible)
        {
            SetAnchor(x, y);
            Restart();
            return;
        }

        if (_hasAnchor)
        {
            var threshold = IsHiddenByUser ? UserHiddenWakeDistance : WakeDistance;
            var dx = x - _anchorX;
            var dy = y - _anchorY;
            if ((dx * dx) + (dy * dy) < threshold * threshold)
            {
                return;
            }
        }

        SetAnchor(x, y);
        Activity();
    }

    /// <summary>Clic droit sur la vidéo : tout le HUD disparaît aussitôt, quelles que soient les raisons de le garder.</summary>
    public void HideByUser(double x, double y)
    {
        SetAnchor(x, y);
        _timer.Stop();
        var changed = !IsHiddenByUser;
        IsHiddenByUser = true;
        if (!SetVisible(false) && changed)
        {
            VisibilityChanged?.Invoke(this, EventArgs.Empty);
        }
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
            if (!IsHiddenByUser)
            {
                SetVisible(true); // Après un clic droit, seule l'action de l'utilisateur fait réapparaître le HUD.
            }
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
        if (_pins == ControlsPin.None && !IsHiddenByUser)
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

    private void SetAnchor(double x, double y)
    {
        _hasAnchor = true;
        _anchorX = x;
        _anchorY = y;
    }

    private bool SetVisible(bool visible)
    {
        if (IsVisible == visible)
        {
            return false;
        }

        IsVisible = visible;
        VisibilityChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
