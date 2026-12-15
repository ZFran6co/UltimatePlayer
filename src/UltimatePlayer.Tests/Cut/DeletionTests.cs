using UltimatePlayer.Core.Cut;
using UltimatePlayer.Core.IO;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Cut;

public class DeletionTests
{
    private const string Original = "/videos/clip.mp4";
    private const string Output = "/videos/clip_cut.mp4";

    private static CutResult VerifiedResult(long length = 1000) => new()
    {
        Success = true,
        OutputPath = Output,
        Verified = new VerifiedCut(Original, Output, length, TimeSpan.FromSeconds(5), DateTime.UtcNow),
    };

    private sealed class FakeFiles : IFileOperations
    {
        public HashSet<string> Existing { get; } = [Original, Output];

        public Dictionary<string, long> Lengths { get; } = new() { [Output] = 1000, [Original] = 5000 };

        public Queue<Exception> DeleteFailures { get; } = new();

        public List<string> Events { get; } = [];

        public int DeleteAttempts { get; private set; }

        public bool FileExists(string path) => Existing.Contains(path);

        public long GetLength(string path) => Lengths[path];

        public void DeleteFile(string path)
        {
            DeleteAttempts++;
            Events.Add("delete");
            if (DeleteFailures.Count > 0)
            {
                throw DeleteFailures.Dequeue();
            }

            Existing.Remove(path);
        }
    }

    private static (OriginalDeletionService Service, List<TimeSpan> Delays) Create(FakeFiles files)
    {
        var delays = new List<TimeSpan>();
        var service = new OriginalDeletionService(files, delay: (d, _) =>
        {
            delays.Add(d);
            return Task.CompletedTask;
        });
        return (service, delays);
    }

    [Fact]
    public async Task La_suppression_est_refusee_si_l_export_a_echoue()
    {
        var files = new FakeFiles();
        var (service, _) = Create(files);
        var released = false;

        var result = await service.DeleteOriginalAsync(CutResult.Failed("FFmpeg a échoué"), () =>
        {
            released = true;
            return Task.CompletedTask;
        });

        Assert.Equal(DeletionOutcome.Refused, result.Outcome);
        Assert.False(released);
        Assert.Equal(0, files.DeleteAttempts);
        Assert.Contains(Original, files.Existing);
        Assert.False(OriginalDeletionService.CanOfferDeletion(CutResult.Failed("x")));
        Assert.False(OriginalDeletionService.CanOfferDeletion(CutResult.WasCancelled()));
    }

    [Fact]
    public async Task La_suppression_est_refusee_si_la_verification_n_a_pas_eu_lieu()
    {
        var files = new FakeFiles();
        var (service, _) = Create(files);
        var unverified = new CutResult { Success = true, OutputPath = Output };

        Assert.False(OriginalDeletionService.CanOfferDeletion(unverified));
        var result = await service.DeleteOriginalAsync(unverified, () => Task.CompletedTask);
        Assert.Equal(DeletionOutcome.Refused, result.Outcome);
        Assert.Equal(0, files.DeleteAttempts);
    }

    [Fact]
    public async Task Apres_oui_le_lecteur_relache_l_original_puis_il_est_supprime()
    {
        var files = new FakeFiles();
        var (service, _) = Create(files);

        var result = await service.DeleteOriginalAsync(VerifiedResult(), () =>
        {
            files.Events.Add("release");
            return Task.CompletedTask;
        });

        Assert.True(result.Deleted);
        Assert.Equal(["release", "delete"], files.Events);
        Assert.DoesNotContain(Original, files.Existing);
        Assert.Contains(Output, files.Existing);
    }

    [Fact]
    public async Task Un_fichier_verrouille_donne_trois_tentatives_puis_un_message_et_garde_les_deux_fichiers()
    {
        var files = new FakeFiles();
        for (var i = 0; i < 3; i++)
        {
            files.DeleteFailures.Enqueue(new IOException("The process cannot access the file because it is being used by another process."));
        }

        var (service, delays) = Create(files);
        var result = await service.DeleteOriginalAsync(VerifiedResult(), () => Task.CompletedTask);

        Assert.Equal(DeletionOutcome.Failed, result.Outcome);
        Assert.Contains("utilisé par un autre programme", result.Reason, StringComparison.Ordinal);
        Assert.Contains("conservés", result.Reason, StringComparison.Ordinal);
        Assert.Equal(3, files.DeleteAttempts);
        Assert.Equal(2, delays.Count);
        Assert.InRange(delays.Sum(d => d.TotalMilliseconds), 800, 1200); // environ une seconde au total
        Assert.Contains(Original, files.Existing);
        Assert.Contains(Output, files.Existing);
    }

    [Fact]
    public async Task Un_verrou_libere_a_la_deuxieme_tentative_permet_la_suppression()
    {
        var files = new FakeFiles();
        files.DeleteFailures.Enqueue(new IOException("locked"));
        var (service, _) = Create(files);

        var result = await service.DeleteOriginalAsync(VerifiedResult(), () => Task.CompletedTask);

        Assert.True(result.Deleted);
        Assert.Equal(2, files.DeleteAttempts);
    }

    [Fact]
    public async Task Des_droits_insuffisants_donnent_un_message_explicite()
    {
        var files = new FakeFiles();
        for (var i = 0; i < 3; i++)
        {
            files.DeleteFailures.Enqueue(new UnauthorizedAccessException("denied"));
        }

        var (service, _) = Create(files);
        var result = await service.DeleteOriginalAsync(VerifiedResult(), () => Task.CompletedTask);

        Assert.Equal(DeletionOutcome.Failed, result.Outcome);
        Assert.Contains("Droits insuffisants", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Le_nouveau_clip_absent_vide_ou_modifie_bloque_la_suppression()
    {
        var missing = new FakeFiles();
        missing.Existing.Remove(Output);
        var empty = new FakeFiles();
        empty.Lengths[Output] = 0;
        var modified = new FakeFiles();
        modified.Lengths[Output] = 999;

        foreach (var files in new[] { missing, empty, modified })
        {
            var (service, _) = Create(files);
            var result = await service.DeleteOriginalAsync(VerifiedResult(), () => Task.CompletedTask);
            Assert.Equal(DeletionOutcome.Refused, result.Outcome);
            Assert.Equal(0, files.DeleteAttempts);
            Assert.Contains(Original, files.Existing);
        }
    }

    [Fact]
    public async Task Un_original_deja_disparu_est_signale()
    {
        var files = new FakeFiles();
        files.Existing.Remove(Original);
        var (service, _) = Create(files);
        var result = await service.DeleteOriginalAsync(VerifiedResult(), () => Task.CompletedTask);
        Assert.Equal(DeletionOutcome.AlreadyGone, result.Outcome);
        Assert.Equal(0, files.DeleteAttempts);
    }

    [Fact]
    public async Task Suppression_reelle_sur_le_disque_apres_oui()
    {
        using var dir = new TempDirectory("suppr");
        var original = dir.Touch("clip.mp4", content: "original");
        var output = dir.Touch("clip_cut.mp4", content: "découpé");
        var cut = new CutResult
        {
            Success = true,
            OutputPath = output,
            Verified = new VerifiedCut(original, output, new FileInfo(output).Length, TimeSpan.FromSeconds(1), DateTime.UtcNow),
        };

        var result = await new OriginalDeletionService().DeleteOriginalAsync(cut, () => Task.CompletedTask);

        Assert.True(result.Deleted);
        Assert.Equal(["clip_cut.mp4"], dir.FileNames());
    }
}
