using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltimatePlayer.App.Infrastructure;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.App.ViewModels;

/// <summary>
/// Zoom de la vidéo à la souris (clic droit maintenu + molette), centré sur le curseur, 100 % au minimum.
/// Le modèle (<see cref="VideoZoom"/>) place l'image agrandie dans la zone d'affichage ; le moteur l'applique à sa sortie
/// vidéo (mpv : agrandissement et déplacement ; LibVLC : recadrage), sans jamais relancer le décodage.
/// </summary>
public partial class PlayerViewModel
{
    /// <summary>Durée du passage animé d'un palier à l'autre.</summary>
    private static readonly TimeSpan ZoomAnimation = TimeSpan.FromMilliseconds(120);

    /// <summary>Durée du déplacement animé après un clic sur la mini-carte.</summary>
    private static readonly TimeSpan MiniMapAnimation = TimeSpan.FromMilliseconds(160);

    /// <summary>Taille maximale de la mini-carte (unités d'interface).</summary>
    private const double MiniMapMaxWidth = 216;
    private const double MiniMapMaxHeight = 136;

    private readonly VideoZoom _videoZoom = new();
    private DispatcherTimer? _zoomAnimationTimer;
    private DispatcherDelayTimer? _zoomIndicatorTimer;
    private double _zoomTarget = 1.0;
    private double _zoomFrom = 1.0;
    private DateTime _zoomStart;
    private double _zoomAnchorX;
    private double _zoomAnchorY;
    private int _wheelRemainder;
    private DispatcherTimer? _miniMapTimer;
    private double _panFromU;
    private double _panFromV;
    private double _panToU;
    private double _panToV;
    private DateTime _panStart;
    private int _thumbnailRequest;

    /// <summary>Vrai quand la vidéo est agrandie (au-dessus de 100 %).</summary>
    [ObservableProperty]
    private bool _isVideoZoomed;

    [ObservableProperty]
    private bool _isZoomIndicatorVisible;

    [ObservableProperty]
    private string _zoomIndicatorText = "Zoom 100 %";

    /// <summary>Miniature de l'image entière, prise au début du zoom (null : fond noir).</summary>
    [ObservableProperty]
    private ImageSource? _miniMapSource;

    [ObservableProperty]
    private double _miniMapWidth = MiniMapMaxWidth;

    [ObservableProperty]
    private double _miniMapHeight = MiniMapMaxWidth * 9 / 16;

    /// <summary>Rectangle de la zone visible sur la mini-carte (unités d'interface de la carte).</summary>
    [ObservableProperty]
    private double _miniMapRectLeft;

    [ObservableProperty]
    private double _miniMapRectTop;

    [ObservableProperty]
    private double _miniMapRectWidth;

    [ObservableProperty]
    private double _miniMapRectHeight;

    [ObservableProperty]
    private string _miniMapZoomText = "100 %";

    /// <summary>Forme (largeur / hauteur) de l'image affichée de la vidéo qui vient de s'ouvrir.</summary>
    public event EventHandler<double>? VideoShapeKnown;

    /// <summary>Le zoom est possible : vidéo affichée (taille connue), sans erreur.</summary>
    public bool CanZoomVideo => IsVideoMode && !HasError && _videoZoom.HasVideo;

    /// <summary>Glissement pendant le maintien gauche : déplacer l'image zoomée, sinon changer de fichier.</summary>
    internal DragMode VideoDragMode => IsVideoZoomed ? DragMode.Pan : DragMode.Swipe;

    private void OnEngineVideoGeometryChanged(object? sender, EventArgs e)
    {
        if (_engine.VideoGeometry is { } geometry)
        {
            _videoZoom.SetVideo(geometry.Width, geometry.Height, geometry.SarNum, geometry.SarDen, geometry.Orientation);
            var aspect = _videoZoom.DisplayAspect > 0 ? _videoZoom.DisplayAspect : 16.0 / 9;
            var width = MiniMapMaxWidth;
            var height = width / aspect;
            if (height > MiniMapMaxHeight)
            {
                height = MiniMapMaxHeight;
                width = height * aspect;
            }

            MiniMapWidth = Math.Round(width);
            MiniMapHeight = Math.Round(height);
            OnPropertyChanged(nameof(CanZoomVideo));
            if (IsVideoMode && _videoZoom.DisplayAspect > 0)
            {
                VideoShapeKnown?.Invoke(this, _videoZoom.DisplayAspect);
            }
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

        if (!_videoZoom.IsZoomed && target > 1.0)
        {
            // Début d'un zoom : miniature de l'image entière pour la mini-carte, demandée avant le premier recadrage.
            _ = LoadMiniMapThumbnailAsync();
        }

        AnimateZoomTo(target, x, y);
    }

    /// <summary>Déplacement de l'image zoomée, en unités d'interface (l'image suit la souris).</summary>
    public void PanVideo(double dx, double dy)
    {
        _miniMapTimer?.Stop();
        if (_videoZoom.PanBy(dx, dy))
        {
            ApplyCrop();
        }
    }

    /// <summary>
    /// Clic ou glissement sur la mini-carte au point (u, v) de l'image (fractions) : cette zone devient visible,
    /// en douceur au clic, immédiatement pendant un glissement. Toujours borné aux bords de l'image.
    /// </summary>
    public void MiniMapNavigate(double u, double v, bool animate)
    {
        if (!IsVideoZoomed)
        {
            return;
        }

        u = Math.Clamp(u, 0, 1);
        v = Math.Clamp(v, 0, 1);
        if (!animate)
        {
            _miniMapTimer?.Stop();
            if (_videoZoom.CenterOn(u, v))
            {
                ApplyCrop();
            }

            return;
        }

        (_panFromU, _panFromV) = _videoZoom.VisibleCenter();
        _panToU = u;
        _panToV = v;
        _panStart = DateTime.UtcNow;
        if (_miniMapTimer is null)
        {
            _miniMapTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            _miniMapTimer.Tick += OnMiniMapAnimationTick;
        }

        _miniMapTimer.Start();
        OnMiniMapAnimationTick(this, EventArgs.Empty);
    }

    /// <summary>Bouton « 100 % » de la mini-carte.</summary>
    [RelayCommand]
    private void ResetZoomFromMiniMap() => ResetVideoZoom();

    private void OnMiniMapAnimationTick(object? sender, EventArgs e)
    {
        var progress = Math.Clamp((DateTime.UtcNow - _panStart).TotalMilliseconds / MiniMapAnimation.TotalMilliseconds, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);
        if (progress >= 1)
        {
            _miniMapTimer?.Stop();
        }

        var u = _panFromU + ((_panToU - _panFromU) * eased);
        var v = _panFromV + ((_panToV - _panFromV) * eased);
        if (_videoZoom.CenterOn(u, v))
        {
            ApplyCrop();
        }
    }

    private async Task LoadMiniMapThumbnailAsync()
    {
        var request = ++_thumbnailRequest;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var path = await _engine.CaptureThumbnailAsync(320).ConfigureAwait(true);
        if (path is null || request != _thumbnailRequest)
        {
            return;
        }

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            bitmap.Freeze();
            MiniMapSource = OrientThumbnail(bitmap);
            _perf.Record($"miniature du zoom {bitmap.PixelWidth}x{bitmap.PixelHeight}", stopwatch.Elapsed);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException)
        {
            _logger.Warn($"Miniature du zoom illisible : {ex.Message}");
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Fichier temporaire : sans conséquence.
            }
        }
    }

    /// <summary>
    /// Miniature d'une vidéo tournée : si elle a la forme de l'image enregistrée (couchée) et non celle de l'image affichée,
    /// elle est redressée comme l'affichage, pour que la mini-carte corresponde à ce qu'on voit.
    /// </summary>
    private BitmapSource OrientThumbnail(BitmapSource bitmap)
    {
        if (!VideoZoom.SwapsAxes(_videoZoom.Orientation) || bitmap.PixelWidth == bitmap.PixelHeight)
        {
            return bitmap;
        }

        var thumbnailLandscape = bitmap.PixelWidth > bitmap.PixelHeight;
        var shownLandscape = _videoZoom.DisplayAspect > 1;
        if (thumbnailLandscape == shownLandscape)
        {
            return bitmap; // Déjà redressée par le moteur.
        }

        // RightTop : quart de tour dans le sens des aiguilles d'une montre ; LeftBottom : dans l'autre sens.
        var angle = _videoZoom.Orientation is VideoOrientation.RightTop or VideoOrientation.LeftTop ? 90 : 270;
        var rotated = new TransformedBitmap(bitmap, new RotateTransform(angle));
        rotated.Freeze();
        return rotated;
    }

    /// <summary>Retour à 100 % (touche Z, Échap). Vrai si la vidéo était zoomée.</summary>
    public bool ResetVideoZoom()
    {
        if (!IsVideoZoomed && Math.Abs(_zoomTarget - 1.0) < 1e-9)
        {
            return false;
        }

        // Retour vers le cadrage d'origine autour du centre de la partie visible.
        _miniMapTimer?.Stop();
        var image = _videoZoom.ImageRect();
        var (u, v) = _videoZoom.VisibleCenter();
        AnimateZoomTo(1.0, image.X + (u * image.Width), image.Y + (v * image.Height));
        return true;
    }

    /// <summary>Nouveau fichier, fichier fermé ou photo : 100 % sans animation (l'ouverture remet l'image entière).</summary>
    private void ClearVideoZoom()
    {
        _zoomAnimationTimer?.Stop();
        _miniMapTimer?.Stop();
        _zoomTarget = 1.0;
        _wheelRemainder = 0;
        _thumbnailRequest++;
        _videoZoom.Clear();
        IsVideoZoomed = false;
        IsZoomIndicatorVisible = false;
        MiniMapSource = null;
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
        _engine.SetZoom(_videoZoom.View());
        IsVideoZoomed = _videoZoom.IsZoomed;
        var region = _videoZoom.Visible();
        MiniMapRectLeft = region.Left * MiniMapWidth;
        MiniMapRectTop = region.Top * MiniMapHeight;
        MiniMapRectWidth = Math.Max(4, region.Width * MiniMapWidth);
        MiniMapRectHeight = Math.Max(4, region.Height * MiniMapHeight);
        MiniMapZoomText = _videoZoom.Percent;
        if (!IsVideoZoomed)
        {
            _thumbnailRequest++;
            MiniMapSource = null; // Prochain zoom : nouvelle miniature, prise à 100 %.
        }
    }

    private void ShowZoomIndicator(double zoom)
    {
        ZoomIndicatorText = FormattableString.Invariant($"Zoom {Math.Round(zoom * 100):0} %");
        IsZoomIndicatorVisible = true;
        _zoomIndicatorTimer ??= new DispatcherDelayTimer();
        _zoomIndicatorTimer.Start(TimeSpan.FromSeconds(1.2), () => IsZoomIndicatorVisible = false);
    }
}
