using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltimatePlayer.App.Infrastructure;

namespace UltimatePlayer.App.ViewModels;

/// <summary>
/// Barre de fenêtre en plein écran : elle apparaît quand la souris touche le haut de l'écran (nom du clip, réduire,
/// quitter le plein écran, fermer) et disparaît peu après que la souris s'en éloigne. La fenêtre reste en plein écran.
/// </summary>
public partial class PlayerViewModel
{
    private static readonly TimeSpan WindowBarHideDelay = TimeSpan.FromSeconds(1.2);

    private DispatcherDelayTimer? _windowBarTimer;

    [ObservableProperty]
    private bool _isWindowBarVisible;

    /// <summary>Réduire la fenêtre (la vue s'en charge).</summary>
    public event EventHandler? MinimizeRequested;

    /// <summary>Fermer l'application (la vue s'en charge).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>La souris touche le haut de l'écran en plein écran : la barre apparaît et reste tant qu'on la survole.</summary>
    public void RevealWindowBar()
    {
        if (!IsFullscreen)
        {
            return;
        }

        _windowBarTimer?.Stop();
        IsWindowBarVisible = true;
    }

    /// <summary>La souris s'est éloignée de la barre : elle disparaît après un court délai.</summary>
    public void ScheduleWindowBarHide()
    {
        if (!IsWindowBarVisible)
        {
            return;
        }

        _windowBarTimer ??= new DispatcherDelayTimer();
        if (!_windowBarTimer.IsRunning)
        {
            _windowBarTimer.Start(WindowBarHideDelay, HideWindowBar);
        }
    }

    /// <summary>Survol de la barre : elle reste affichée.</summary>
    public void KeepWindowBar() => _windowBarTimer?.Stop();

    private void HideWindowBar()
    {
        _windowBarTimer?.Stop();
        IsWindowBarVisible = false;
    }

    [RelayCommand]
    private void MinimizeWindow()
    {
        _hold.Cancel();
        HideWindowBar();
        MinimizeRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CloseWindow() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
