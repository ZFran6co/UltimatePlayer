using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using UltimatePlayer.App.Infrastructure;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.App.ViewModels;

/// <summary>
/// Zoom de la vidéo à la souris (clic droit maintenu + molette), centré sur le curseur, 100 % au minimum.
/// La sortie vidéo de LibVLC affiche une partie de l'image (recadrage) : le décodage n'est jamais relancé.
/// </summary>
public partial class PlayerViewModel
{
    /// <summary>Durée du passage animé d'un palier à l'autre.</summary>
    private static readonly TimeSpan ZoomAnimation = TimeSpan.FromMilliseconds(120);

    private readonly VideoZoom _videoZoom = new();
    private DispatcherTimer? _zoomAnimationTimer;
    private DispatcherDelayTimer? _zoomIndicatorTimer;
    private double _zoomTarget = 1.0;
    private double _zoomFrom = 1.0;
    private DateTime _zoomStart;
    private double _zoomAnchorX;
    private double _zoomAnchorY;
    private int _wheelRemainder;

    /// <summary>Vrai quand la vidéo est agrandie (au-dessus de 100 %).</summary>
    [ObservableProperty]
    private bool _isVideoZoomed;

    [ObservableProperty]
    private bool _isZoomIndicatorVisible;

    [ObservableProperty]
    private string _zoomIndicatorText = "Zoom 100 %";

    /// <summary>Le zoom est possible : vidéo affichée (taille connue), sans erreur.</summary>
    public bool CanZoomVideo => IsVideoMode && !HasError && _videoZoom.HasVideo;

    /// <summary>Glissement pendant le maintien gauche : déplacer l'image zoomée, sinon changer de fichier.</summary>
    internal DragMode VideoDragMode => IsVideoZoomed ? DragMode.Pan : DragMode.Swipe;

    private void OnEngineVideoGeometryChanged(object? sender, EventArgs e)
    {
        if (_engine.VideoGeometry is { } geometry)
        {
            _videoZoom.SetVideo(geometry.Width, geometry.Height, geometry.SarNum, geometry.SarDen);
            OnPropertyChanged(nameof(CanZoomVideo));
        }
    }

    /// <summary>
    /// Molette pendant le maintien du clic droit, en (x, y) dans la zone vidéo : un cran (120) = un palier
    /// (100, 125, 150, 175, 200, 250, 300, 400, 500, 600, 800 %). Vers le bas à 100 % : rien.
    /// </summary>
    public void ZoomVideoWheel(double x, double y, int delta)
    {
        if (!CanZoomVideo)
        {
            return;
        }

        // Molettes « haute résolution » : les petits pas s'additionnent jusqu'à un cran.
        _wheelRemainder += delta;
        var notches = _wheelRemainder / 120;
        if (notches == 0)
        {
            return;
        }

        _wheelRemainder -= notches * 120;
        var target = VideoZoom.StepFrom(_zoomTarget, notches);
        if (Math.Abs(target - _zoomTarget) < 1e-9 && Math.Abs(target - _videoZoom.Zoom) < 1e-9)
        {
            ShowZoomIndicator(target); // Déjà en butée (100 % ou maximum) : rien ne bouge.
            return;
        }

        AnimateZoomTo(target, x, y);
    }

    /// <summary>Déplacement de l'image zoomée, en unités d'interface (l'image suit la souris).</summary>
    public void PanVideo(double dx, double dy)
    {
        if (_videoZoom.PanBy(dx, dy))
        {
            ApplyCrop();
        }
    }

    /// <summary>Retour à 100 % (touche Z, Échap). Vrai si la vidéo était zoomée.</summary>
    public bool ResetVideoZoom()
    {
        if (!IsVideoZoomed && Math.Abs(_zoomTarget - 1.0) < 1e-9)
        {
            return false;
        }

        var rect = _videoZoom.DisplayRect();
        AnimateZoomTo(1.0, rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));
        return true;
    }

    /// <summary>Nouveau fichier, fichier fermé ou photo : 100 % sans animation (l'ouverture remet l'image entière).</summary>
    private void ClearVideoZoom()
    {
        _zoomAnimationTimer?.Stop();
        _zoomTarget = 1.0;
        _wheelRemainder = 0;
        _videoZoom.Clear();
        IsVideoZoomed = false;
        IsZoomIndicatorVisible = false;
        OnPropertyChanged(nameof(CanZoomVideo));
    }

    private void AnimateZoomTo(double target, double x, double y)
    {
        _zoomTarget = target;
        _zoomFrom = _videoZoom.Zoom;
        _zoomAnchorX = x;
        _zoomAnchorY = y;
        _zoomStart = DateTime.UtcNow;
        ShowZoomIndicator(target);

        _zoomAnimationTimer ??= CreateZoomTimer();
        if (!_zoomAnimationTimer.IsEnabled)
        {
            _zoomAnimationTimer.Start();
        }

        OnZoomAnimationTick(this, EventArgs.Empty); // Premier pas tout de suite : réponse immédiate à la molette.
    }

    private DispatcherTimer CreateZoomTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += OnZoomAnimationTick;
        return timer;
    }

    private void OnZoomAnimationTick(object? sender, EventArgs e)
    {
        var progress = Math.Clamp((DateTime.UtcNow - _zoomStart).TotalMilliseconds / ZoomAnimation.TotalMilliseconds, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);

        // Interpolation géométrique : chaque palier prend le même temps, quel que soit le niveau de zoom.
        var zoom = _zoomFrom * Math.Pow(_zoomTarget / _zoomFrom, eased);
        if (progress >= 1)
        {
            zoom = _zoomTarget;
            _zoomAnimationTimer?.Stop();
        }

        if (_videoZoom.ZoomAt(_zoomAnchorX, _zoomAnchorY, zoom) || progress >= 1)
        {
            if (progress >= 1 && _zoomTarget <= 1.0)
            {
                _videoZoom.Reset(); // Exactement l'image entière, position d'origine.
            }

            ApplyCrop();
        }
    }

    private void ApplyCrop()
    {
        _engine.SetCrop(_videoZoom.Crop()?.ToGeometry());
        IsVideoZoomed = _videoZoom.IsZoomed;
    }

    private void ShowZoomIndicator(double zoom)
    {
        ZoomIndicatorText = FormattableString.Invariant($"Zoom {Math.Round(zoom * 100):0} %");
        IsZoomIndicatorVisible = true;
        _zoomIndicatorTimer ??= new DispatcherDelayTimer();
        _zoomIndicatorTimer.Start(TimeSpan.FromSeconds(1.2), () => IsZoomIndicatorVisible = false);
    }
}
