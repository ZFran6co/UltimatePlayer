using UltimatePlayer.Core.Input;
using UltimatePlayer.Core.Photos;
using UltimatePlayer.Core.Playback;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

public class ImageViewportTests
{
    private static ImageViewport Create(double imageW, double imageH, double viewW = 1000, double viewH = 800)
    {
        var viewport = new ImageViewport();
        viewport.SetViewport(viewW, viewH);
        viewport.SetImage(imageW, imageH);
        return viewport;
    }

    [Fact]
    public void Une_grande_image_s_ouvre_ajustee_a_la_fenetre()
    {
        var v = Create(4000, 2000);
        Assert.True(v.IsFit);
        Assert.Equal(0.25, v.Scale, 6);
        Assert.False(v.CanPan);
    }

    [Fact]
    public void Une_petite_image_n_est_pas_agrandie()
    {
        var v = Create(400, 300);
        Assert.Equal(1.0, v.Scale);
    }

    [Fact]
    public void Le_zoom_est_borne_entre_10_et_800_pourcents()
    {
        var v = Create(1000, 800);
        for (var i = 0; i < 50; i++)
        {
            v.ZoomStep(+1);
        }

        Assert.Equal(800, v.ZoomPercent);
        for (var i = 0; i < 80; i++)
        {
            v.ZoomStep(-1);
        }

        Assert.Equal(10, v.ZoomPercent);
    }

    [Fact]
    public void Le_zoom_a_la_molette_garde_le_point_sous_le_curseur()
    {
        var v = Create(2000, 1600); // échelle d'ajustement 0,5
        var anchorX = 800.0;
        var anchorY = 200.0;
        // Coordonnée image sous le curseur avant zoom.
        var beforeX = (anchorX - 500 - v.OffsetX) / v.Scale;
        var beforeY = (anchorY - 400 - v.OffsetY) / v.Scale;

        v.ZoomBy(ImageViewport.WheelStep * ImageViewport.WheelStep, anchorX, anchorY);

        var afterX = (anchorX - 500 - v.OffsetX) / v.Scale;
        var afterY = (anchorY - 400 - v.OffsetY) / v.Scale;
        Assert.Equal(beforeX, afterX, 6);
        Assert.Equal(beforeY, afterY, 6);
        Assert.False(v.IsFit);
    }

    [Fact]
    public void Une_image_plus_grande_que_la_fenetre_se_deplace_sans_sortir_du_cadre()
    {
        var v = Create(2000, 1600);
        v.ActualSize();
        Assert.True(v.CanPan);
        v.Pan(10_000, -10_000);
        Assert.Equal(500, v.OffsetX, 6);   // (2000 − 1000) / 2
        Assert.Equal(-400, v.OffsetY, 6);  // (1600 − 800) / 2
    }

    [Fact]
    public void Une_image_plus_petite_que_la_fenetre_reste_centree()
    {
        var v = Create(400, 300);
        v.Pan(100, 100);
        Assert.Equal(0, v.OffsetX);
        Assert.Equal(0, v.OffsetY);
    }

    [Fact]
    public void Le_double_clic_bascule_entre_ajustement_et_100_pourcents()
    {
        var v = Create(4000, 2000);
        v.ToggleFitActual(500, 400);
        Assert.Equal(100, v.ZoomPercent);
        Assert.False(v.IsFit);
        v.ToggleFitActual(500, 400);
        Assert.True(v.IsFit);
        Assert.Equal(25, v.ZoomPercent);
    }

    [Fact]
    public void La_rotation_tourne_par_quart_et_reajuste()
    {
        var v = Create(4000, 2000);
        v.Rotate();
        Assert.Equal(90, v.Rotation);
        Assert.Equal(0.2, v.Scale, 6); // image debout 2000 × 4000 : 800 / 4000
        v.Rotate(clockwise: false);
        v.Rotate(clockwise: false);
        Assert.Equal(270, v.Rotation);
        v.Rotate();
        v.Rotate();
        Assert.Equal(90, v.Rotation);
    }

    [Fact]
    public void Une_nouvelle_image_repart_ajustee_et_sans_rotation()
    {
        var v = Create(4000, 2000);
        v.Rotate();
        v.ZoomStep(+1);
        v.SetImage(1000, 1000);
        Assert.True(v.IsFit);
        Assert.Equal(0, v.Rotation);
        Assert.Equal(0.8, v.Scale, 6);
    }

    [Fact]
    public void Le_redimensionnement_de_la_fenetre_suit_l_ajustement()
    {
        var v = Create(4000, 2000);
        v.SetViewport(2000, 2000);
        Assert.Equal(0.5, v.Scale, 6);
    }
}

public class ShortcutTests
{
    [Theory]
    [InlineData(ShortcutKey.Space, false, PlayerCommand.TogglePlayPause)]
    [InlineData(ShortcutKey.Right, false, PlayerCommand.NextFile)]
    [InlineData(ShortcutKey.Left, false, PlayerCommand.PreviousFile)]
    [InlineData(ShortcutKey.Right, true, PlayerCommand.SeekForward)]
    [InlineData(ShortcutKey.Left, true, PlayerCommand.SeekBackward)]
    [InlineData(ShortcutKey.Up, false, PlayerCommand.VolumeUp)]
    [InlineData(ShortcutKey.Down, false, PlayerCommand.VolumeDown)]
    [InlineData(ShortcutKey.F, false, PlayerCommand.ToggleFullscreen)]
    [InlineData(ShortcutKey.Escape, false, PlayerCommand.Escape)]
    [InlineData(ShortcutKey.M, false, PlayerCommand.ToggleMute)]
    [InlineData(ShortcutKey.Digit0, false, PlayerCommand.SpeedNormal)]
    [InlineData(ShortcutKey.Digit1, false, PlayerCommand.SpeedOneAndHalf)]
    [InlineData(ShortcutKey.Digit2, true, PlayerCommand.Speed2)]
    [InlineData(ShortcutKey.Digit3, false, PlayerCommand.Speed3)]
    [InlineData(ShortcutKey.R, false, PlayerCommand.ToggleLoopClip)]
    [InlineData(ShortcutKey.I, false, PlayerCommand.None)]
    public void Raccourcis_en_lecture(ShortcutKey key, bool shift, PlayerCommand expected)
    {
        Assert.Equal(expected, ShortcutResolver.Resolve(key, shift, false, false, ShortcutContext.Media, cutMode: false));
    }

    [Fact]
    public void I_et_O_reglent_debut_et_fin_en_mode_cut()
    {
        Assert.Equal(PlayerCommand.CutSetStart, ShortcutResolver.Resolve(ShortcutKey.I, false, false, false, ShortcutContext.Media, cutMode: true));
        Assert.Equal(PlayerCommand.CutSetEnd, ShortcutResolver.Resolve(ShortcutKey.O, false, false, false, ShortcutContext.Media, cutMode: true));
    }

    [Fact]
    public void En_mode_photo_R_fait_pivoter_et_plus_moins_zooment()
    {
        Assert.Equal(PlayerCommand.RotateClockwise, ShortcutResolver.Resolve(ShortcutKey.R, false, false, false, ShortcutContext.Photo, false));
        Assert.Equal(PlayerCommand.ZoomIn, ShortcutResolver.Resolve(ShortcutKey.NumPadPlus, false, false, false, ShortcutContext.Photo, false));
        Assert.Equal(PlayerCommand.ZoomOut, ShortcutResolver.ResolveText("-", ShortcutContext.Photo));
        Assert.Equal(PlayerCommand.ZoomIn, ShortcutResolver.ResolveText("+", ShortcutContext.Photo));
        Assert.Equal(PlayerCommand.NextFile, ShortcutResolver.Resolve(ShortcutKey.Right, false, false, false, ShortcutContext.Photo, false));
        Assert.Equal(PlayerCommand.None, ShortcutResolver.ResolveText("+", ShortcutContext.Media));
    }

    [Fact]
    public void Ctrl_et_Alt_sont_laisses_au_systeme_sauf_Alt_fleches_pour_l_image_par_image()
    {
        Assert.Equal(PlayerCommand.None, ShortcutResolver.Resolve(ShortcutKey.F, false, true, false, ShortcutContext.Media, false));
        Assert.Equal(PlayerCommand.None, ShortcutResolver.Resolve(ShortcutKey.F, false, false, true, ShortcutContext.Media, false));
        Assert.Equal(PlayerCommand.None, ShortcutResolver.Resolve(ShortcutKey.Space, false, false, true, ShortcutContext.Media, false));

        // Image par image : Alt+→ / Alt+← (vidéo), y compris pendant le Cut.
        Assert.Equal(PlayerCommand.FrameForward, ShortcutResolver.Resolve(ShortcutKey.Right, false, false, true, ShortcutContext.Media, false));
        Assert.Equal(PlayerCommand.FrameBackward, ShortcutResolver.Resolve(ShortcutKey.Left, false, false, true, ShortcutContext.Media, false));
        Assert.Equal(PlayerCommand.FrameForward, ShortcutResolver.Resolve(ShortcutKey.Right, false, false, true, ShortcutContext.Media, cutMode: true));

        // Pas sur une photo, ni avec Ctrl ou Maj en plus ; les flèches seules gardent leur rôle.
        Assert.Equal(PlayerCommand.None, ShortcutResolver.Resolve(ShortcutKey.Right, false, false, true, ShortcutContext.Photo, false));
        Assert.Equal(PlayerCommand.None, ShortcutResolver.Resolve(ShortcutKey.Right, false, true, true, ShortcutContext.Media, false));
        Assert.Equal(PlayerCommand.None, ShortcutResolver.Resolve(ShortcutKey.Right, true, false, true, ShortcutContext.Media, false));
        Assert.Equal(PlayerCommand.NextFile, ShortcutResolver.Resolve(ShortcutKey.Right, false, false, false, ShortcutContext.Media, false));
        Assert.Equal(PlayerCommand.SeekForward, ShortcutResolver.Resolve(ShortcutKey.Right, true, false, false, ShortcutContext.Media, false));
    }

    [Fact]
    public void Aucune_touche_ne_supprime_de_fichier()
    {
        Assert.DoesNotContain(Enum.GetNames<PlayerCommand>(), n => n.Contains("Delete", StringComparison.OrdinalIgnoreCase));
    }
}

public class ControlsAutoHideTests
{
    [Fact]
    public void Les_controles_se_masquent_apres_le_delai_et_reviennent_au_mouvement()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer, TimeSpan.FromSeconds(3));
        hide.Activity();
        timer.AdvanceMs(2900);
        Assert.True(hide.IsVisible);
        timer.AdvanceMs(200);
        Assert.False(hide.IsVisible);
        hide.Activity();
        Assert.True(hide.IsVisible);
    }

    [Fact]
    public void Le_survol_un_menu_ou_la_pause_retiennent_les_controles()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer, TimeSpan.FromSeconds(2));
        foreach (var pin in new[] { ControlsPin.Hover, ControlsPin.Menu, ControlsPin.Paused })
        {
            hide.Activity();
            hide.SetPin(pin, true);
            timer.AdvanceMs(10_000);
            Assert.True(hide.IsVisible);
            hide.SetPin(pin, false);
            timer.AdvanceMs(2100);
            Assert.False(hide.IsVisible);
        }
    }

    [Fact]
    public void HideNow_ne_masque_pas_des_controles_retenus()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer);
        hide.SetPin(ControlsPin.Paused, true);
        hide.HideNow();
        Assert.True(hide.IsVisible);
        hide.SetPin(ControlsPin.Paused, false);
        hide.HideNow();
        Assert.False(hide.IsVisible);
    }
}

public class HudVisibilityTests
{
    [Fact]
    public void Le_clic_droit_masque_tout_meme_en_pause_et_un_mouvement_le_fait_revenir()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer, TimeSpan.FromSeconds(3));
        hide.SetPin(ControlsPin.Paused, true);
        hide.SetPin(ControlsPin.Menu, true);
        Assert.True(hide.IsVisible);

        hide.HideByUser(500, 300);
        Assert.False(hide.IsVisible);
        Assert.True(hide.IsHiddenByUser);

        // Une raison de garder les contrôles qui change ne les fait pas revenir.
        hide.SetPin(ControlsPin.Panel, true);
        timer.AdvanceMs(10_000);
        Assert.False(hide.IsVisible);

        hide.PointerMoved(520, 300);
        Assert.True(hide.IsVisible);
        Assert.False(hide.IsHiddenByUser);
    }

    [Fact]
    public void Apres_un_clic_droit_un_tremblement_de_souris_ne_suffit_pas()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer);
        hide.HideByUser(100, 100);
        hide.PointerMoved(103, 104); // 5 unités : en dessous du seuil de 8.
        hide.PointerMoved(96, 98);
        Assert.False(hide.IsVisible);
        hide.PointerMoved(100, 109);
        Assert.True(hide.IsVisible);
    }

    [Fact]
    public void Une_souris_presque_immobile_ne_fait_pas_clignoter_les_controles()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer, TimeSpan.FromSeconds(2));
        var changes = 0;
        hide.VisibilityChanged += (_, _) => changes++;
        hide.PointerMoved(400, 400);
        timer.AdvanceMs(2100);
        Assert.False(hide.IsVisible);
        Assert.Equal(1, changes);

        for (var i = 0; i < 50; i++)
        {
            hide.PointerMoved(400 + (i % 2), 400 + ((i + 1) % 2)); // ±1 unité
            timer.AdvanceMs(100);
        }

        Assert.False(hide.IsVisible);
        Assert.Equal(1, changes);
        hide.PointerMoved(404, 400);
        Assert.True(hide.IsVisible);
    }

    [Fact]
    public void Controles_visibles_tout_mouvement_repousse_le_masquage()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer, TimeSpan.FromSeconds(2));
        hide.PointerMoved(10, 10);
        timer.AdvanceMs(1900);
        hide.PointerMoved(10.5, 10);
        timer.AdvanceMs(1900);
        Assert.True(hide.IsVisible);
        timer.AdvanceMs(200);
        Assert.False(hide.IsVisible);
    }

    [Fact]
    public void Le_clavier_fait_revenir_les_controles_masques_par_le_clic_droit()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer, TimeSpan.FromSeconds(2));
        hide.HideByUser(0, 0);
        hide.Activity();
        Assert.True(hide.IsVisible);
        Assert.False(hide.IsHiddenByUser);
        timer.AdvanceMs(2100);
        Assert.False(hide.IsVisible); // puis le délai normal reprend
    }

    [Fact]
    public void Le_clic_droit_signale_le_changement_meme_si_les_controles_etaient_deja_masques()
    {
        var timer = new FakeDelayTimer();
        var hide = new ControlsAutoHide(timer, TimeSpan.FromSeconds(2));
        hide.Activity();
        timer.AdvanceMs(2100);
        var changes = 0;
        hide.VisibilityChanged += (_, _) => changes++;
        hide.HideByUser(0, 0);
        Assert.Equal(1, changes);
        Assert.True(hide.IsHiddenByUser);
    }
}

public class PlaybackEndTests
{
    [Fact]
    public void Une_lecture_arretee_avant_la_fin_est_signalee()
    {
        Assert.True(PlaybackEnd.IsPremature(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)));
        Assert.False(PlaybackEnd.IsPremature(TimeSpan.FromSeconds(59.2), TimeSpan.FromSeconds(60)));
        Assert.False(PlaybackEnd.IsPremature(TimeSpan.FromSeconds(10), TimeSpan.Zero));
    }

    [Fact]
    public void Les_sauts_de_10_secondes_sont_bornes()
    {
        Assert.Equal(TimeSpan.Zero, PlaybackEnd.ClampSeek(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(-10), TimeSpan.FromSeconds(60)));
        Assert.Equal(TimeSpan.FromSeconds(60), PlaybackEnd.ClampSeek(TimeSpan.FromSeconds(55), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(60)));
        Assert.Equal(TimeSpan.FromSeconds(30), PlaybackEnd.ClampSeek(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(60)));
    }
}
