using UltimatePlayer.Core.Sorting;

namespace UltimatePlayer.Tests.Core;

public class NaturalSortTests
{
    private static string[] SortNames(params string[] names) =>
        names.OrderBy(n => n, FileNameComparer.Instance).ToArray();

    [Fact]
    public void Les_chiffres_sont_compares_comme_des_nombres()
    {
        var sorted = SortNames("clip_10.mp4", "clip_2.mp4", "clip_1.mp4", "clip_100.mp4", "clip_20.mp4");
        Assert.Equal(["clip_1.mp4", "clip_2.mp4", "clip_10.mp4", "clip_20.mp4", "clip_100.mp4"], sorted);
    }

    [Fact]
    public void Le_tri_est_insensible_a_la_casse()
    {
        var sorted = SortNames("b.mp4", "A.mp4", "a2.mp4", "B1.mp4");
        Assert.Equal(["A.mp4", "a2.mp4", "b.mp4", "B1.mp4"], sorted);
    }

    [Fact]
    public void Les_accents_se_rangent_pres_de_la_lettre_de_base()
    {
        var sorted = SortNames("f.mp4", "été.mp4", "e.mp4", "ecole.mp4", "zèbre.mp4");
        Assert.Equal(["e.mp4", "ecole.mp4", "été.mp4", "f.mp4", "zèbre.mp4"], sorted);
    }

    [Fact]
    public void Les_espaces_et_noms_shadowplay_sont_tries_naturellement()
    {
        var sorted = SortNames(
            "Counter-Strike 2 2024.01.05 - 20.15.31.10.DVR.mp4",
            "Counter-Strike 2 2024.01.05 - 20.15.31.02.DVR.mp4",
            "Counter-Strike 2 2024.01.05 - 9.15.31.02.DVR.mp4");
        Assert.Equal(
        [
            "Counter-Strike 2 2024.01.05 - 9.15.31.02.DVR.mp4",
            "Counter-Strike 2 2024.01.05 - 20.15.31.02.DVR.mp4",
            "Counter-Strike 2 2024.01.05 - 20.15.31.10.DVR.mp4",
        ], sorted);
    }

    [Fact]
    public void Le_nom_sans_extension_passe_avant_l_extension()
    {
        var sorted = SortNames("clip (2).mp4", "clip.mp4", "clip.avi");
        Assert.Equal(["clip.avi", "clip.mp4", "clip (2).mp4"], sorted);
    }

    [Fact]
    public void Les_zeros_initiaux_ne_changent_pas_la_valeur()
    {
        Assert.True(FileNameComparer.Instance.Compare("clip_02.mp4", "clip_10.mp4") < 0);
        Assert.True(FileNameComparer.Instance.Compare("clip_009.mp4", "clip_10.mp4") < 0);
    }

    [Fact]
    public void L_ordre_est_total_et_deterministe()
    {
        var comparer = NaturalStringComparer.Instance;
        Assert.NotEqual(0, comparer.Compare("clip01", "clip1"));
        Assert.NotEqual(0, comparer.Compare("Clip", "clip"));
        Assert.Equal(0, comparer.Compare("clip", "clip"));
        Assert.Equal(-comparer.Compare("clip01", "clip1"), comparer.Compare("clip1", "clip01"));
    }

    [Fact]
    public void Les_tres_grands_nombres_ne_debordent_pas()
    {
        var sorted = SortNames("x99999999999999999999999.mp4", "x100000000000000000000000.mp4", "x5.mp4");
        Assert.Equal(["x5.mp4", "x99999999999999999999999.mp4", "x100000000000000000000000.mp4"], sorted);
    }

    [Fact]
    public void Cent_clips_generes_sont_dans_l_ordre_numerique()
    {
        var names = Enumerable.Range(1, 100).Select(i => $"clip_{i}.mp4").Reverse().ToArray();
        var sorted = SortNames(names);
        Assert.Equal(Enumerable.Range(1, 100).Select(i => $"clip_{i}.mp4"), sorted);
    }
}
