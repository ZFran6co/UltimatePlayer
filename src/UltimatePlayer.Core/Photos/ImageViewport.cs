namespace UltimatePlayer.Core.Photos;

/// <summary>
/// Géométrie de l'affichage d'une photo : ajustement à la fenêtre, zoom de 10 % à 800 % centré sur
/// le curseur, déplacement d'une image plus grande que la fenêtre, rotation visuelle par pas de 90°.
/// Les unités sont celles de l'affichage (DIP) ; « 100 % » correspond à la taille naturelle
/// fournie par l'application (un pixel de l'image par pixel de l'écran).
/// Le fichier n'est jamais modifié : tout ceci est purement visuel.
/// </summary>
public sealed class ImageViewport
{
    public const double MinScale = 0.10;
    public const double MaxScale = 8.00;

    /// <summary>Facteur d'un cran de molette.</summary>
    public const double WheelStep = 1.2;

    /// <summary>Facteur des boutons et touches + et −.</summary>
    public const double ButtonStep = 1.25;

    private double _imageWidth;
    private double _imageHeight;
    private double _viewportWidth;
    private double _viewportHeight;

    /// <summary>Échelle courante (1 = 100 %).</summary>
    public double Scale { get; private set; } = 1;

    /// <summary>Décalage du centre de l'image par rapport au centre de la fenêtre.</summary>
    public double OffsetX { get; private set; }

    public double OffsetY { get; private set; }

    /// <summary>Rotation visuelle en degrés : 0, 90, 180 ou 270 (sens horaire).</summary>
    public int Rotation { get; private set; }

    /// <summary>Mode « ajusté à la fenêtre » : l'échelle suit la taille de la fenêtre.</summary>
    public bool IsFit { get; private set; } = true;

    public int ZoomPercent => (int)Math.Round(Scale * 100);

    /// <summary>Largeur affichée, rotation comprise.</summary>
    public double DisplayedWidth => RotatedWidth * Scale;

    public double DisplayedHeight => RotatedHeight * Scale;

    /// <summary>Vrai si l'image dépasse la fenêtre : elle peut alors être déplacée en la faisant glisser.</summary>
    public bool CanPan => DisplayedWidth > _viewportWidth + 0.5 || DisplayedHeight > _viewportHeight + 0.5;

    private bool IsQuarterTurn => Rotation is 90 or 270;

    private double RotatedWidth => IsQuarterTurn ? _imageHeight : _imageWidth;

    private double RotatedHeight => IsQuarterTurn ? _imageWidth : _imageHeight;

    /// <summary>Nouvelle image : ajustée à la fenêtre, sans rotation.</summary>
    public void SetImage(double naturalWidth, double naturalHeight)
    {
        _imageWidth = Math.Max(1, naturalWidth);
        _imageHeight = Math.Max(1, naturalHeight);
        Rotation = 0;
        Fit();
    }

    public void SetViewport(double width, double height)
    {
        _viewportWidth = Math.Max(1, width);
        _viewportHeight = Math.Max(1, height);
        if (IsFit)
        {
            Fit();
        }
        else
        {
            ClampOffset();
        }
    }

    /// <summary>
    /// Ajuste l'image à la fenêtre. Une image plus petite que la fenêtre reste à 100 %
    /// (elle n'est pas agrandie, ce qui la rendrait floue).
    /// </summary>
    public void Fit()
    {
        IsFit = true;
        Scale = Math.Clamp(Math.Min(1.0, FitScale()), MinScale, MaxScale);
        OffsetX = 0;
        OffsetY = 0;
    }

    /// <summary>Taille réelle (100 %), centrée sur le point donné (par défaut le centre).</summary>
    public void ActualSize(double? anchorX = null, double? anchorY = null) =>
        ZoomTo(1.0, anchorX ?? _viewportWidth / 2, anchorY ?? _viewportHeight / 2);

    /// <summary>Double-clic : bascule entre l'ajustement à la fenêtre et 100 %.</summary>
    public void ToggleFitActual(double anchorX, double anchorY)
    {
        if (IsFit && Math.Abs(Scale - 1.0) > 0.001)
        {
            ActualSize(anchorX, anchorY);
        }
        else
        {
            Fit();
        }
    }

    /// <summary>Zoom d'un facteur autour d'un point de la fenêtre (le point sous le curseur reste fixe).</summary>
    public void ZoomBy(double factor, double anchorX, double anchorY)
    {
        if (factor <= 0 || double.IsNaN(factor))
        {
            return;
        }

        ZoomTo(Scale * factor, anchorX, anchorY);
    }

    /// <summary>Zoom avant ou arrière centré sur la fenêtre (boutons + et −).</summary>
    public void ZoomStep(int direction) =>
        ZoomBy(direction > 0 ? ButtonStep : 1 / ButtonStep, _viewportWidth / 2, _viewportHeight / 2);

    public void ZoomTo(double scale, double anchorX, double anchorY)
    {
        var newScale = Math.Clamp(scale, MinScale, MaxScale);
        var centerX = _viewportWidth / 2;
        var centerY = _viewportHeight / 2;

        // Point de l'image (repère centré, avant échelle) situé sous l'ancre.
        var imageX = (anchorX - centerX - OffsetX) / Scale;
        var imageY = (anchorY - centerY - OffsetY) / Scale;

        Scale = newScale;
        IsFit = false;
        OffsetX = anchorX - centerX - imageX * newScale;
        OffsetY = anchorY - centerY - imageY * newScale;
        ClampOffset();
    }

    /// <summary>Déplacement par glissement.</summary>
    public void Pan(double deltaX, double deltaY)
    {
        if (!CanPan)
        {
            return;
        }

        OffsetX += deltaX;
        OffsetY += deltaY;
        ClampOffset();
    }

    /// <summary>Rotation de 90° (sens horaire si <paramref name="clockwise"/>).</summary>
    public void Rotate(bool clockwise = true)
    {
        Rotation = ((Rotation + (clockwise ? 90 : 270)) % 360 + 360) % 360;
        if (IsFit)
        {
            Fit();
        }
        else
        {
            ClampOffset();
        }
    }

    private double FitScale()
    {
        if (_viewportWidth <= 0 || _viewportHeight <= 0)
        {
            return 1;
        }

        return Math.Min(_viewportWidth / RotatedWidth, _viewportHeight / RotatedHeight);
    }

    private void ClampOffset()
    {
        OffsetX = ClampAxis(OffsetX, DisplayedWidth, _viewportWidth);
        OffsetY = ClampAxis(OffsetY, DisplayedHeight, _viewportHeight);
    }

    private static double ClampAxis(double offset, double displayed, double viewport)
    {
        if (displayed <= viewport)
        {
            return 0; // Plus petite que la fenêtre : centrée.
        }

        var limit = (displayed - viewport) / 2;
        return Math.Clamp(offset, -limit, limit);
    }
}
