namespace UltimatePlayer.Core.Timing;

/// <summary>
/// Minuterie à un coup, abstraite pour que la logique soit testable sans interface.
/// L'application l'implémente avec un DispatcherTimer (rappel sur le thread d'interface).
/// </summary>
public interface IDelayTimer : IDisposable
{
    /// <summary>Démarre (ou redémarre) la minuterie : <paramref name="callback"/> sera appelé une fois après <paramref name="delay"/>.</summary>
    void Start(TimeSpan delay, Action callback);

    /// <summary>Annule le rappel en attente, s'il y en a un.</summary>
    void Stop();

    bool IsRunning { get; }
}
