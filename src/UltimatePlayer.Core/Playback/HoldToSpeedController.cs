using UltimatePlayer.Core.Timing;

namespace UltimatePlayer.Core.Playback;

/// <summary>États de la machine du maintien du clic gauche.</summary>
public enum HoldState
{
    /// <summary>Aucun appui en cours.</summary>
    Idle,

    /// <summary>Appui en cours, délai de déclenchement pas encore écoulé : un relâchement donnera un clic court.</summary>
    Pressed,

    /// <summary>Maintien actif : la lecture est en 2x, la vitesse d'origine sera restaurée.</summary>
    Holding,

    /// <summary>
    /// Appui long sans effet (lecture en pause, vitesse déjà ≥ 2x, second clic d'un double-clic,
    /// ou glissement qui a déjà changé de fichier) : le relâchement ne fait rien.
    /// </summary>
    Consumed,

    /// <summary>
    /// La souris a bougé de façon significative avant le 2x : ce n'est ni un clic ni un maintien.
    /// Un glissement assez horizontal change de fichier ; le relâchement ne fait rien.
    /// </summary>
    Dragging,
}

/// <summary>Effet d'un déplacement de la souris pendant l'appui.</summary>
public enum DragMode
{
    /// <summary>Glissement horizontal : fichier précédent ou suivant (vidéo à 100 %, photo ajustée).</summary>
    Swipe,

    /// <summary>Déplacement de l'image zoomée, qui suit la souris (vidéo zoomée).</summary>
    Pan,

    /// <summary>Les déplacements sont ignorés : seuls le clic et le maintien comptent.</summary>
    None,
}

/// <summary>Déplacement de la souris depuis le point précédent, en unités d'interface.</summary>
public readonly record struct DragDelta(double X, double Y);

/// <summary>Sens d'un glissement horizontal sur la vidéo.</summary>
public enum SwipeDirection
{
    /// <summary>Glissement vers la gauche : fichier précédent.</summary>
    Previous,

    /// <summary>Glissement vers la droite : fichier suivant.</summary>
    Next,
}

/// <summary>
/// Maintien du clic gauche sur la vidéo : passage en 2x après 250 ms d'appui continu,
/// retour exact à la vitesse précédente au relâchement. Un appui plus court est un clic (lecture/pause),
/// un double-clic bascule le plein écran et ses deux clics s'annulent côté pause.
/// <para>
/// Glissement : si la souris s'éloigne de plus de <see cref="DragTolerance"/> avant le 2x, l'appui devient un geste
/// (ni pause, ni 2x). Dès que le déplacement horizontal atteint <see cref="SwipeDistance"/> en restant nettement
/// horizontal, le fichier suivant (vers la droite) ou précédent (vers la gauche) est demandé, une seule fois par appui.
/// Un maintien immobile qui a déjà déclenché le 2x reste un 2x jusqu'au relâchement.
/// </para>
/// <para>
/// La vue transmet seulement l'appui, le relâchement et l'annulation (perte de capture ou de focus,
/// fenêtre réduite, bascule du plein écran, erreur de lecture, touche Échap).
/// Toutes les méthodes doivent être appelées depuis le même thread (celui de l'interface).
/// </para>
/// </summary>
public sealed class HoldToSpeedController
{
    public static readonly TimeSpan DefaultHoldDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>Déplacement (en unités d'interface) au-delà duquel l'appui n'est plus un clic ni un maintien.</summary>
    public const double DragTolerance = 10;

    /// <summary>Déplacement horizontal qui déclenche le changement de fichier.</summary>
    public const double SwipeDistance = 80;

    /// <summary>Le déplacement horizontal doit valoir au moins ce multiple du déplacement vertical.</summary>
    public const double SwipeDominance = 1.5;

    private readonly IPlaybackSpeedTarget _target;
    private readonly IDelayTimer _timer;
    private double _speedToRestore;
    private double _originX;
    private double _originY;
    private double _lastX;
    private double _lastY;
    private DragMode _dragMode;

    public HoldToSpeedController(IPlaybackSpeedTarget target, IDelayTimer timer, TimeSpan? holdDelay = null)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        HoldDelay = holdDelay ?? DefaultHoldDelay;
    }

    public TimeSpan HoldDelay { get; }

    public HoldState State { get; private set; }

    /// <summary>Vrai quand la vitesse a réellement été passée à 2x par le maintien.</summary>
    public bool IsBoosting => State == HoldState.Holding;

    /// <summary>Vitesse qui sera rétablie au relâchement (pendant un maintien actif).</summary>
    public double? SpeedToRestore => IsBoosting ? _speedToRestore : null;

    /// <summary>Clic court : basculer lecture/pause.</summary>
    public event EventHandler? ShortClick;

    /// <summary>Double-clic : basculer le plein écran.</summary>
    public event EventHandler? DoubleClick;

    /// <summary>Le 2x commence : afficher l'indicateur « 2x ».</summary>
    public event EventHandler? BoostStarted;

    /// <summary>Le 2x se termine : masquer l'indicateur.</summary>
    public event EventHandler? BoostEnded;

    /// <summary>Glissement horizontal reconnu : changer de fichier (une fois par appui).</summary>
    public event EventHandler<SwipeDirection>? Swiped;

    /// <summary>Déplacement de l'image zoomée (mode <see cref="DragMode.Pan"/>).</summary>
    public event EventHandler<DragDelta>? Panned;

    /// <summary>Appui du bouton gauche sur la zone vidéo (après capture de la souris par la vue).</summary>
    /// <param name="clickCount">Nombre de clics rapprochés donné par le système (2 pour un double-clic).</param>
    /// <param name="x">Position horizontale de l'appui (unités d'interface).</param>
    /// <param name="y">Position verticale de l'appui.</param>
    /// <param name="drag">Effet d'un déplacement significatif : changer de fichier, déplacer l'image zoomée, ou rien.</param>
    public void Press(int clickCount = 1, double x = 0, double y = 0, DragMode drag = DragMode.Swipe)
    {
        if (State != HoldState.Idle)
        {
            // Appui sans relâchement reçu : on repart d'un état propre, vitesse restaurée.
            Cancel();
        }

        if (clickCount >= 2)
        {
            // Second clic d'un double-clic : il annule le premier côté pause, puis plein écran.
            // Il ne déclenche jamais le 2x.
            State = HoldState.Consumed;
            ShortClick?.Invoke(this, EventArgs.Empty);
            DoubleClick?.Invoke(this, EventArgs.Empty);
            return;
        }

        _originX = x;
        _originY = y;
        _lastX = x;
        _lastY = y;
        _dragMode = drag;
        State = HoldState.Pressed;
        _timer.Start(HoldDelay, OnHoldDelayElapsed);
    }

    /// <summary>Déplacement de la souris pendant l'appui (la vue a capturé la souris).</summary>
    public void Move(double x, double y)
    {
        if (_dragMode == DragMode.None || State is not (HoldState.Pressed or HoldState.Dragging))
        {
            return; // Maintien 2x en cours, appui consommé ou glissement déjà traité : rien.
        }

        var dx = x - _originX;
        var dy = y - _originY;
        if (State == HoldState.Pressed)
        {
            if ((dx * dx) + (dy * dy) <= DragTolerance * DragTolerance)
            {
                return; // Tremblement de la main : c'est encore un clic ou un maintien.
            }

            _timer.Stop(); // Plus de 2x pour cet appui.
            State = HoldState.Dragging;
        }

        if (_dragMode == DragMode.Pan)
        {
            // L'image suit la souris depuis le dernier point (le premier pas rattrape le seuil de tolérance).
            var delta = new DragDelta(x - _lastX, y - _lastY);
            _lastX = x;
            _lastY = y;
            Panned?.Invoke(this, delta);
            return;
        }

        if (Math.Abs(dx) >= SwipeDistance && Math.Abs(dx) >= SwipeDominance * Math.Abs(dy))
        {
            State = HoldState.Consumed; // Une seule navigation par geste.
            Swiped?.Invoke(this, dx > 0 ? SwipeDirection.Next : SwipeDirection.Previous);
        }
    }

    /// <summary>Relâchement du bouton gauche (reçu même hors de la fenêtre grâce à la capture).</summary>
    public void Release()
    {
        switch (State)
        {
            case HoldState.Pressed:
                _timer.Stop();
                State = HoldState.Idle;
                ShortClick?.Invoke(this, EventArgs.Empty);
                break;

            case HoldState.Holding:
                EndBoost();
                break;

            case HoldState.Consumed:
            case HoldState.Dragging:
                State = HoldState.Idle;
                break;
        }
    }

    /// <summary>
    /// Annule l'appui en cours sans produire de clic, et restaure la vitesse d'origine si le 2x était actif.
    /// À appeler sur perte de capture ou de focus, fenêtre réduite, bascule du plein écran,
    /// erreur de lecture ou touche Échap.
    /// </summary>
    public void Cancel()
    {
        switch (State)
        {
            case HoldState.Pressed:
                _timer.Stop();
                State = HoldState.Idle;
                break;

            case HoldState.Holding:
                EndBoost();
                break;

            case HoldState.Consumed:
            case HoldState.Dragging:
                State = HoldState.Idle;
                break;
        }
    }

    /// <summary>
    /// L'utilisateur choisit une vitesse pendant un maintien actif : elle devient la vitesse à restaurer
    /// au relâchement, le 2x reste en place. Renvoie faux hors maintien (l'appelant applique la vitesse lui-même).
    /// </summary>
    public bool TryDeferSpeedChange(double speed)
    {
        if (!IsBoosting)
        {
            return false;
        }

        _speedToRestore = speed;
        return true;
    }

    private void OnHoldDelayElapsed()
    {
        if (State != HoldState.Pressed)
        {
            return;
        }

        if (!_target.IsPlaying || _target.Speed >= PlaybackSpeeds.Hold - 0.001)
        {
            // En pause ou déjà à 2x ou plus : le maintien ne change rien.
            State = HoldState.Consumed;
            return;
        }

        _speedToRestore = _target.Speed;
        _target.Speed = PlaybackSpeeds.Hold;
        State = HoldState.Holding;
        BoostStarted?.Invoke(this, EventArgs.Empty);
    }

    private void EndBoost()
    {
        State = HoldState.Idle;
        _target.Speed = _speedToRestore;
        BoostEnded?.Invoke(this, EventArgs.Empty);
    }
}
