using UltimatePlayer.Core.Input;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.Tests.Core;

public class VideoZoomTests
{
    /// <summary>Vidéo 1920×1080 dans une zone de 1600×900 : l'image entière occupe toute la zone.</summary>
    private static VideoZoom Full() => Make(1600, 900, 1920, 1080);

    private static VideoZoom Make(double viewportWidth, double viewportHeight, int videoWidth, int videoHeight, int sarNum = 1, int sarDen = 1)
    {
        var zoom = new VideoZoom();
        zoom.SetViewport(viewportWidth, viewportHeight);
        zoom.SetVideo(videoWidth, videoHeight, sarNum, sarDen);
        return zoom;
    }

    /// <summary>Point de l'image (fractions) affiché à la position (x, y) de la zone.</summary>
    private static (double U, double V) ImagePointUnder(VideoZoom zoom, double x, double y)
    {
        var image = zoom.ImageRect();
        return ((x - image.X) / image.Width, (y - image.Y) / image.Height);
    }

    [Fact]
    public void Le_point_sous_le_curseur_reste_sous_le_curseur()
    {
        foreach (var (x, y) in new[] { (300.0, 450.0), (1400.0, 800.0), (800.0, 450.0), (650.0, 200.0) })
        {
            var zoom = Full();
            var before = ImagePointUnder(zoom, x, y);
            foreach (var step in new[] { 1.25, 1.5, 2.0, 3.0 })
            {
                Assert.True(zoom.ZoomAt(x, y, step));
                var after = ImagePointUnder(zoom, x, y);
                Assert.Equal(before.U, after.U, 6);
                Assert.Equal(before.V, after.V, 6);
            }
        }
    }

    [Fact]
    public void Zoom_sur_un_detail_a_gauche_n_agrandit_pas_le_centre()
    {
        var zoom = Full();
        zoom.ZoomAt(200, 450, 2.0);
        var crop = zoom.Crop()!.Value;
        Assert.Equal(960, crop.Width);
        Assert.Equal(540, crop.Height);
        Assert.Equal(120, crop.X); // zone visible collée à gauche, pas centrée (480)
        Assert.Equal(270, crop.Y);
        Assert.Equal("960x540+120+270", crop.ToGeometry());
    }

    [Fact]
    public void Image_plus_large_que_l_ecran_aucune_bande_noire_des_qu_elle_deborde()
    {
        // Vidéo 16:9 sur un écran 16:10 : à 100 %, bandes en haut et en bas.
        var zoom = Make(1600, 1000, 1920, 1080);
        Assert.Equal(new ViewRect(0, 50, 1600, 900), zoom.DisplayRect());

        // À 125 %, l'image (2000×1125) déborde dans les deux sens : elle remplit tout l'écran.
        zoom.ZoomAt(800, 500, 1.25);
        var image = zoom.ImageRect();
        Assert.True(image.X <= 0 && image.Y <= 0 && image.X + image.Width >= 1600 && image.Y + image.Height >= 1000);
        var crop = zoom.Crop()!.Value;
        Assert.Equal(1600.0 / 1000.0, (double)crop.Width / crop.Height, 2); // mêmes proportions que l'écran : rien à combler

        // Même tout au bord, l'image couvre encore tout l'écran.
        zoom.PanBy(-50_000, -50_000);
        image = zoom.ImageRect();
        Assert.Equal(1600 - image.Width, image.X, 6);
        Assert.Equal(1000 - image.Height, image.Y, 6);
        Assert.Equal(1.0, zoom.Visible().Right, 9);
        Assert.Equal(1.0, zoom.Visible().Bottom, 9);
    }

    [Fact]
    public void Tant_qu_elle_ne_deborde_pas_dans_un_sens_l_image_reste_centree_dans_ce_sens()
    {
        // 16:9 sur 16:10 à 105 % : 1680×945, ne déborde que horizontalement.
        var zoom = Make(1600, 1000, 1920, 1080);
        zoom.ZoomAt(100, 100, 1.05);
        var image = zoom.ImageRect();
        Assert.Equal((1000 - image.Height) / 2, image.Y, 6);
        Assert.False(zoom.PanBy(0, 300)); // rien à parcourir verticalement
        Assert.Equal(0, zoom.Visible().Top, 9);
        Assert.Equal(1, zoom.Visible().Bottom, 9);
    }

    [Fact]
    public void Video_verticale_bandes_laterales_tant_que_l_image_est_moins_large_que_l_ecran()
    {
        // 1080×1920 dans 1600×900 : image de 506×900 au centre.
        var zoom = Make(1600, 900, 1080, 1920);
        zoom.ZoomAt(800, 450, 2.0);
        var region = zoom.Visible();
        Assert.Equal(0, region.Left, 9);
        Assert.Equal(1, region.Right, 9);
        Assert.Equal(0.5, region.Height, 6);
        Assert.False(zoom.PanBy(500, 0));
        Assert.True(zoom.PanBy(0, 10_000));
        Assert.Equal(0, zoom.Visible().Top, 9);
    }

    [Fact]
    public void Impossible_de_descendre_sous_100_pour_cent()
    {
        var zoom = Full();
        Assert.False(zoom.ZoomAt(800, 450, 0.5));
        Assert.Equal(1.0, zoom.Zoom);
        Assert.Null(zoom.Crop());
        Assert.Equal(1.0, VideoZoom.StepFrom(1.0, -1));
        Assert.Equal(1.0, VideoZoom.StepFrom(1.0, -5));
    }

    [Fact]
    public void Les_paliers_vont_de_100_a_800_pour_cent()
    {
        Assert.Equal(1.25, VideoZoom.StepFrom(1.0, 1));
        Assert.Equal(2.0, VideoZoom.StepFrom(1.75, 1));
        Assert.Equal(3.0, VideoZoom.StepFrom(2.0, 2));
        Assert.Equal(1.5, VideoZoom.StepFrom(2.0, -2));
        Assert.Equal(8.0, VideoZoom.StepFrom(6.0, 10));
        Assert.Equal(8.0, VideoZoom.MaxZoom);
        var zoom = Full();
        Assert.True(zoom.ZoomAt(800, 450, 20));
        Assert.Equal(8.0, zoom.Zoom);
    }

    [Fact]
    public void Retour_progressif_a_100_pour_cent_et_cadrage_d_origine()
    {
        var zoom = Make(1600, 1000, 1920, 1080);
        zoom.ZoomAt(1500, 850, 2.0);
        Assert.True(zoom.IsZoomed);
        var z = zoom.Zoom;
        while (z > 1.0)
        {
            z = VideoZoom.StepFrom(z, -1);
            zoom.ZoomAt(1500, 850, z);
        }

        Assert.False(zoom.IsZoomed);
        Assert.Equal(zoom.DisplayRect(), zoom.ImageRect());
        Assert.Null(zoom.Crop());
        Assert.Equal("100 %", zoom.Percent);
    }

    [Fact]
    public void Tous_les_bords_de_l_image_sont_accessibles()
    {
        var zoom = Full();
        zoom.ZoomAt(800, 450, 2.0);
        Assert.True(zoom.PanBy(10_000, 10_000)); // l'image suit la souris vers le bas à droite : on voit le haut gauche
        var crop = zoom.Crop()!.Value;
        Assert.Equal(0, crop.X);
        Assert.Equal(0, crop.Y);
        Assert.False(zoom.PanBy(50, 50)); // déjà en butée

        zoom.PanBy(-10_000, -10_000);
        crop = zoom.Crop()!.Value;
        Assert.Equal(1920 - crop.Width, crop.X);
        Assert.Equal(1080 - crop.Height, crop.Y);
    }

    [Fact]
    public void A_100_pour_cent_rien_ne_se_deplace()
    {
        var zoom = Full();
        Assert.False(zoom.PanBy(100, 100));
        Assert.Null(zoom.Crop());
    }

    [Fact]
    public void Mini_carte_la_zone_visible_suit_le_zoom_et_le_deplacement()
    {
        var zoom = Full();
        zoom.ZoomAt(800, 450, 2.0);
        var region = zoom.Visible();
        Assert.Equal(0.5, region.Width, 9);
        Assert.Equal(0.5, region.Height, 9);
        Assert.Equal(0.25, region.Left, 9);

        zoom.ZoomAt(800, 450, 4.0);
        Assert.Equal(0.25, zoom.Visible().Width, 9); // plus petit à mesure que le zoom grandit

        Assert.True(zoom.CenterOn(0.1, 0.9)); // clic sur la mini-carte, en bas à gauche
        region = zoom.Visible();
        Assert.Equal(0, region.Left, 9); // borné au bord gauche (0,1 − 0,125 < 0)
        Assert.Equal(1, region.Bottom, 9);

        Assert.True(zoom.CenterOn(0.5, 0.5));
        Assert.Equal((0.5, 0.5), zoom.VisibleCenter());
    }

    [Fact]
    public void Passer_en_plein_ecran_garde_le_meme_point_au_centre()
    {
        var zoom = Full();
        zoom.ZoomAt(400, 300, 3.0);
        var center = zoom.VisibleCenter();
        zoom.SetViewport(1920, 1200);
        var after = zoom.VisibleCenter();
        Assert.Equal(center.U, after.U, 6);
        Assert.Equal(center.V, after.V, 6);
        Assert.Equal(3.0, zoom.Zoom);
    }

    [Fact]
    public void Pixels_non_carres_les_proportions_affichees_sont_respectees()
    {
        // DVD 720×576 en 16:9 (SAR 64:45) : image affichée de proportions 16:9.
        var zoom = Make(1600, 900, 720, 576, 64, 45);
        var rect = zoom.DisplayRect();
        Assert.Equal(1600, rect.Width, 3);
        Assert.Equal(900, rect.Height, 3);
        zoom.ZoomAt(800, 450, 2.0);
        var crop = zoom.Crop()!.Value;
        Assert.Equal(360, crop.Width);
        Assert.Equal(288, crop.Height);
    }

    [Theory]
    [InlineData(VideoOrientation.RightTop)]
    [InlineData(VideoOrientation.LeftBottom)]
    public void Video_de_telephone_enregistree_couchee_zoom_dans_l_image_redressee(VideoOrientation orientation)
    {
        // 1920×1080 enregistrée couchée, affichée en 1080×1920 (portrait) dans une zone paysage de 1600×900.
        var zoom = new VideoZoom();
        zoom.SetViewport(1600, 900);
        zoom.SetVideo(1920, 1080, orientation: orientation);
        Assert.Equal(1080.0 / 1920, zoom.DisplayAspect, 6);
        var rect = zoom.DisplayRect();
        Assert.Equal(900, rect.Height, 3);
        Assert.Equal(506.25, rect.Width, 3);

        // 150 % au centre : l'image affichée (759×1350) déborde seulement en hauteur.
        zoom.ZoomAt(800, 450, 1.5);

        // LibVLC recadre l'image redressée (1080×1920) : toute sa largeur, les deux tiers centraux de sa hauteur.
        // Le recadrage (1080×1280) a exactement la forme de la partie visible (759×900) : ni bande étroite, ni déformation.
        var crop = zoom.Crop()!.Value;
        Assert.Equal(new CropRect(0, 320, 1080, 1280), crop);
        Assert.Equal(759.375 / 900, (double)crop.Width / crop.Height, 2);

        // Repère de l'image enregistrée (autre moteur) : les deux tiers centraux de sa largeur, toute sa hauteur.
        zoom.CropInShownImage = false;
        crop = zoom.Crop()!.Value;
        Assert.Equal(new CropRect(320, 0, 1280, 1080), crop);
    }

    [Fact]
    public void Video_tournee_le_haut_de_l_image_affichee_correspond_au_bon_cote_de_l_image_enregistree()
    {
        // RightTop : la première colonne enregistrée est en haut de l'affichage, la première ligne à droite.
        var crop = ZoomTopLeftCorner(VideoOrientation.RightTop); // affichée 900×1600
        Assert.Equal(0, crop.X);                      // haut affiché → gauche enregistrée
        Assert.Equal(900, crop.Y + crop.Height);      // gauche affichée → bas enregistré

        crop = ZoomTopLeftCorner(VideoOrientation.LeftBottom);
        Assert.Equal(1600, crop.X + crop.Width);      // haut affiché → droite enregistrée
        Assert.Equal(0, crop.Y);                      // gauche affichée → haut enregistré

        static CropRect ZoomTopLeftCorner(VideoOrientation orientation)
        {
            var zoom = new VideoZoom { CropInShownImage = false };
            zoom.SetViewport(1000, 1000);
            zoom.SetVideo(1600, 900, orientation: orientation);
            var image = zoom.ImageRect();
            Assert.True(zoom.ZoomAt(image.X, image.Y, 3.0)); // coin haut gauche de l'image affichée
            return zoom.Crop()!.Value;
        }
    }

    [Theory]
    [InlineData(VideoOrientation.TopLeft)]
    [InlineData(VideoOrientation.TopRight)]
    [InlineData(VideoOrientation.BottomRight)]
    [InlineData(VideoOrientation.BottomLeft)]
    [InlineData(VideoOrientation.LeftTop)]
    [InlineData(VideoOrientation.RightTop)]
    [InlineData(VideoOrientation.RightBottom)]
    [InlineData(VideoOrientation.LeftBottom)]
    public void Correspondance_image_affichee_image_enregistree_conforme_aux_noms_EXIF(VideoOrientation orientation)
    {
        // Nom EXIF : position de la première ligne (y = 0) puis de la première colonne (x = 0) dans l'image affichée.
        var name = orientation.ToString();
        var rowSide = name[..(name.IndexOfAny(['L', 'R', 'T', 'B'], 1))];
        var columnSide = name[rowSide.Length..];
        foreach (var (u, v) in new[] { (0.1, 0.2), (0.7, 0.4), (0.5, 0.9) })
        {
            var (x, y) = VideoZoom.StoredPoint(u, v, orientation);
            Assert.Equal(DistanceFrom(rowSide, u, v), y, 9);
            Assert.Equal(DistanceFrom(columnSide, u, v), x, 9);
        }

        static double DistanceFrom(string side, double u, double v) => side switch
        {
            "Top" => v,
            "Bottom" => 1 - v,
            "Left" => u,
            _ => 1 - u,
        };
    }

    [Theory]
    [InlineData(1920, 1080, VideoOrientation.TopLeft)]   // 16:9
    [InlineData(2560, 1080, VideoOrientation.TopLeft)]   // 21:9
    [InlineData(1440, 1080, VideoOrientation.TopLeft)]   // 4:3
    [InlineData(1080, 1920, VideoOrientation.TopLeft)]   // verticale
    [InlineData(1920, 1080, VideoOrientation.RightTop)]  // téléphone, enregistrée couchée
    [InlineData(1280, 720, VideoOrientation.LeftBottom)]
    public void Tous_les_ratios_quatre_coins_jamais_de_bande_parasite_ni_de_deformation(int width, int height, VideoOrientation orientation)
    {
        foreach (var (viewportWidth, viewportHeight) in new[] { (1600.0, 900.0), (1280.0, 1024.0), (1028.0, 681.0) })
        {
            foreach (var level in new[] { 1.25, 1.5, 2.0, 3.0 })
            {
                foreach (var (dx, dy) in new[] { (-1e5, -1e5), (1e5, -1e5), (-1e5, 1e5), (1e5, 1e5), (0.0, 0.0) })
                {
                    var zoom = new VideoZoom();
                    zoom.SetViewport(viewportWidth, viewportHeight);
                    zoom.SetVideo(width, height, orientation: orientation);
                    zoom.ZoomAt(viewportWidth / 2, viewportHeight / 2, level);
                    zoom.PanBy(dx, dy); // jusqu'à un coin (ou nulle part)

                    var image = zoom.ImageRect();
                    var region = zoom.Visible();

                    // Partie de la zone réellement couverte par l'image.
                    var shownWidth = Math.Min(image.X + image.Width, viewportWidth) - Math.Max(image.X, 0);
                    var shownHeight = Math.Min(image.Y + image.Height, viewportHeight) - Math.Max(image.Y, 0);

                    // Dans chaque sens, l'image remplit la zone dès qu'elle est plus grande qu'elle (pas de bande parasite),
                    // sinon elle est entière et centrée (bande normale, due au ratio).
                    Assert.Equal(Math.Min(image.Width, viewportWidth), shownWidth, 6);
                    Assert.Equal(Math.Min(image.Height, viewportHeight), shownHeight, 6);

                    // La partie visible ne sort jamais de l'image et garde la taille attendue (pas de bande étroite).
                    Assert.InRange(region.Left, 0, 1);
                    Assert.InRange(region.Right, 0, 1);
                    Assert.Equal(shownWidth / image.Width, region.Width, 6);
                    Assert.Equal(shownHeight / image.Height, region.Height, 6);

                    // Le recadrage (image redressée, comme LibVLC) a la forme de ce qui est affiché (aucune déformation),
                    // au pixel près, et reste dans l'image ; dans le repère de l'image enregistrée, c'est la même zone tournée.
                    var swap = VideoZoom.SwapsAxes(orientation);
                    var shownPixelsWide = swap ? height : width;
                    var shownPixelsHigh = swap ? width : height;
                    var crop = zoom.Crop()!.Value;
                    var expected = shownWidth / shownHeight;
                    var tolerance = expected * ((2.0 / crop.Width) + (2.0 / crop.Height));
                    Assert.InRange((double)crop.Width / crop.Height, expected - tolerance, expected + tolerance);
                    Assert.InRange(crop.X, 0, shownPixelsWide - crop.Width);
                    Assert.InRange(crop.Y, 0, shownPixelsHigh - crop.Height);

                    zoom.CropInShownImage = false;
                    var stored = zoom.Crop()!.Value;
                    Assert.InRange(stored.Width - (swap ? crop.Height : crop.Width), -1, 1);
                    Assert.InRange(stored.Height - (swap ? crop.Width : crop.Height), -1, 1);
                    Assert.InRange(stored.X, 0, width - stored.Width);
                    Assert.InRange(stored.Y, 0, height - stored.Height);
                }
            }
        }
    }

    [Theory]
    [InlineData(1920, 1080, VideoOrientation.TopLeft)]
    [InlineData(1080, 1920, VideoOrientation.TopLeft)]
    [InlineData(1920, 1080, VideoOrientation.RightTop)]
    public void Vue_pour_mpv_l_image_agrandie_tombe_exactement_a_sa_place(int width, int height, VideoOrientation orientation)
    {
        var zoom = new VideoZoom();
        zoom.SetViewport(1028, 681);
        zoom.SetVideo(width, height, orientation: orientation);
        Assert.Null(zoom.View()); // 100 % : aucun agrandissement, aucun décalage

        zoom.ZoomAt(514, 340.5, 2.0);
        var centered = zoom.View()!.Value;
        Assert.Equal(2.0, centered.Zoom, 9);
        Assert.Equal(0, centered.PanX, 9);
        Assert.Equal(0, centered.PanY, 9);

        foreach (var (dx, dy) in new[] { (-1e5, -1e5), (1e5, 1e5), (120.0, -45.0) })
        {
            zoom.PanBy(dx, dy);
            var view = zoom.View()!.Value;
            var image = zoom.ImageRect();

            // Règle de placement de mpv (video/out/aspect.c) : bord = (zone − image) / 2 + décalage × image.
            Assert.Equal(image.X, ((1028 - image.Width) / 2) + (view.PanX * image.Width), 6);
            Assert.Equal(image.Y, ((681 - image.Height) / 2) + (view.PanY * image.Height), 6);
        }

        zoom.Reset();
        Assert.Null(zoom.View()); // retour à 100 % : toute translation supprimée
    }

    [Fact]
    public void Sans_taille_de_video_connue_le_zoom_est_inactif()
    {
        var zoom = new VideoZoom();
        zoom.SetViewport(1600, 900);
        Assert.False(zoom.ZoomAt(800, 450, 2.0));
        zoom.SetVideo(1920, 1080);
        zoom.ZoomAt(800, 450, 2.0);
        zoom.Clear();
        Assert.False(zoom.HasVideo);
        Assert.False(zoom.IsZoomed);
    }

    [Fact]
    public void La_touche_Z_revient_a_100_pour_cent_en_video_comme_en_photo()
    {
        Assert.Equal(PlayerCommand.ResetZoom, ShortcutResolver.Resolve(ShortcutKey.Z, false, false, false, ShortcutContext.Media, cutMode: false));
        Assert.Equal(PlayerCommand.ResetZoom, ShortcutResolver.Resolve(ShortcutKey.Z, false, false, false, ShortcutContext.Photo, cutMode: false));
        Assert.Equal(PlayerCommand.None, ShortcutResolver.Resolve(ShortcutKey.Z, false, true, false, ShortcutContext.Media, cutMode: false));
    }
}
