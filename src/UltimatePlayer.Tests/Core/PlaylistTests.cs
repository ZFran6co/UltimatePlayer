using UltimatePlayer.Core.Playlist;

namespace UltimatePlayer.Tests.Core;

public class PlaylistTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "dossier clips");

    private static string P(string name) => Path.Combine(Folder, name);

    private static FileEntry E(string name, int minutes = 0) => new(P(name), new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(minutes));

    private static MediaPlaylist Hundred(int openNumber, Random? random = null)
    {
        var playlist = new MediaPlaylist(random: random);
        playlist.Start(P($"clip_{openNumber}.mp4"));
        // Ordre du disque volontairement mélangé.
        playlist.Load(Enumerable.Range(1, 100).Reverse().Select(i => E($"clip_{i}.mp4", i)));
        return playlist;
    }

    [Fact]
    public void Ouvrir_le_50_puis_suivant_donne_51_et_precedent_redonne_50()
    {
        var playlist = Hundred(50);
        Assert.Equal("clip_50.mp4", playlist.Current!.FileName);
        Assert.Equal("50 / 100", playlist.PositionText);

        Assert.Equal("clip_51.mp4", playlist.GoNext()!.FileName);
        Assert.Equal("51 / 100", playlist.PositionText);

        Assert.Equal("clip_50.mp4", playlist.GoPrevious()!.FileName);
        Assert.Equal("50 / 100", playlist.PositionText);
    }

    [Fact]
    public void Avant_l_analyse_le_fichier_ouvert_est_seul_et_la_navigation_inactive()
    {
        var playlist = new MediaPlaylist();
        playlist.Start(P("clip_50.mp4"));
        Assert.False(playlist.IsLoaded);
        Assert.Equal("clip_50.mp4", playlist.Current!.FileName);
        Assert.False(playlist.CanGoNext);
        Assert.False(playlist.CanGoPrevious);
        Assert.Null(playlist.GoNext());
    }

    [Fact]
    public void Au_dernier_fichier_suivant_ne_fait_rien_sans_boucle()
    {
        var playlist = Hundred(100);
        Assert.False(playlist.CanGoNext);
        Assert.Null(playlist.GoNext());
        Assert.Equal("clip_100.mp4", playlist.Current!.FileName);
    }

    [Fact]
    public void Au_premier_fichier_precedent_ne_fait_rien_sans_boucle()
    {
        var playlist = Hundred(1);
        Assert.False(playlist.CanGoPrevious);
        Assert.Null(playlist.GoPrevious());
        Assert.Equal("clip_1.mp4", playlist.Current!.FileName);
    }

    [Fact]
    public void Boucler_le_dossier_revient_au_premier_et_au_dernier()
    {
        var playlist = Hundred(100);
        playlist.LoopFolder = true;
        Assert.Equal("clip_1.mp4", playlist.GoNext()!.FileName);
        Assert.Equal("clip_100.mp4", playlist.GoPrevious()!.FileName);
    }

    [Fact]
    public void Peek_annonce_sans_bouger()
    {
        var playlist = Hundred(10);
        Assert.Equal("clip_11.mp4", playlist.PeekNext()!.FileName);
        Assert.Equal("clip_9.mp4", playlist.PeekPrevious()!.FileName);
        Assert.Equal("clip_10.mp4", playlist.Current!.FileName);
    }

    [Fact]
    public void Le_fichier_ouvert_reste_courant_meme_absent_de_l_analyse()
    {
        var playlist = new MediaPlaylist();
        playlist.Start(P("masqué.mp4"));
        playlist.Load([E("a.mp4"), E("z.mp4")]);
        Assert.Equal(3, playlist.Count);
        Assert.Equal("masqué.mp4", playlist.Current!.FileName);
    }

    [Fact]
    public void Les_fichiers_non_lisibles_et_temporaires_sont_exclus_au_chargement()
    {
        var playlist = new MediaPlaylist();
        playlist.Start(P("a.mp4"));
        playlist.Load([E("a.mp4"), E("notes.txt"), E("b_cut.tmp.mp4"), E("c.part"), E("d.jpg"), E("e.mp3")]);
        Assert.Equal(["a.mp4", "d.jpg", "e.mp3"], playlist.Items.Select(i => i.FileName));
    }

    [Fact]
    public void Tri_par_date_de_modification_croissante()
    {
        var playlist = new MediaPlaylist(PlaylistSortOrder.ModifiedDate);
        playlist.Start(P("b.mp4"));
        playlist.Load([E("a.mp4", 30), E("b.mp4", 10), E("c.mp4", 20)]);
        Assert.Equal(["b.mp4", "c.mp4", "a.mp4"], playlist.Items.Select(i => i.FileName));
        Assert.Equal(0, playlist.CurrentIndex);

        playlist.SortOrder = PlaylistSortOrder.Name;
        Assert.Equal(["a.mp4", "b.mp4", "c.mp4"], playlist.Items.Select(i => i.FileName));
        Assert.Equal("b.mp4", playlist.Current!.FileName);
    }

    [Fact]
    public void Un_fichier_ajoute_apparait_a_sa_place_sans_changer_le_courant()
    {
        var playlist = Hundred(50);
        var update = playlist.AddOrUpdate(E("clip_49b.mp4"));
        Assert.True(update.Changed);
        Assert.False(update.CurrentRemoved);
        Assert.Equal("clip_50.mp4", playlist.Current!.FileName);
        Assert.Equal(101, playlist.Count);
        Assert.Equal("clip_49b.mp4", playlist.PeekPrevious()!.FileName);
    }

    [Fact]
    public void Un_fichier_d_un_autre_dossier_ou_temporaire_n_est_pas_ajoute()
    {
        var playlist = Hundred(50);
        Assert.False(playlist.AddOrUpdate(new FileEntry(Path.Combine(Path.GetTempPath(), "autre", "x.mp4"), DateTime.UtcNow)).Changed);
        Assert.False(playlist.AddOrUpdate(E("clip_cut.tmp.mp4")).Changed);
        Assert.Equal(100, playlist.Count);
    }

    [Fact]
    public void Un_fichier_supprime_disparait_et_le_courant_ne_change_pas()
    {
        var playlist = Hundred(50);
        Assert.True(playlist.Remove(P("clip_10.mp4")).Changed);
        Assert.Equal("clip_50.mp4", playlist.Current!.FileName);
        Assert.Equal("49 / 99", playlist.PositionText);
        Assert.False(playlist.Remove(P("inconnu.mp4")).Changed);
    }

    [Fact]
    public void Si_le_fichier_courant_est_supprime_on_passe_au_suivant()
    {
        var playlist = Hundred(50);
        var update = playlist.Remove(P("clip_50.mp4"));
        Assert.True(update.CurrentRemoved);
        Assert.Equal("clip_51.mp4", update.NewCurrent!.FileName);
        Assert.Equal("clip_51.mp4", playlist.Current!.FileName);
        Assert.Equal("clip_49.mp4", playlist.PeekPrevious()!.FileName);
    }

    [Fact]
    public void Si_le_dernier_fichier_courant_est_supprime_on_passe_au_precedent()
    {
        var playlist = Hundred(100);
        var update = playlist.Remove(P("clip_100.mp4"));
        Assert.True(update.CurrentRemoved);
        Assert.Equal("clip_99.mp4", update.NewCurrent!.FileName);
    }

    [Fact]
    public void Si_le_seul_fichier_est_supprime_la_liste_est_vide()
    {
        var playlist = new MediaPlaylist();
        playlist.Start(P("seul.mp4"));
        playlist.Load([E("seul.mp4")]);
        var update = playlist.Remove(P("seul.mp4"));
        Assert.True(update.CurrentRemoved);
        Assert.Null(update.NewCurrent);
        Assert.Null(playlist.Current);
        Assert.Equal(string.Empty, playlist.PositionText);

        // Un nouveau fichier qui apparaît redevient accessible.
        playlist.AddOrUpdate(E("nouveau.mp4"));
        Assert.Equal("nouveau.mp4", playlist.GoNext()!.FileName);
    }

    [Fact]
    public void Le_fichier_courant_renomme_reste_courant()
    {
        var playlist = Hundred(50);
        var update = playlist.Rename(P("clip_50.mp4"), E("zzz_renommé.mp4"));
        Assert.True(update.CurrentRenamed);
        Assert.False(update.CurrentRemoved);
        Assert.Equal("zzz_renommé.mp4", playlist.Current!.FileName);
        Assert.Equal(100, playlist.Count);
        Assert.Equal("100 / 100", playlist.PositionText);
    }

    [Fact]
    public void Un_renommage_vers_un_nom_ignore_retire_le_fichier()
    {
        var playlist = Hundred(50);
        var update = playlist.Rename(P("clip_10.mp4"), E("clip_10.txt"));
        Assert.True(update.Changed);
        Assert.Equal(99, playlist.Count);
    }

    [Fact]
    public void Le_fichier_temporaire_du_cut_renomme_en_nom_final_apparait()
    {
        var playlist = Hundred(50);
        var update = playlist.Rename(P("clip_50_cut.tmp.mp4"), E("clip_50_cut.mp4"));
        Assert.True(update.Changed);
        Assert.Equal("clip_50_cut.mp4", playlist.PeekNext()!.FileName);
    }

    [Fact]
    public void Aleatoire_sans_repetition_jusqu_a_epuisement()
    {
        var playlist = Hundred(1, new Random(1234));
        playlist.SetShuffle(true);
        var played = new List<string> { playlist.Current!.FileName };
        while (playlist.GoNext() is { } next)
        {
            played.Add(next.FileName);
        }

        Assert.Equal(100, played.Count);
        Assert.Equal(100, played.Distinct().Count());
        Assert.NotEqual(Enumerable.Range(1, 100).Select(i => $"clip_{i}.mp4"), played);
        Assert.False(playlist.CanGoNext);
    }

    [Fact]
    public void Aleatoire_precedent_revient_au_fichier_reellement_lu_avant()
    {
        var playlist = Hundred(50, new Random(42));
        playlist.SetShuffle(true);
        var history = new List<string> { playlist.Current!.FileName };
        for (var i = 0; i < 10; i++)
        {
            history.Add(playlist.GoNext()!.FileName);
        }

        for (var i = history.Count - 2; i >= 0; i--)
        {
            Assert.Equal(history[i], playlist.GoPrevious()!.FileName);
        }

        Assert.Null(playlist.GoPrevious());

        // Puis « Suivant » rejoue le même historique avant de tirer de nouveaux fichiers.
        for (var i = 1; i < history.Count; i++)
        {
            Assert.Equal(history[i], playlist.GoNext()!.FileName);
        }
    }

    [Fact]
    public void Aleatoire_peek_et_suivant_concordent()
    {
        var playlist = Hundred(1, new Random(7));
        playlist.SetShuffle(true);
        for (var i = 0; i < 20; i++)
        {
            var announced = playlist.PeekNext();
            Assert.Equal(announced, playlist.GoNext());
        }
    }

    [Fact]
    public void Aleatoire_avec_boucle_du_dossier_recommence_un_cycle()
    {
        var playlist = Hundred(1, new Random(99));
        playlist.LoopFolder = true;
        playlist.SetShuffle(true);
        for (var i = 0; i < 99; i++)
        {
            Assert.NotNull(playlist.GoNext());
        }

        var last = playlist.Current!.FileName;
        var next = playlist.GoNext();
        Assert.NotNull(next);
        Assert.NotEqual(last, next!.FileName);
    }

    [Fact]
    public void Desactiver_l_aleatoire_reprend_l_ordre_par_nom_depuis_le_courant()
    {
        var playlist = Hundred(1, new Random(5));
        playlist.SetShuffle(true);
        playlist.GoNext();
        playlist.GoNext();
        var current = playlist.Current!;
        var index = playlist.CurrentIndex;

        playlist.SetShuffle(false);
        Assert.Same(current, playlist.Current);
        var expectedNext = index + 1 < 100 ? playlist.Items[index + 1] : null;
        Assert.Equal(expectedNext, playlist.GoNext());
    }

    [Fact]
    public void Aleatoire_les_fichiers_ajoutes_sont_tires_et_les_supprimes_jamais()
    {
        var playlist = new MediaPlaylist(random: new Random(3));
        playlist.Start(P("a.mp4"));
        playlist.Load([E("a.mp4"), E("b.mp4"), E("c.mp4")]);
        playlist.SetShuffle(true);
        playlist.AddOrUpdate(E("d.mp4"));
        playlist.Remove(P("b.mp4"));

        var played = new List<string>();
        while (playlist.GoNext() is { } next)
        {
            played.Add(next.FileName);
        }

        Assert.Equal(["c.mp4", "d.mp4"], played.Order());
    }

    [Fact]
    public void Aleatoire_le_fichier_courant_supprime_passe_a_un_autre_et_precedent_reste_fidele()
    {
        var playlist = Hundred(1, new Random(11));
        playlist.SetShuffle(true);
        var first = playlist.Current!.FileName;
        var second = playlist.GoNext()!;
        var update = playlist.Remove(second.Path);
        Assert.True(update.CurrentRemoved);
        Assert.NotNull(update.NewCurrent);
        Assert.NotEqual(second.FileName, update.NewCurrent!.FileName);
        Assert.Equal(first, playlist.GoPrevious()!.FileName);
    }

    [Fact]
    public void GoTo_rend_courant_un_fichier_de_la_liste()
    {
        var playlist = Hundred(50);
        playlist.AddOrUpdate(E("clip_50_cut.mp4"));
        Assert.True(playlist.GoTo(P("clip_50_cut.mp4")));
        Assert.Equal("clip_50_cut.mp4", playlist.Current!.FileName);
        Assert.False(playlist.GoTo(P("absent.mp4")));
    }

    [Fact]
    public void Clear_vide_la_liste_proprement()
    {
        var playlist = Hundred(50);
        playlist.Clear();
        Assert.Equal(0, playlist.Count);
        Assert.Null(playlist.Current);
        Assert.False(playlist.CanGoNext);
        Assert.Null(playlist.GoNext());
    }
}
