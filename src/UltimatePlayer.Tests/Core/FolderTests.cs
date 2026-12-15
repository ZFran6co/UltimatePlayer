using UltimatePlayer.Core.Folders;
using UltimatePlayer.Core.Playlist;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

public class FolderTests
{
    [Fact]
    public void L_analyse_liste_les_medias_du_dossier_sans_sous_dossiers_ni_temporaires()
    {
        using var dir = new TempDirectory();
        dir.Touch("clip 1.mp4");
        dir.Touch("clip été 2.mkv");
        dir.Touch("musique.flac");
        dir.Touch("photo.jpg");
        dir.Touch("notes.txt");
        dir.Touch("clip_cut.tmp.mp4");
        dir.Touch("download.mp4.crdownload");
        dir.Touch("partiel.part");
        Directory.CreateDirectory(dir.File("sous-dossier"));
        File.WriteAllText(Path.Combine(dir.File("sous-dossier"), "cache.mp4"), "x");

        var result = FolderScanner.Scan(dir.Path);

        Assert.True(result.Succeeded);
        Assert.Equal(
            ["clip 1.mp4", "clip été 2.mkv", "musique.flac", "photo.jpg"],
            result.Entries.Select(e => Path.GetFileName(e.Path)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void L_analyse_d_un_dossier_inaccessible_renvoie_une_erreur_claire()
    {
        var result = FolderScanner.Scan(Path.Combine(Path.GetTempPath(), "inexistant_" + Guid.NewGuid().ToString("N")));
        Assert.False(result.Succeeded);
        Assert.Empty(result.Entries);
        Assert.Contains("inaccessible", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Cent_clips_generes_ouverture_du_50_puis_navigation()
    {
        using var dir = new TempDirectory("cent");
        for (var i = 1; i <= 100; i++)
        {
            dir.Touch($"clip_{i}.mp4");
        }

        var playlist = new MediaPlaylist();
        playlist.Start(dir.File("clip_50.mp4"));
        playlist.Load(FolderScanner.Scan(dir.Path).Entries);

        Assert.Equal("50 / 100", playlist.PositionText);
        Assert.Equal("clip_51.mp4", playlist.GoNext()!.FileName);
        Assert.Equal("clip_50.mp4", playlist.GoPrevious()!.FileName);
    }

    [Fact]
    public void ComputeChanges_verifie_l_etat_reel_du_disque()
    {
        using var dir = new TempDirectory();
        var present = dir.Touch("present.mp4");
        var renamedTarget = dir.Touch("nouveau.mp4");
        var cutFinal = dir.Touch("clip_cut.mp4");

        var changes = FolderWatcher.ComputeChanges(
            [present, dir.File("absent.mp4"), dir.File("notes.txt")],
            [(dir.File("ancien.mp4"), renamedTarget), (dir.File("clip_cut.tmp.mp4"), cutFinal)]);

        Assert.Contains(changes, c => c.Kind == FolderChangeKind.Renamed && c.OldPath == dir.File("ancien.mp4") && c.Path == renamedTarget);
        Assert.Contains(changes, c => c.Kind == FolderChangeKind.AddedOrUpdated && c.Path == cutFinal);
        Assert.Contains(changes, c => c.Kind == FolderChangeKind.AddedOrUpdated && c.Path == present);
        Assert.Contains(changes, c => c.Kind == FolderChangeKind.Removed && c.Path == dir.File("absent.mp4"));
        Assert.DoesNotContain(changes, c => c.Path.EndsWith(".txt", StringComparison.Ordinal));
        Assert.DoesNotContain(changes, c => c.Path.Contains(".tmp.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task La_liste_suit_le_dossier_en_direct()
    {
        using var dir = new TempDirectory("direct");
        for (var i = 1; i <= 5; i++)
        {
            dir.Touch($"clip_{i}.mp4");
        }

        var playlist = new MediaPlaylist();
        playlist.Start(dir.File("clip_3.mp4"));
        playlist.Load(FolderScanner.Scan(dir.Path).Entries);

        using var watcher = new FolderWatcher(dir.Path, TimeSpan.FromMilliseconds(100));
        var gate = new object();
        var received = new List<FolderChange>();
        watcher.ChangesDetected += (_, changes) =>
        {
            lock (gate)
            {
                received.AddRange(changes);
            }
        };
        watcher.Start();

        dir.Touch("clip_6.mp4");
        File.Move(dir.File("clip_1.mp4"), dir.File("clip_0.mp4"));
        File.Delete(dir.File("clip_5.mp4"));

        await WaitUntil(() =>
        {
            lock (gate)
            {
                return received.Any(c => c.Path.EndsWith("clip_6.mp4", StringComparison.Ordinal))
                    && received.Any(c => c.Path.EndsWith("clip_5.mp4", StringComparison.Ordinal))
                    && received.Any(c => c.Path.EndsWith("clip_0.mp4", StringComparison.Ordinal));
            }
        });

        lock (gate)
        {
            foreach (var change in received)
            {
                change.ApplyTo(playlist);
            }
        }

        Assert.Equal(["clip_0.mp4", "clip_2.mp4", "clip_3.mp4", "clip_4.mp4", "clip_6.mp4"], playlist.Items.Select(i => i.FileName));
        Assert.Equal("clip_3.mp4", playlist.Current!.FileName);
    }

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 10_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail("Délai dépassé en attendant les événements du dossier.");
            }

            await Task.Delay(50);
        }
    }
}
