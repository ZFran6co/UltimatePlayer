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
/// Vue zoomée, sous les deux formes que comprennent les moteurs :
/// <list type="bullet">
/// <item>agrandissement de l'image entière dans la zone d'affichage (mpv) : <see cref="Zoom"/> (1 = 100 %) et décalage
/// <see cref="PanX"/> / <see cref="PanY"/> en fractions de la taille de l'image agrandie, centre de la zone pour origine
/// (convention de video-pan-x/y de mpv : bord gauche = (zone − image) / 2 + PanX × image) ;</item>
/// <item>recadrage (LibVLC) : <see cref="Visible"/>, partie visible en pixels de l'image redressée.</item>
/// </list>
/// </summary>
public readonly record struct ZoomView(double Zoom, double PanX, double PanY, CropRect Visible);

/// <summary>
/// Orientation de l'image enregistrée, avec les noms d'EXIF (repris par LibVLC) : où se trouvent sa première ligne et sa
/// première colonne dans l'image affichée. Les vidéos de téléphone sont souvent enregistrées couchées
/// (<see cref="RightTop"/> ou <see cref="LeftBottom"/>) et affichées tournées.
/// </summary>
public enum VideoOrientation
{
    /// <summary>Normale.</summary>
    TopLeft,

    /// <summary>Miroir horizontal.</summary>
    TopRight,

    /// <summary>Tournée de 180°.</summary>
    BottomRight,

    /// <summary>Miroir vertical.</summary>
    BottomLeft,

    /// <summary>Transposée (lignes et colonnes échangées).</summary>
    LeftTop,

    /// <summary>Enregistrée couchée : affichée tournée d'un quart de tour dans le sens des aiguilles d'une montre.</summary>
    RightTop,

    /// <summary>Transposée puis tournée de 180°.</summary>
    RightBottom,

    /// <summary>Enregistrée couchée : affichée tournée d'un quart de tour dans le sens inverse des aiguilles d'une montre.</summary>
    LeftBottom,
}

/// <summary>Partie visible de l'image, en fractions de sa largeur et de sa hauteur (0 à 1), pour la mini-carte.</summary>
public readonly record struct VisibleRegion(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;

    public double Height => Bottom - Top;
}

/// <summary>
/// Zoom de la vidéo centré sur le curseur (100 % au minimum), comme dans une galerie photo.
/// <para>
/// À 100 %, l'image est ajustée à la zone d'affichage (<see cref="DisplayRect"/>, bandes noires éventuelles comprises).
/// Zoomée, elle est agrandie autour de ce cadrage d'origine et posée dans la zone d'affichage
/// (<see cref="ImageRect"/>). Dans chaque direction où elle déborde, elle remplit toute la zone et son déplacement est
/// borné à ses bords : jamais de bande noire hors de l'image. Dans une direction où elle reste plus petite que la zone,
/// elle est centrée, comme à 100 %.
/// </para>
/// <para>
/// Rendu : la vidéo est dessinée par le moteur dans une fenêtre native ; on lui demande d'afficher seulement la partie
/// visible de l'image (<see cref="Crop"/>). Cette partie a exactement les proportions de la portion de zone qu'elle
/// occupe, si bien que le moteur, qui l'ajuste à sa fenêtre en gardant les proportions, la place au bon endroit
/// sans la déformer.
/// </para>
/// <para>
/// Ancrage : le point de l'image sous le curseur reste sous le curseur quand le zoom change (q = (p − o) / taille,
/// puis o' = p − q × nouvelle taille, avant les bornes).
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
    private VideoOrientation _orientation;
    private double _displayAspect;
    private double _viewportWidth;
    private double _viewportHeight;
    private double _imageX;
    private double _imageY;

    /// <summary>Zoom courant (1 = 100 %).</summary>
    public double Zoom { get; private set; } = 1.0;

    public bool IsZoomed => Zoom > 1.0001;

    /// <summary>Vrai quand la taille de la vidéo est connue (le zoom est alors possible).</summary>
    public bool HasVideo => _videoWidth > 0 && _videoHeight > 0;

    /// <summary>Proportions de l'image affichée (largeur / hauteur, pixels non carrés et orientation compris).</summary>
    public double DisplayAspect => _displayAspect;

    /// <summary>Orientation de l'image enregistrée (l'affichage la redresse).</summary>
    public VideoOrientation Orientation => _orientation;

    /// <summary>
    /// Le moteur attend le recadrage dans l'image redressée (vrai, cas de LibVLC 3, qui tourne l'image avant de la
    /// recadrer) ou dans l'image telle qu'elle est enregistrée (faux).
    /// </summary>
    public bool CropInShownImage { get; set; } = true;

    /// <summary>Vrai quand l'image affichée est la vidéo enregistrée tournée d'un quart de tour (largeur et hauteur échangées).</summary>
    public static bool SwapsAxes(VideoOrientation orientation) =>
        orientation is VideoOrientation.LeftTop or VideoOrientation.RightTop or VideoOrientation.RightBottom or VideoOrientation.LeftBottom;

    /// <summary>Texte de l'indicateur : « 150 % ».</summary>
    public string Percent => FormattableString.Invariant($"{Math.Round(Zoom * 100):0} %");

    /// <summary>
    /// Taille de la vidéo enregistrée en pixels, forme de ses pixels (SAR) et orientation, connues à la première image.
    /// Tous les calculs se font ensuite dans l'image telle qu'elle est affichée (redressée) ; seul le recadrage
    /// (<see cref="Crop"/>) est converti dans le repère qu'attend le moteur (<see cref="CropInShownImage"/>).
    /// </summary>
    public void SetVideo(int width, int height, int sarNum = 1, int sarDen = 1, VideoOrientation orientation = VideoOrientation.TopLeft)
    {
        _videoWidth = Math.Max(0, width);
        _videoHeight = Math.Max(0, height);
        _orientation = orientation;
        var sar = sarNum > 0 && sarDen > 0 ? (double)sarNum / sarDen : 1.0;
        var storedAspect = _videoHeight > 0 ? _videoWidth * sar / _videoHeight : 0;
        _displayAspect = storedAspect > 0 && SwapsAxes(orientation) ? 1 / storedAspect : storedAspect;
        var fit = DisplayRect();
        _imageX = fit.X;
        _imageY = fit.Y;
        Clamp();
    }

    /// <summary>
    /// Taille de la zone d'affichage (unités d'interface). Zoomée, l'image garde au centre de la zone le même point
    /// (passage en plein écran, redimensionnement de la fenêtre).
    /// </summary>
    public void SetViewport(double width, double height)
    {
        var keepCenter = IsZoomed && HasVideo && _viewportWidth > 0 && _viewportHeight > 0;
        var (centerU, centerV) = keepCenter ? ImagePointAt(_viewportWidth / 2, _viewportHeight / 2, clamp: true) : (0.5, 0.5);
        _viewportWidth = Math.Max(0, width);
        _viewportHeight = Math.Max(0, height);
        if (keepCenter)
        {
            CenterOn(centerU, centerV);
        }
        else
        {
            var fit = DisplayRect();
            _imageX = fit.X;
            _imageY = fit.Y;
        }
    }

    /// <summary>Retour à 100 %, cadrage d'origine. Vrai si quelque chose a changé.</summary>
    public bool Reset()
    {
        var fit = DisplayRect();
        var changed = IsZoomed || Math.Abs(_imageX - fit.X) > 1e-9 || Math.Abs(_imageY - fit.Y) > 1e-9;
        Zoom = 1.0;
        _imageX = fit.X;
        _imageY = fit.Y;
        return changed;
    }

    /// <summary>Oublie la vidéo (changement de fichier) et revient à 100 %.</summary>
    public void Clear()
    {
        _videoWidth = 0;
        _videoHeight = 0;
        _orientation = VideoOrientation.TopLeft;
        _displayAspect = 0;
        Reset();
    }

    /// <summary>Où l'image entière est affichée à 100 % (ajustée, centrée, bandes noires comprises).</summary>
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

    /// <summary>Où l'image agrandie est posée dans la zone d'affichage (elle peut en déborder).</summary>
    public ViewRect ImageRect()
    {
        var fit = DisplayRect();
        return new ViewRect(_imageX, _imageY, fit.Width * Zoom, fit.Height * Zoom);
    }

    /// <summary>Partie de l'image visible dans la zone d'affichage (fractions de l'image).</summary>
    public VisibleRegion Visible()
    {
        var image = ImageRect();
        if (image.Width <= 0 || image.Height <= 0)
        {
            return new VisibleRegion(0, 0, 1, 1);
        }

        var left = (Math.Max(image.X, 0) - image.X) / image.Width;
        var right = (Math.Min(image.X + image.Width, _viewportWidth) - image.X) / image.Width;
        var top = (Math.Max(image.Y, 0) - image.Y) / image.Height;
        var bottom = (Math.Min(image.Y + image.Height, _viewportHeight) - image.Y) / image.Height;
        return new VisibleRegion(Math.Clamp(left, 0, 1), Math.Clamp(top, 0, 1), Math.Clamp(right, 0, 1), Math.Clamp(bottom, 0, 1));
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

        var (u, v) = ImagePointAt(x, y, clamp: true);
        var fit = DisplayRect();
        Zoom = newZoom;
        _imageX = x - (u * fit.Width * Zoom);
        _imageY = y - (v * fit.Height * Zoom);
        Clamp();
        return true;
    }

    /// <summary>
    /// Déplacement de l'image zoomée de (dx, dy) unités d'interface, dans le sens du geste (l'image suit la souris),
    /// borné aux bords de l'image. Vrai si la position a changé.
    /// </summary>
    public bool PanBy(double dx, double dy)
    {
        if (!IsZoomed || !HasVideo)
        {
            return false;
        }

        var beforeX = _imageX;
        var beforeY = _imageY;
        _imageX += dx;
        _imageY += dy;
        Clamp();
        return Math.Abs(_imageX - beforeX) > 1e-9 || Math.Abs(_imageY - beforeY) > 1e-9;
    }

    /// <summary>
    /// Mini-carte : amène le point (u, v) de l'image (fractions) au centre de la zone d'affichage, borné aux bords.
    /// Vrai si la position a changé.
    /// </summary>
    public bool CenterOn(double u, double v)
    {
        if (!HasVideo)
        {
            return false;
        }

        var beforeX = _imageX;
        var beforeY = _imageY;
        var image = ImageRect();
        _imageX = (_viewportWidth / 2) - (Math.Clamp(u, 0, 1) * image.Width);
        _imageY = (_viewportHeight / 2) - (Math.Clamp(v, 0, 1) * image.Height);
        Clamp();
        return Math.Abs(_imageX - beforeX) > 1e-9 || Math.Abs(_imageY - beforeY) > 1e-9;
    }

    /// <summary>Centre actuel de la partie visible, en fractions de l'image (point de départ d'une animation).</summary>
    public (double U, double V) VisibleCenter()
    {
        var region = Visible();
        return ((region.Left + region.Right) / 2, (region.Top + region.Bottom) / 2);
    }

    /// <summary>Vue zoomée à transmettre au moteur ; null à 100 % (image entière, cadrage d'origine).</summary>
    public ZoomView? View()
    {
        if (Crop() is not { } visible)
        {
            return null;
        }

        var image = ImageRect();
        var panX = (image.X - ((_viewportWidth - image.Width) / 2)) / image.Width;
        var panY = (image.Y - ((_viewportHeight - image.Height) / 2)) / image.Height;
        return new ZoomView(Zoom, panX, panY, visible);
    }

    /// <summary>
    /// Recadrage à demander au moteur, en pixels ; null à 100 % (image entière, aucun recadrage). Selon
    /// <see cref="CropInShownImage"/>, il est exprimé dans l'image redressée (une vidéo de téléphone 1920×1080 tournée y
    /// mesure 1080×1920) ou ramené dans l'image enregistrée.
    /// </summary>
    public CropRect? Crop()
    {
        if (!IsZoomed || !HasVideo)
        {
            return null;
        }

        var swap = SwapsAxes(_orientation);
        int pixelsWide, pixelsHigh;
        VisibleRegion region;
        if (CropInShownImage)
        {
            region = Visible();
            pixelsWide = swap ? _videoHeight : _videoWidth;
            pixelsHigh = swap ? _videoWidth : _videoHeight;
        }
        else
        {
            region = StoredRegion(Visible(), _orientation);
            pixelsWide = _videoWidth;
            pixelsHigh = _videoHeight;
        }

        var left = (int)Math.Floor((region.Left * pixelsWide) + 1e-6);
        var top = (int)Math.Floor((region.Top * pixelsHigh) + 1e-6);
        var right = (int)Math.Ceiling((region.Right * pixelsWide) - 1e-6);
        var bottom = (int)Math.Ceiling((region.Bottom * pixelsHigh) - 1e-6);
        var width = Math.Clamp(right - left, 2, pixelsWide);
        var height = Math.Clamp(bottom - top, 2, pixelsHigh);
        left = Math.Clamp(left, 0, pixelsWide - width);
        top = Math.Clamp(top, 0, pixelsHigh - height);
        return new CropRect(left, top, width, height);
    }

    /// <summary>
    /// Partie de l'image enregistrée (fractions) qui correspond à une partie de l'image affichée. Correspondance
    /// image enregistrée (x, y) → image affichée (u, v), d'après le nom EXIF de l'orientation (où vont la première ligne
    /// et la première colonne) : par exemple <see cref="VideoOrientation.RightTop"/> : u = 1 − y, v = x.
    /// </summary>
    public static VisibleRegion StoredRegion(VisibleRegion shown, VideoOrientation orientation)
    {
        var (x1, y1) = StoredPoint(shown.Left, shown.Top, orientation);
        var (x2, y2) = StoredPoint(shown.Right, shown.Bottom, orientation);
        return new VisibleRegion(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
    }

    /// <summary>Point de l'image enregistrée (x, y) affiché en (u, v) (fractions).</summary>
    public static (double X, double Y) StoredPoint(double u, double v, VideoOrientation orientation) => orientation switch
    {
        VideoOrientation.TopRight => (1 - u, v),
        VideoOrientation.BottomRight => (1 - u, 1 - v),
        VideoOrientation.BottomLeft => (u, 1 - v),
        VideoOrientation.LeftTop => (v, u),
        VideoOrientation.RightTop => (v, 1 - u),
        VideoOrientation.RightBottom => (1 - v, 1 - u),
        VideoOrientation.LeftBottom => (1 - v, u),
        _ => (u, v),
    };

    /// <summary>Point de l'image (fractions) affiché en (x, y) de la zone d'affichage.</summary>
    private (double U, double V) ImagePointAt(double x, double y, bool clamp)
    {
        var image = ImageRect();
        var u = image.Width > 0 ? (x - image.X) / image.Width : 0.5;
        var v = image.Height > 0 ? (y - image.Y) / image.Height : 0.5;
        return clamp ? (Math.Clamp(u, 0, 1), Math.Clamp(v, 0, 1)) : (u, v);
    }

    /// <summary>
    /// Bornes : dans une direction où l'image déborde, elle couvre toute la zone (aucune bande hors de l'image) ;
    /// sinon elle est centrée.
    /// </summary>
    private void Clamp()
    {
        if (!IsZoomed)
        {
            Zoom = 1.0;
        }

        var image = ImageRect();
        _imageX = image.Width > _viewportWidth
            ? Math.Clamp(_imageX, _viewportWidth - image.Width, 0)
            : (_viewportWidth - image.Width) / 2;
        _imageY = image.Height > _viewportHeight
            ? Math.Clamp(_imageY, _viewportHeight - image.Height, 0)
            : (_viewportHeight - image.Height) / 2;
    }
}
