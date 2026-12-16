using UltimatePlayer.Core.Playback;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

public class PlaybackTests
{
    [Fact]
    public void Les_vitesses_proposees_sont_celles_du_cahier_des_charges()
    {
        Assert.Equal([0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0], PlaybackSpeeds.All);
        Assert.Equal("x1", PlaybackSpeeds.FormatButton(1.0));
        Assert.Equal("x1,5", PlaybackSpeeds.FormatButton(1.5));
        Assert.Equal("x0,25", PlaybackSpeeds.FormatButton(0.25));
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(1, 1.5)]
    [InlineData(2, 2.0)]
    [InlineData(3, 3.0)]
    public void Les_touches_0_a_3_choisissent_la_vitesse(int digit, double expected)
    {
        Assert.Equal(expected, PlaybackSpeeds.FromShortcutDigit(digit));
    }

    [Fact]
    public void Les_autres_chiffres_ne_changent_pas_la_vitesse()
    {
        Assert.Null(PlaybackSpeeds.FromShortcutDigit(4));
        Assert.Null(PlaybackSpeeds.FromShortcutDigit(9));
    }

    [Theory]
    [InlineData(0.25, "0,25x")]
    [InlineData(1.0, "1x")]
    [InlineData(1.5, "1,5x")]
    [InlineData(4.0, "4x")]
    public void Le_libelle_de_vitesse_est_en_francais(double speed, string expected)
    {
        Assert.Equal(expected, PlaybackSpeeds.Format(speed));
    }

    [Theory]
    [InlineData(0.0, 1.0)]
    [InlineData(-3, 1.0)]
    [InlineData(1.1, 1.0)]
    [InlineData(1.4, 1.5)]
    [InlineData(10, 4.0)]
    public void Une_vitesse_quelconque_est_ramenee_a_la_plus_proche(double input, double expected)
    {
        Assert.Equal(expected, PlaybackSpeeds.Normalize(input));
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(59.9, "00:59")]
    [InlineData(61, "01:01")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3725, "1:02:05")]
    public void L_horloge_affiche_mm_ss_ou_h_mm_ss(double seconds, string expected)
    {
        Assert.Equal(expected, TimeFormat.Clock(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void L_horloge_suit_le_format_de_la_duree()
    {
        Assert.Equal("0:05:00", TimeFormat.Clock(TimeSpan.FromMinutes(5), TimeSpan.FromHours(2)));
        Assert.Equal("00:00", TimeFormat.Clock(TimeSpan.FromSeconds(-4)));
    }

    [Theory]
    [InlineData(0, "0:00:00.000")]
    [InlineData(62.5, "0:01:02.500")]
    [InlineData(3723.0456, "1:02:03.046")]
    public void Le_format_precis_est_h_mm_ss_mmm(double seconds, string expected)
    {
        Assert.Equal(expected, TimeFormat.Precise(TimeSpan.FromSeconds(seconds)));
    }

    [Theory]
    [InlineData("1:02:03.456", 3723.456)]
    [InlineData("0:00:10.000", 10)]
    [InlineData("02:03.5", 123.5)]
    [InlineData("12,25", 12.25)]
    [InlineData("  7 ", 7)]
    [InlineData("10:00:00", 36000)]
    public void La_saisie_precise_accepte_plusieurs_formes(string text, double expectedSeconds)
    {
        Assert.True(TimeFormat.TryParsePrecise(text, out var time));
        Assert.Equal(expectedSeconds, time.TotalSeconds, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1:60:00")]
    [InlineData("1:00:60")]
    [InlineData("1:2:3:4")]
    [InlineData("-5")]
    [InlineData(null)]
    public void La_saisie_precise_refuse_les_valeurs_invalides(string? text)
    {
        Assert.False(TimeFormat.TryParsePrecise(text, out _));
    }

    [Fact]
    public void Format_et_saisie_precise_sont_reciproques()
    {
        var time = TimeSpan.FromMilliseconds(4_567_891);
        Assert.True(TimeFormat.TryParsePrecise(TimeFormat.Precise(time), out var parsed));
        Assert.Equal(time, parsed);
    }

    [Fact]
    public void Le_premier_appui_sur_une_fleche_ouvre_aussitot()
    {
        var timer = new FakeDelayTimer();
        var opened = new List<string>();
        var coalescer = new NavigationCoalescer<string>(timer, opened.Add);

        coalescer.Request("51");
        Assert.Equal(["51"], opened);
    }

    [Fact]
    public void Les_appuis_rapides_sont_fusionnes_seul_le_dernier_est_ouvert()
    {
        var timer = new FakeDelayTimer();
        var opened = new List<string>();
        var coalescer = new NavigationCoalescer<string>(timer, opened.Add);

        coalescer.Request("51");
        for (var i = 52; i <= 70; i++)
        {
            timer.AdvanceMs(33); // répétition du clavier
            coalescer.Request(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.Equal(["51"], opened);
        timer.AdvanceMs(500);
        Assert.Equal(["51", "70"], opened);
        timer.AdvanceMs(500);
        Assert.Equal(["51", "70"], opened);
        Assert.False(timer.IsRunning);

        // Après une pause, un nouvel appui est de nouveau immédiat.
        coalescer.Request("71");
        Assert.Equal(["51", "70", "71"], opened);
    }

    [Fact]
    public void Reset_oublie_la_cible_en_attente()
    {
        var timer = new FakeDelayTimer();
        var opened = new List<string>();
        var coalescer = new NavigationCoalescer<string>(timer, opened.Add);
        coalescer.Request("a");
        coalescer.Request("b");
        coalescer.Reset();
        timer.AdvanceMs(1000);
        Assert.Equal(["a"], opened);
    }

    [Fact]
    public void Menu_des_vitesses_en_trois_familles()
    {
        Assert.Equal("Ralenti", PlaybackSpeeds.GroupHeader(0.25));
        Assert.Null(PlaybackSpeeds.GroupHeader(0.75));
        Assert.Equal("Vitesse normale", PlaybackSpeeds.GroupHeader(1.0));
        Assert.Equal("Lecture accélérée", PlaybackSpeeds.GroupHeader(1.25));
        Assert.Null(PlaybackSpeeds.GroupHeader(4.0));
        Assert.Equal(3, PlaybackSpeeds.All.Count(v => PlaybackSpeeds.GroupHeader(v) is not null));
    }
}
