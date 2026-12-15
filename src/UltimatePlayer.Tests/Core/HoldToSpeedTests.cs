using UltimatePlayer.Core.Playback;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

public class HoldToSpeedTests
{
    private sealed class FakePlayer : IPlaybackSpeedTarget
    {
        public bool IsPlaying { get; set; } = true;

        public double Speed { get; set; } = 1.0;

        public List<double> History { get; } = [];

        double IPlaybackSpeedTarget.Speed
        {
            get => Speed;
            set
            {
                Speed = value;
                History.Add(value);
            }
        }
    }

    private sealed class Rig
    {
        public FakePlayer Player { get; } = new();

        public FakeDelayTimer Timer { get; } = new();

        public HoldToSpeedController Controller { get; }

        public int ShortClicks { get; private set; }

        public int DoubleClicks { get; private set; }

        public int Boosts { get; private set; }

        public int BoostEnds { get; private set; }

        public Rig(double speed = 1.0, bool playing = true)
        {
            Player.Speed = speed;
            Player.IsPlaying = playing;
            Controller = new HoldToSpeedController(Player, Timer);
            Controller.ShortClick += (_, _) => ShortClicks++;
            Controller.DoubleClick += (_, _) => DoubleClicks++;
            Controller.BoostStarted += (_, _) => Boosts++;
            Controller.BoostEnded += (_, _) => BoostEnds++;
        }

        public List<SwipeDirection> Swipes { get; } = [];

        public void Hold(int ms)
        {
            Controller.Press();
            Timer.AdvanceMs(ms);
        }

        public void Subscribe() => Controller.Swiped += (_, direction) => Swipes.Add(direction);
    }

    [Fact]
    public void Le_delai_de_declenchement_est_de_250_ms()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(250), HoldToSpeedController.DefaultHoldDelay);
    }

    [Fact]
    public void Un_appui_court_ne_declenche_pas_le_2x_et_donne_un_clic()
    {
        var rig = new Rig();
        rig.Hold(200);
        rig.Controller.Release();

        Assert.Equal(1.0, rig.Player.Speed);
        Assert.Empty(rig.Player.History);
        Assert.Equal(1, rig.ShortClicks);
        Assert.Equal(0, rig.Boosts);
        Assert.Equal(HoldState.Idle, rig.Controller.State);
    }

    [Fact]
    public void Un_appui_long_passe_en_2x_et_le_relachement_rend_1x()
    {
        var rig = new Rig();
        rig.Hold(250);
        Assert.Equal(2.0, rig.Player.Speed);
        Assert.True(rig.Controller.IsBoosting);
        Assert.Equal(1, rig.Boosts);

        rig.Controller.Release();
        Assert.Equal(1.0, rig.Player.Speed);
        Assert.Equal(0, rig.ShortClicks);
        Assert.Equal(1, rig.BoostEnds);
        Assert.Equal([2.0, 1.0], rig.Player.History);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.5)]
    [InlineData(0.25)]
    [InlineData(1.75)]
    public void Le_relachement_rend_exactement_la_vitesse_d_avant(double before)
    {
        var rig = new Rig(before);
        rig.Hold(300);
        Assert.Equal(2.0, rig.Player.Speed);
        rig.Controller.Release();
        Assert.Equal(before, rig.Player.Speed);
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(3.0)]
    [InlineData(4.0)]
    public void Une_vitesse_deja_egale_ou_superieure_a_2x_reste_inchangee(double before)
    {
        var rig = new Rig(before);
        rig.Hold(1000);
        Assert.Equal(before, rig.Player.Speed);
        Assert.False(rig.Controller.IsBoosting);
        rig.Controller.Release();
        Assert.Equal(before, rig.Player.Speed);
        Assert.Empty(rig.Player.History);
        Assert.Equal(0, rig.ShortClicks);
    }

    [Fact]
    public void En_pause_le_maintien_ne_change_rien()
    {
        var rig = new Rig(playing: false);
        rig.Hold(1000);
        Assert.Equal(1.0, rig.Player.Speed);
        rig.Controller.Release();
        Assert.Empty(rig.Player.History);
        Assert.Equal(0, rig.ShortClicks);
        Assert.Equal(0, rig.Boosts);
    }

    [Fact]
    public void La_perte_de_capture_ou_de_focus_restaure_la_vitesse()
    {
        var rig = new Rig(0.5);
        rig.Hold(400);
        Assert.Equal(2.0, rig.Player.Speed);

        rig.Controller.Cancel();
        Assert.Equal(0.5, rig.Player.Speed);
        Assert.Equal(HoldState.Idle, rig.Controller.State);
        Assert.Equal(1, rig.BoostEnds);

        // Le relâchement qui arrive après ne fait plus rien.
        rig.Controller.Release();
        Assert.Equal(0.5, rig.Player.Speed);
        Assert.Equal(0, rig.ShortClicks);
    }

    [Fact]
    public void Une_annulation_pendant_l_appui_ne_produit_ni_clic_ni_2x()
    {
        var rig = new Rig();
        rig.Hold(100);
        rig.Controller.Cancel();
        rig.Timer.AdvanceMs(500);
        rig.Controller.Release();
        Assert.Equal(0, rig.ShortClicks);
        Assert.Equal(0, rig.Boosts);
        Assert.Equal(1.0, rig.Player.Speed);
    }

    [Fact]
    public void Changer_de_fichier_pendant_le_maintien_restaure_la_vitesse_d_origine_au_relachement()
    {
        var rig = new Rig(1.25);
        rig.Hold(300);
        // Le nouveau fichier s'ouvre avec la vitesse effective (2x) ; le contrôleur garde 1,25x en mémoire.
        rig.Player.Speed = 2.0;
        rig.Controller.Release();
        Assert.Equal(1.25, rig.Player.Speed);
    }

    [Fact]
    public void Une_vitesse_choisie_pendant_le_maintien_s_applique_au_relachement()
    {
        var rig = new Rig(1.0);
        rig.Hold(300);
        Assert.True(rig.Controller.TryDeferSpeedChange(1.5));
        Assert.Equal(2.0, rig.Player.Speed);
        rig.Controller.Release();
        Assert.Equal(1.5, rig.Player.Speed);

        Assert.False(rig.Controller.TryDeferSpeedChange(0.5));
    }

    [Fact]
    public void Un_double_clic_bascule_le_plein_ecran_et_ses_deux_clics_s_annulent()
    {
        var rig = new Rig();
        rig.Controller.Press(clickCount: 1);
        rig.Timer.AdvanceMs(80);
        rig.Controller.Release();
        rig.Controller.Press(clickCount: 2);
        // Le plein écran bascule : l'application annule tout maintien en cours.
        rig.Controller.Cancel();
        rig.Timer.AdvanceMs(500);
        rig.Controller.Release();

        Assert.Equal(2, rig.ShortClicks); // pause puis lecture : effet nul
        Assert.Equal(1, rig.DoubleClicks);
        Assert.Equal(0, rig.Boosts);
        Assert.Equal(1.0, rig.Player.Speed);
    }

    [Fact]
    public void Le_second_clic_d_un_double_clic_ne_declenche_jamais_le_2x()
    {
        var rig = new Rig();
        rig.Controller.Press(clickCount: 2);
        rig.Timer.AdvanceMs(2000);
        Assert.False(rig.Controller.IsBoosting);
        rig.Controller.Release();
        Assert.Equal(1.0, rig.Player.Speed);
    }

    [Fact]
    public void Un_nouvel_appui_sans_relachement_recu_repart_d_un_etat_propre()
    {
        var rig = new Rig(0.75);
        rig.Hold(300);
        rig.Controller.Press();
        Assert.Equal(0.75, rig.Player.Speed);
        rig.Timer.AdvanceMs(300);
        Assert.Equal(2.0, rig.Player.Speed);
        rig.Controller.Release();
        Assert.Equal(0.75, rig.Player.Speed);
    }

    [Fact]
    public void Plusieurs_maintiens_successifs_ne_derivent_pas()
    {
        var rig = new Rig(0.5);
        for (var i = 0; i < 20; i++)
        {
            rig.Hold(260);
            rig.Controller.Release();
        }

        Assert.Equal(0.5, rig.Player.Speed);
        Assert.Equal(20, rig.Boosts);
        Assert.Equal(20, rig.BoostEnds);
    }

    // ----- Glissement horizontal -----

    private static Rig SwipeRig(double speed = 1.0, bool playing = true)
    {
        var rig = new Rig(speed, playing);
        rig.Subscribe();
        return rig;
    }

    [Fact]
    public void Glisser_vers_la_droite_demande_le_fichier_suivant_une_seule_fois()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300);
        rig.Timer.AdvanceMs(60);
        rig.Controller.Move(540, 305);
        rig.Controller.Move(600, 310);
        rig.Controller.Move(700, 312);
        rig.Controller.Move(900, 320);
        rig.Controller.Release();

        Assert.Equal([SwipeDirection.Next], rig.Swipes);
        Assert.Equal(0, rig.ShortClicks); // pas de pause
        Assert.Equal(0, rig.Boosts);
        Assert.Empty(rig.Player.History);
        Assert.Equal(HoldState.Idle, rig.Controller.State);
    }

    [Fact]
    public void Glisser_vers_la_gauche_demande_le_fichier_precedent()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300);
        rig.Controller.Move(380, 290);
        rig.Controller.Release();
        Assert.Equal([SwipeDirection.Previous], rig.Swipes);
    }

    [Fact]
    public void Un_simple_clic_ou_un_tremblement_ne_change_pas_de_fichier()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300);
        rig.Controller.Move(506, 304); // moins de 10 unités
        rig.Timer.AdvanceMs(100);
        rig.Controller.Release();
        Assert.Empty(rig.Swipes);
        Assert.Equal(1, rig.ShortClicks);
    }

    [Fact]
    public void Un_maintien_sans_deplacement_significatif_active_toujours_le_2x()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300);
        rig.Controller.Move(504, 297);
        rig.Timer.AdvanceMs(250);
        Assert.Equal(HoldState.Holding, rig.Controller.State);
        Assert.Equal(2.0, rig.Player.Speed);

        // Le 2x est enclenché : un déplacement ensuite ne change pas de fichier.
        rig.Controller.Move(900, 300);
        Assert.Empty(rig.Swipes);
        rig.Controller.Release();
        Assert.Equal(1.0, rig.Player.Speed);
    }

    [Fact]
    public void Un_deplacement_avant_le_delai_empeche_le_2x()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300);
        rig.Controller.Move(530, 300); // 30 unités : geste, mais pas encore 80
        rig.Timer.AdvanceMs(1000);
        Assert.Equal(HoldState.Dragging, rig.Controller.State);
        Assert.Equal(0, rig.Boosts);
        rig.Controller.Release();
        Assert.Equal(0, rig.ShortClicks);
        Assert.Empty(rig.Swipes);
    }

    [Fact]
    public void Un_glissement_surtout_vertical_ne_change_pas_de_fichier()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300);
        rig.Controller.Move(590, 400); // 90 horizontal, 100 vertical
        rig.Controller.Release();
        Assert.Empty(rig.Swipes);
        Assert.Equal(0, rig.ShortClicks);
    }

    [Fact]
    public void Le_second_clic_d_un_double_clic_ne_glisse_pas()
    {
        var rig = SwipeRig();
        rig.Controller.Press(2, 500, 300);
        rig.Controller.Move(900, 300);
        rig.Controller.Release();
        Assert.Empty(rig.Swipes);
        Assert.Equal(1, rig.DoubleClicks);
    }

    [Fact]
    public void Sans_glissement_autorise_les_deplacements_sont_ignores()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300, DragMode.None);
        rig.Controller.Move(900, 300);
        rig.Timer.AdvanceMs(250);
        Assert.Empty(rig.Swipes);
        Assert.Equal(HoldState.Holding, rig.Controller.State);
    }

    [Fact]
    public void L_annulation_pendant_un_geste_revient_au_repos_sans_clic()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300);
        rig.Controller.Move(540, 300);
        rig.Controller.Cancel();
        Assert.Equal(HoldState.Idle, rig.Controller.State);
        Assert.Equal(0, rig.ShortClicks);
        Assert.Empty(rig.Player.History);
    }

    // ----- Déplacement de l'image zoomée -----

    [Fact]
    public void Video_zoomee_glisser_deplace_l_image_sans_changer_de_fichier()
    {
        var rig = SwipeRig();
        var deltas = new List<DragDelta>();
        rig.Controller.Panned += (_, d) => deltas.Add(d);
        rig.Controller.Press(1, 500, 300, DragMode.Pan);
        rig.Controller.Move(505, 302); // tremblement : rien
        rig.Controller.Move(520, 300); // seuil franchi : l'image rattrape les 20 unités
        rig.Controller.Move(700, 310);
        rig.Timer.AdvanceMs(1000);
        rig.Controller.Release();

        Assert.Equal([new DragDelta(20, 0), new DragDelta(180, 10)], deltas);
        Assert.Empty(rig.Swipes);
        Assert.Equal(0, rig.ShortClicks);
        Assert.Equal(0, rig.Boosts);
    }

    [Fact]
    public void Video_zoomee_un_clic_reste_une_pause_et_un_maintien_immobile_le_2x()
    {
        var rig = SwipeRig();
        rig.Controller.Press(1, 500, 300, DragMode.Pan);
        rig.Controller.Release();
        Assert.Equal(1, rig.ShortClicks);

        rig.Controller.Press(1, 500, 300, DragMode.Pan);
        rig.Timer.AdvanceMs(250);
        Assert.Equal(HoldState.Holding, rig.Controller.State);
        rig.Controller.Release();
        Assert.Equal(1.0, rig.Player.Speed);
    }
}
