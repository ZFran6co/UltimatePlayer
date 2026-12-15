using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltimatePlayer.Core.Photos;
using UltimatePlayer.Core.Playlist;
using UltimatePlayer.Media.Images;
using UltimatePlayer.Windows;

namespace UltimatePlayer.App.ViewModels;

/// <summary>Affichage des photos : ajustement, zoom centré sur le curseur, déplacement, rotation visuelle.</summary>
public sealed partial class PlayerViewModel
{
    private readonly ImageViewport _viewport = new();
    private double _dpiScale = 1;
    private double _viewportWidth = 1;
    private double _viewportHeight = 1;
    private int _photoGeneration;
    private LoadedImage? _photo;
    private string? _photoPath;
    private bool _fullResolutionRequested;

    [ObservableProperty]
    private BitmapSource? _photoSource;

    /// <summary>Taille naturelle de la photo en unités WPF (100 % = un pixel de l'image par pixel de l'écran).</summary>
    [ObservableProperty]
    private double _photoWidth;

    [ObservableProperty]
    private double _photoHeight;

    [ObservableProperty]
    private double _photoLeft;

    [ObservableProperty]
    private double _photoTop;

    [ObservableProperty]
    private double _photoScale = 1;

    [ObservableProperty]
    private double _photoRotation;

    [ObservableProperty]
    private string _zoomText = "100 %";

    [ObservableProperty]
    private bool _isPhotoFit = true;

    [ObservableProperty]
    private bool _canPanPhoto;

    /// <summary>Facteur d'échelle de l'écran (1,5 à 150 %), pour que 100 % corresponde à un pixel physique.</summary>
    public void SetDpiScale(double scale)
    {
        if (scale <= 0 || Math.Abs(scale - _dpiScale) < 0.001)
        {
            return;
        }

        _dpiScale = scale;
        if (_photo is not null)
        {
            var rotation = _viewport.Rotation;
            SetPhotoGeometry(_photo);
            while (_viewport.Rotation != rotation)
            {
                _viewport.Rotate();
            }

            ApplyViewport();
        }
    }

    /// <summary>Taille de la zone d'affichage (zone cliente de la fenêtre).</summary>
    public void SetViewportSize(double width, double height)
    {
        _viewportWidth = Math.Max(1, width);
        _viewportHeight = Math.Max(1, height);
        _viewport.SetViewport(_viewportWidth, _viewportHeight);
        _videoZoom.SetViewport(_viewportWidth, _viewportHeight);
        if (_videoZoom.IsZoomed)
        {
            ApplyCrop(); // Fenêtre redimensionnée ou plein écran : la partie visible suit la nouvelle forme, sans bandes.
        }

        ApplyViewport();
    }

    private async Task ShowPhotoAsync(PlaylistItem item)
    {
        var generation = ++_photoGeneration;
        ClearVideoZoom();
        _engine.Stop();
        IsPlaying = false;
        DisplayKeepAlive.Set(false);
        Mode = DisplayMode.Photo;
        OnPropertyChanged(nameof(IsSpeedBadgeVisible));
        UpdatePins();

        // Journalisé avant le décodage : en cas de plantage, le fichier fautif reste identifiable.
        _logger.Info($"Ouverture : {item.Path}");
        try
        {
            var image = await _images.GetAsync(item.Path);
            if (generation != _photoGeneration || !PathComparison.AreSame(_playlist.Current?.Path, item.Path))
            {
                return;
            }

            _photo = image;
            _photoPath = item.Path;
            _fullResolutionRequested = !image.IsReduced;
            SetPhotoGeometry(image);
            PhotoSource = image.Bitmap;
            ApplyViewport();
            _perf.FirstFrame();
        }
        catch (OperationCanceledException)
        {
            // Remplacée par une autre photo.
        }
        catch (UnsupportedImageException ex)
        {
            if (generation == _photoGeneration)
            {
                _logger.Warn($"Image non affichable ({ex.Message}) : {item.Path}");
                PhotoSource = null;
                ShowError("Image non affichable", ex.Message, retry: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            if (generation == _photoGeneration)
            {
                _logger.Error($"Image illisible : {item.Path}", ex);
                PhotoSource = null;
                ShowError("Image illisible", "Le fichier est peut-être endommagé ou inaccessible.", retry: false);
            }
        }
    }

    private void SetPhotoGeometry(LoadedImage image)
    {
        PhotoWidth = image.NaturalWidth / _dpiScale;
        PhotoHeight = image.NaturalHeight / _dpiScale;
        _viewport.SetViewport(_viewportWidth, _viewportHeight);
        _viewport.SetImage(PhotoWidth, PhotoHeight);
    }

    private void ApplyViewport()
    {
        PhotoScale = _viewport.Scale;
        PhotoRotation = _viewport.Rotation;
        PhotoLeft = (_viewportWidth - PhotoWidth) / 2 + _viewport.OffsetX;
        PhotoTop = (_viewportHeight - PhotoHeight) / 2 + _viewport.OffsetY;
        ZoomText = $"{_viewport.ZoomPercent} %";
        IsPhotoFit = _viewport.IsFit;
        CanPanPhoto = _viewport.CanPan;
        _ = LoadFullResolutionIfNeededAsync();
    }

    /// <summary>
    /// Les grandes photos sont d'abord décodées en taille réduite (affichage immédiat) ; la pleine résolution
    /// est chargée dès que le zoom en a besoin.
    /// </summary>
    private async Task LoadFullResolutionIfNeededAsync()
    {
        var photo = _photo;
        var path = _photoPath;
        if (photo is null || path is null || _fullResolutionRequested || !photo.IsReduced)
        {
            return;
        }

        var neededPixels = photo.NaturalWidth * _viewport.Scale;
        if (neededPixels <= photo.Bitmap.PixelWidth * 1.05)
        {
            return;
        }

        _fullResolutionRequested = true;
        try
        {
            var full = await _images.GetAsync(path, fullResolution: true);
            if (ReferenceEquals(_photo, photo) && PathComparison.AreSame(_photoPath, path))
            {
                _photo = full;
                PhotoSource = full.Bitmap;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or UnsupportedImageException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            _logger.Warn($"Pleine résolution indisponible ({ex.Message}) : {path}");
        }
    }

    /// <summary>Double-clic sur une photo : bascule entre « ajusté » et 100 %, centré sur le curseur.</summary>
    public void PhotoDoubleClick(double x, double y)
    {
        if (!IsPhotoMode || _photo is null)
        {
            return;
        }

        _viewport.ToggleFitActual(x, y);
        ApplyViewport();
    }

    public void PhotoWheel(int delta, double x, double y)
    {
        if (!IsPhotoMode || _photo is null || delta == 0)
        {
            return;
        }

        _viewport.ZoomBy(delta > 0 ? ImageViewport.WheelStep : 1 / ImageViewport.WheelStep, x, y);
        ApplyViewport();
    }

    public void PhotoPan(double dx, double dy)
    {
        if (!IsPhotoMode || _photo is null)
        {
            return;
        }

        _viewport.Pan(dx, dy);
        ApplyViewport();
    }

    [RelayCommand]
    private void ZoomIn() => ZoomStep(+1);

    [RelayCommand]
    private void ZoomOut() => ZoomStep(-1);

    private void ZoomStep(int direction)
    {
        if (!IsPhotoMode || _photo is null)
        {
            return;
        }

        _viewport.ZoomStep(direction);
        ApplyViewport();
    }

    [RelayCommand]
    private void ZoomActualSize()
    {
        if (!IsPhotoMode || _photo is null)
        {
            return;
        }

        _viewport.ActualSize();
        ApplyViewport();
    }

    [RelayCommand]
    private void ZoomFit()
    {
        if (!IsPhotoMode || _photo is null)
        {
            return;
        }

        _viewport.Fit();
        ApplyViewport();
    }

    [RelayCommand]
    private void RotateClockwise() => Rotate(clockwise: true);

    [RelayCommand]
    private void RotateCounterclockwise() => Rotate(clockwise: false);

    private void Rotate(bool clockwise)
    {
        if (!IsPhotoMode || _photo is null)
        {
            return;
        }

        _viewport.Rotate(clockwise);
        ApplyViewport();
    }
}
