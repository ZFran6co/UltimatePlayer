using UltimatePlayer.Core.Input;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.Tests.Core;

public class VideoZoomTests
{
    /// <summary>Vidéo 1920×1080 dans une zone de 1600×900 : l'image entière occupe toute la zone.</summary>
    private static VideoZoom Full()
    {
        var zoom = new VideoZoom();
        zoom.SetViewport(1600, 900);
        zoom.SetVideo(1920, 1080);
        return zoom;
    }

    /// <summary>Point de l'image (en pixels source) affiché à la position (x, y) de la zone.</summary>
    private static (double X, double Y) SourceUnder(VideoZoom zoom, double x, double y)
    {
        var rect = zoom.DisplayRect();
        var u = (x - rect.X) / rect.Width;
        var v = (y - rect.Y) / rect.Height;
        return ((zoom.OffsetX + (u / zoom.Zoom)) * 1920, (zoom.OffsetY + (v / zoom.Zoom)) * 1080);
    }

    [Fact]
    public void Le_point_sous_le_curseur_reste_sous_le_curseur()
    {
        foreach (var (x, y) in new[] { (300.0, 450.0), (1400.0, 800.0), (800.0, 450.0), (650.0, 200.0) })
        {
            var zoom = Full();
            var before = SourceUnder(zoom, x, y);
            foreach (var step in new[] { 1.25, 1.5, 2.0, 3.0 })
            {
                Assert.True(zoom.ZoomAt(x, y, step));
                var after = SourceUnder(zoom, x, y);
                Assert.Equal(before.X, after.X, 6);
                Assert.Equal(before.Y, after.Y, 6);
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
    public void Retour_progressif_a_100_pour_cent_et_image_entiere()
    {
        var zoom = Full();
        zoom.ZoomAt(1500, 850, 2.0);
        Assert.True(zoom.IsZoomed);
        var z = zoom.Zoom;
        while (z > 1.0)
        {
            z = VideoZoom.StepFrom(z, -1);
            zoom.ZoomAt(1500, 850, z);
        }

        Assert.False(zoom.IsZoomed);
        Assert.Equal(0, zoom.OffsetX);
        Assert.Equal(0, zoom.OffsetY);
        Assert.Null(zoom.Crop());
        Assert.Equal("100 %", zoom.Percent);
    }

    [Fact]
    public void Le_deplacement_reste_dans_l_image()
    {
        var zoom = Full();
        zoom.ZoomAt(800, 450, 2.0); // zone visible centrée : 480..1440 × 270..810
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
    public void Les_bandes_noires_sont_prises_en_compte()
    {
        // Vidéo 4:3 (1440×1080) dans une zone 16:9 : image de 1200×900 centrée, bandes de 200 de chaque côté.
        var zoom = new VideoZoom();
        zoom.SetViewport(1600, 900);
        zoom.SetVideo(1440, 1080);
        var rect = zoom.DisplayRect();
        Assert.Equal(new ViewRect(200, 0, 1200, 900), rect);

        // Curseur sur le bord gauche de l'image : la zone visible reste collée à gauche.
        zoom.ZoomAt(200, 450, 2.0);
        Assert.Equal(0, zoom.Crop()!.Value.X);

        // Curseur dans la bande noire de droite : traité comme le bord droit de l'image.
        zoom.Reset();
        zoom.ZoomAt(1590, 450, 2.0);
        var crop = zoom.Crop()!.Value;
        Assert.Equal(1440 - crop.Width, crop.X);
    }

    [Fact]
    public void Pixels_non_carres_les_proportions_affichees_sont_respectees()
    {
        // DVD 720×576 en 16:9 (SAR 64:45) : image affichée de proportions 16:9.
        var zoom = new VideoZoom();
        zoom.SetViewport(1600, 900);
        zoom.SetVideo(720, 576, 64, 45);
        var rect = zoom.DisplayRect();
        Assert.Equal(1600, rect.Width, 3);
        Assert.Equal(900, rect.Height, 3);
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
