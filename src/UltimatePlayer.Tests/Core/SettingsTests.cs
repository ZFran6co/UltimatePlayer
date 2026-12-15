using UltimatePlayer.Core.Playlist;
using UltimatePlayer.Core.Settings;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

public class SettingsTests
{
    [Fact]
    public void Les_valeurs_par_defaut_sont_celles_du_cahier_des_charges()
    {
        var settings = new AppSettings();
        Assert.Equal(80, settings.Volume);
        Assert.False(settings.AutoPlayNext);
        Assert.False(settings.LoopClip);
        Assert.False(settings.LoopFolder);
        Assert.False(settings.Shuffle);
        Assert.Equal(PlaylistSortOrder.Name, settings.SortOrder);
        Assert.Equal(AppTheme.Dark, settings.Theme);
        Assert.Equal(DecodingMode.Auto, settings.Decoding);
        Assert.Equal(PreciseEncoder.Auto, settings.PreciseEncoder);
        Assert.True(settings.ShowSeekButtons);
        Assert.True(settings.ShowNavigationButtons);
        Assert.True(settings.PersistentSpeedBadge);
        Assert.Equal(3, settings.ControlsHideDelaySeconds);
        Assert.False(settings.PerformanceLog);
    }

    [Fact]
    public void Absence_de_fichier_donne_les_valeurs_par_defaut()
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(dir.File("settings.json"));
        var settings = store.Load();
        Assert.Equal(80, settings.Volume);
        Assert.False(store.LastLoadRecoveredFromCorruption);
    }

    [Fact]
    public void Les_reglages_sont_relus_a_l_identique()
    {
        using var dir = new TempDirectory();
        var store = new SettingsStore(Path.Combine(dir.Path, "sous", "settings.json"));
        var settings = new AppSettings
        {
            Volume = 35,
            AutoPlayNext = true,
            LoopFolder = true,
            Shuffle = true,
            SortOrder = PlaylistSortOrder.ModifiedDate,
            Theme = AppTheme.Light,
            Decoding = DecodingMode.Software,
            PreciseEncoder = PreciseEncoder.Cpu,
            ShowSeekButtons = false,
            ControlsHideDelaySeconds = 5,
            PerformanceLog = true,
            Window = new WindowPlacement(10, 20, 1280, 720, true),
        };
        store.Save(settings);
        var loaded = store.Load();

        Assert.Equal(35, loaded.Volume);
        Assert.True(loaded.AutoPlayNext);
        Assert.True(loaded.LoopFolder);
        Assert.True(loaded.Shuffle);
        Assert.Equal(PlaylistSortOrder.ModifiedDate, loaded.SortOrder);
        Assert.Equal(AppTheme.Light, loaded.Theme);
        Assert.Equal(DecodingMode.Software, loaded.Decoding);
        Assert.Equal(PreciseEncoder.Cpu, loaded.PreciseEncoder);
        Assert.False(loaded.ShowSeekButtons);
        Assert.Equal(5, loaded.ControlsHideDelaySeconds);
        Assert.True(loaded.PerformanceLog);
        Assert.Equal(new WindowPlacement(10, 20, 1280, 720, true), loaded.Window);

        var json = File.ReadAllText(store.FilePath);
        Assert.Contains("\"sortOrder\": \"ModifiedDate\"", json, StringComparison.Ordinal);
        // La vitesse de lecture ne dure que la session : elle n'est jamais enregistrée.
        Assert.DoesNotContain("\"speed\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("playbackSpeed", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Un_fichier_corrompu_est_copie_en_bak_et_les_defauts_sont_utilises()
    {
        using var dir = new TempDirectory();
        var path = dir.File("settings.json");
        File.WriteAllText(path, "{ \"volume\": 12, ceci n'est pas du JSON");
        var store = new SettingsStore(path);

        var settings = store.Load();

        Assert.Equal(80, settings.Volume);
        Assert.True(store.LastLoadRecoveredFromCorruption);
        Assert.True(File.Exists(path + ".bak"));
        Assert.Equal("{ \"volume\": 12, ceci n'est pas du JSON", File.ReadAllText(path + ".bak"));
    }

    [Fact]
    public void Les_valeurs_hors_limites_sont_corrigees()
    {
        using var dir = new TempDirectory();
        var path = dir.File("settings.json");
        File.WriteAllText(path, "{ \"volume\": 250, \"controlsHideDelaySeconds\": 7, \"window\": { \"left\": 0, \"top\": 0, \"width\": 5, \"height\": 5, \"maximized\": false } }");
        var settings = new SettingsStore(path).Load();
        Assert.Equal(100, settings.Volume);
        Assert.Equal(3, settings.ControlsHideDelaySeconds);
        Assert.Null(settings.Window);
    }

    [Fact]
    public void Une_valeur_d_enumeration_inconnue_ne_bloque_pas_le_demarrage()
    {
        using var dir = new TempDirectory();
        var path = dir.File("settings.json");
        File.WriteAllText(path, "{ \"theme\": \"Violet\" }");
        var store = new SettingsStore(path);
        var settings = store.Load();
        Assert.Equal(AppTheme.Dark, settings.Theme);
    }

    [Fact]
    public void Les_enregistrements_rapproches_sont_regroupes()
    {
        var saves = 0;
        var timer = new FakeDelayTimer();
        using var saver = new DebouncedSaver(() => saves++, timer, TimeSpan.FromMilliseconds(150));
        for (var i = 0; i < 10; i++)
        {
            timer.AdvanceMs(100);
            saver.Request();
        }

        Assert.Equal(0, saves);
        Assert.True(saver.HasPendingSave);
        timer.AdvanceMs(149);
        Assert.Equal(0, saves);
        timer.AdvanceMs(1);
        Assert.Equal(1, saves);
        Assert.False(saver.HasPendingSave);
        timer.AdvanceMs(1000);
        Assert.Equal(1, saves);
    }

    [Fact]
    public async Task La_minuterie_reelle_finit_par_enregistrer()
    {
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var saver = new DebouncedSaver(() => saved.TrySetResult(), TimeSpan.FromMilliseconds(50));
        saver.Request();
        var finished = await Task.WhenAny(saved.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.Same(saved.Task, finished);
        Assert.False(saver.HasPendingSave);
    }

    [Fact]
    public void Flush_enregistre_aussitot_ce_qui_est_en_attente()
    {
        var saves = 0;
        using var saver = new DebouncedSaver(() => saves++, TimeSpan.FromSeconds(30));
        saver.Request();
        saver.Flush();
        Assert.Equal(1, saves);
        saver.Flush();
        Assert.Equal(1, saves);
    }
}
