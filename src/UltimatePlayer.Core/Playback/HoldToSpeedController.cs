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
    /// Appui long sans effet (lecture en pause, vitesse déjà ≥ 2x, ou second clic d'un double-clic) :
    /// le relâchement ne fait rien.
    /// </summary>
    Consumed,
}

/// <summary>
/// Maintien du clic gauche sur la vidéo : passage en 2x après 250 ms d'appui continu,
/// retour exact à la vitesse précédente au relâchement. Un appui plus court est un clic (lecture/pause),
/// un double-clic bascule le plein écran et ses deux clics s'annulent côté pause.
/// <para>
/// La vue transmet seulement l'appui, le relâchement et l'annulation (perte de capture ou de focus,
/// fenêtre réduite, bascule du plein écran, erreur de lecture, touche Échap).
/// Toutes les méthodes doivent être appelées depuis le même thread (celui de l'interface).
/// </para>
/// </summary>
public sealed class HoldToSpeedController
{
    public static readonly TimeSpan DefaultHoldDelay = TimeSpan.FromMilliseconds(250);

    private readonly IPlaybackSpeedTarget _target;
    private readonly IDelayTimer _timer;
    private double _speedToRestore;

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

    /// <summary>Appui du bouton gauche sur la zone vidéo (après capture de la souris par la vue).</summary>
    /// <param name="clickCount">Nombre de clics rapprochés donné par le système (2 pour un double-clic).</param>
    public void Press(int clickCount = 1)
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

        State = HoldState.Pressed;
        _timer.Start(HoldDelay, OnHoldDelayElapsed);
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
