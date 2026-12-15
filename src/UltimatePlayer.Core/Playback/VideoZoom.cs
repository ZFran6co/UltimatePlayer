namespace UltimatePlayer.Core.Playback;

/// <summary>Zone de l'image source à afficher, en pixels de la vidéo (recadrage demandé au moteur).</summary>
public readonly record struct CropRect(int X, int Y, int Width, int Height)
{
    /// <summary>Forme attendue par LibVLC : « LxH+X+Y ».</summary>
    public string ToGeometry() => FormattableString.Invariant($"{Width}x{Height}+{X}+{Y}");
}

/// <summary>Rectangle en unités d'interface.</summary>
public readonly record struct ViewRect(double X, double Y, double Width, double Height);

/// <summary>
/// Zoom de la vidéo centré sur le curseur (100 % au minimum).
/// <para>
/// La vidéo est dessinée par le moteur dans une fenêtre native : on ne la transforme pas, on demande au moteur
/// d'afficher seulement une partie de l'image source (recadrage), à la même place que l'image entière. La partie
/// visible garde les proportions de la vidéo ; sa taille vaut 1/zoom de l'image, sa position est bornée pour ne
/// jamais montrer de zone vide.
/// </para>
/// <para>
/// Ancrage : le point de l'image qui se trouve sous le curseur reste sous le curseur quand le zoom change.
/// Avec u la position du curseur dans l'image affichée (0 à 1) et o le bord gauche de la zone visible (fraction de
/// l'image), le point visé vaut s = o + u / zoom ; au nouveau zoom z', o' = s − u / z', puis o' est borné.
/// </para>
/// </summary>
public sealed class VideoZoom
{
    /// <summary>Paliers de la molette (1 = 100 %). Le dernier est le zoom maximal, modifiable ici.</summary>
    public static readonly IReadOnlyList<double> Steps = [1.0, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0, 5.0, 6.0, 8.0];

    /// <summary>Zoom maximal (800 %) : au-delà, l'image d'une vidéo 1080p n'apporte plus de détail utile.</summary>
    public static double MaxZoom => Steps[^1];

    private int _videoWidth;
    private int _videoHeight;
    private double _displayAspect;
    private double _viewportWidth;
    private double _viewportHeight;

    /// <summary>Zoom courant (1 = 100 %).</summary>
    public double Zoom { get; private set; } = 1.0;

    /// <summary>Bord gauche de la zone visible, en fraction de la largeur de l'image (0 à 1 − 1/zoom).</summary>
    public double OffsetX { get; private set; }

    /// <summary>Bord haut de la zone visible, en fraction de la hauteur de l'image.</summary>
    public double OffsetY { get; private set; }

    public bool IsZoomed => Zoom > 1.0001;

    /// <summary>Vrai quand la taille de la vidéo est connue (le zoom est alors possible).</summary>
    public bool HasVideo => _videoWidth > 0 && _videoHeight > 0;

    /// <summary>Texte de l'indicateur : « 150 % ».</summary>
    public string Percent => FormattableString.Invariant($"{Math.Round(Zoom * 100):0} %");

    /// <summary>Taille de la vidéo en pixels et forme de ses pixels (SAR), connues à la première image.</summary>
    public void SetVideo(int width, int height, int sarNum = 1, int sarDen = 1)
    {
        _videoWidth = Math.Max(0, width);
        _videoHeight = Math.Max(0, height);
        var sar = sarNum > 0 && sarDen > 0 ? (double)sarNum / sarDen : 1.0;
        _displayAspect = _videoHeight > 0 ? _videoWidth * sar / _videoHeight : 0;
        Clamp();
    }

    /// <summary>Taille de la zone d'affichage (unités d'interface).</summary>
    public void SetViewport(double width, double height)
    {
        _viewportWidth = Math.Max(0, width);
        _viewportHeight = Math.Max(0, height);
    }

    /// <summary>Retour à 100 %, image entière. Vrai si quelque chose a changé.</summary>
    public bool Reset()
    {
        var changed = IsZoomed || OffsetX != 0 || OffsetY != 0;
        Zoom = 1.0;
        OffsetX = 0;
        OffsetY = 0;
        return changed;
    }

    /// <summary>Oublie la vidéo (changement de fichier) et revient à 100 %.</summary>
    public void Clear()
    {
        Reset();
        _videoWidth = 0;
        _videoHeight = 0;
        _displayAspect = 0;
    }

    /// <summary>Où l'image entière est affichée dans la zone d'affichage (ajustée, centrée, bandes noires comprises).</summary>
    public ViewRect DisplayRect()
    {
        if (_displayAspect <= 0 || _viewportWidth <= 0 || _viewportHeight <= 0)
        {
            return new ViewRect(0, 0, _viewportWidth, _viewportHeight);
        }

        var width = _viewportWidth;
        var height = width / _displayAspect;
        if (height > _viewportHeight)
        {
            height = _viewportHeight;
            width = height * _displayAspect;
        }

        return new ViewRect((_viewportWidth - width) / 2, (_viewportHeight - height) / 2, width, height);
    }

    /// <summary>Palier suivant (crans de molette positifs) ou précédent, borné entre 100 % et le maximum.</summary>
    public static double StepFrom(double zoom, int notches)
    {
        if (notches == 0)
        {
            return zoom;
        }

        var index = 0;
        var best = double.MaxValue;
        for (var i = 0; i < Steps.Count; i++)
        {
            var distance = Math.Abs(Steps[i] - zoom);
            if (distance < best)
            {
                best = distance;
                index = i;
            }
        }

        return Steps[Math.Clamp(index + notches, 0, Steps.Count - 1)];
    }

    /// <summary>
    /// Zoom autour du point (x, y) de la zone d'affichage : ce point de l'image reste sous le curseur.
    /// Vrai si le zoom ou la position ont changé (rien en dessous de 100 % ni au-dessus du maximum).
    /// </summary>
    public bool ZoomAt(double x, double y, double newZoom)
    {
        if (!HasVideo)
        {
            return false;
        }

        newZoom = Math.Clamp(newZoom, 1.0, MaxZoom);
        if (Math.Abs(newZoom - Zoom) < 1e-9)
        {
            return false;
        }

        var rect = DisplayRect();
        var u = rect.Width > 0 ? Math.Clamp((x - rect.X) / rect.Width, 0, 1) : 0.5;
        var v = rect.Height > 0 ? Math.Clamp((y - rect.Y) / rect.Height, 0, 1) : 0.5;
        var sourceX = OffsetX + (u / Zoom);
        var sourceY = OffsetY + (v / Zoom);

        Zoom = newZoom;
        OffsetX = sourceX - (u / Zoom);
        OffsetY = sourceY - (v / Zoom);
        Clamp();
        return true;
    }

    /// <summary>
    /// Déplacement de l'image zoomée de (dx, dy) unités d'interface, dans le sens du geste (l'image suit la souris),
    /// borné aux limites de l'image. Vrai si la position a changé.
    /// </summary>
    public bool PanBy(double dx, double dy)
    {
        if (!IsZoomed || !HasVideo)
        {
            return false;
        }

        var rect = DisplayRect();
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return false;
        }

        var beforeX = OffsetX;
        var beforeY = OffsetY;
        OffsetX -= dx / rect.Width / Zoom;
        OffsetY -= dy / rect.Height / Zoom;
        Clamp();
        return Math.Abs(OffsetX - beforeX) > 1e-12 || Math.Abs(OffsetY - beforeY) > 1e-12;
    }

    /// <summary>Recadrage à demander au moteur ; null à 100 % (image entière, aucun recadrage).</summary>
    public CropRect? Crop()
    {
        if (!IsZoomed || !HasVideo)
        {
            return null;
        }

        var width = Math.Clamp((int)Math.Round(_videoWidth / Zoom), 2, _videoWidth);
        var height = Math.Clamp((int)Math.Round(_videoHeight / Zoom), 2, _videoHeight);
        var x = Math.Clamp((int)Math.Round(OffsetX * _videoWidth), 0, _videoWidth - width);
        var y = Math.Clamp((int)Math.Round(OffsetY * _videoHeight), 0, _videoHeight - height);
        return new CropRect(x, y, width, height);
    }

    private void Clamp()
    {
        var span = 1.0 / Zoom;
        OffsetX = Math.Clamp(OffsetX, 0, Math.Max(0, 1 - span));
        OffsetY = Math.Clamp(OffsetY, 0, Math.Max(0, 1 - span));
        if (!IsZoomed)
        {
            OffsetX = 0;
            OffsetY = 0;
        }
    }
}
