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
