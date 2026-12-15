using System.Security.Cryptography;
using UltimatePlayer.Core.Cut;
using UltimatePlayer.Core.Folders;
using UltimatePlayer.Core.Playlist;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Cut;

/// <summary>Service Cut avec le vrai FFmpeg, sur des clips synthétiques.</summary>
[Collection(SyntheticMediaCollection.Name)]
public class CutServiceTests
{
    private static readonly TimeSpan MaxStreamSpread = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan OneFrame = TimeSpan.FromSeconds(1.0 / SyntheticMedia.FrameRate);

    private readonly SyntheticMedia _media;

    public CutServiceTests(SyntheticMedia media)
    {
        _media = media;
    }

    private CutService NewService(IProcessRunner? runner = null) => new(_media.Tools, runner);

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void AssertNoTemporaryFiles(TempDirectory dir) =>
        Assert.DoesNotContain(dir.FileNames(), n => n.Contains(".tmp.", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public async Task Mode_rapide_copie_depuis_l_image_cle_precedente()
    {
        using var dir = new TempDirectory("rapide");
        var source = SyntheticMedia.CopyTo(_media.Standard, dir.Path, "Counter-Strike_001.mp4");
        var hashBefore = Sha256(source);
        using var service = NewService();

        var announced = await service.FindFastModeStartAsync(source, TimeSpan.FromSeconds(5.3));
        var result = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(5.3), TimeSpan.FromSeconds(11.7), CutMode.Fast));

        Assert.True(result.Success, result.FailureReason);
        Assert.Equal(dir.File("Counter-Strike_001_cut.mp4"), result.OutputPath);
        Assert.Equal(TimeSpan.FromSeconds(4), announced);
        Assert.Equal(TimeSpan.FromSeconds(4), result.ActualStart);
        Assert.Equal(CutCommandBuilder.CopyEncoder, result.VideoEncoder);
        Assert.NotNull(result.Verified);
        Assert.True(OriginalDeletionService.CanOfferDeletion(result));

        var probe = await service.Probe.ProbeAsync(result.OutputPath!);
        Assert.Equal(1, probe.VideoStreamCount);
        Assert.Equal(2, probe.AudioStreamCount);
        Assert.True((probe.Duration - TimeSpan.FromSeconds(11.7 - 4)).Duration() <= TimeSpan.FromMilliseconds(500), $"Durée {probe.Duration}");
        Assert.True(probe.StreamStartSpread <= MaxStreamSpread, $"Écart de début entre flux : {probe.StreamStartSpread.TotalMilliseconds} ms");

        var firstFrame = FrameCode.ToTime(FrameCode.ReadFirstFrameNumber(_media.Tools, result.OutputPath!));
        Assert.True((firstFrame - TimeSpan.FromSeconds(4)).Duration() <= OneFrame, $"Première image à {firstFrame}");

        Assert.Equal(hashBefore, Sha256(source));
        AssertNoTemporaryFiles(dir);
    }

    [Fact]
    public async Task Mode_precis_coupe_a_l_image_pres_et_garde_toutes_les_pistes()
    {
        using var dir = new TempDirectory("precis");
        var source = SyntheticMedia.CopyTo(_media.Standard, dir.Path, "clip.mp4");
        var hashBefore = Sha256(source);
        using var service = NewService();
        var progress = new List<CutProgress>();

        var result = await service.ExportAsync(
            new CutRequest(source, TimeSpan.FromSeconds(5.3), TimeSpan.FromSeconds(11.7), CutMode.Precise, CutEncoderPreference.Auto),
            new SynchronousProgress<CutProgress>(progress.Add));

        Assert.True(result.Success, result.FailureReason);
        Assert.Equal(dir.File("clip_cut.mp4"), result.OutputPath);
        Assert.Contains(result.VideoEncoder, new[] { CutCommandBuilder.CpuEncoder, CutCommandBuilder.NvencEncoder });

        var probe = await service.Probe.ProbeAsync(result.OutputPath!);
        Assert.Equal(1, probe.VideoStreamCount);
        Assert.Equal("h264", probe.FirstVideo!.CodecName);
        Assert.Equal(2, probe.AudioStreamCount);
        Assert.True((probe.Duration - TimeSpan.FromSeconds(6.4)).Duration() <= TimeSpan.FromMilliseconds(100), $"Durée {probe.Duration}");
        Assert.True(probe.StreamStartSpread <= MaxStreamSpread, $"Écart de début entre flux : {probe.StreamStartSpread.TotalMilliseconds} ms");

        var firstFrame = FrameCode.ToTime(FrameCode.ReadFirstFrameNumber(_media.Tools, result.OutputPath!));
        Assert.True((firstFrame - TimeSpan.FromSeconds(5.3)).Duration() <= OneFrame, $"Première image à {firstFrame}");

        Assert.Contains(progress, p => p.Phase == CutPhase.Exporting);
        Assert.Contains(progress, p => p.Phase == CutPhase.Verifying);
        Assert.Equal(hashBefore, Sha256(source));
        AssertNoTemporaryFiles(dir);
    }

    [Theory]
    [InlineData(CutMode.Fast)]
    [InlineData(CutMode.Precise)]
    public async Task Un_clip_aux_timestamps_abimes_se_decoupe_et_se_verifie(CutMode mode)
    {
        using var dir = new TempDirectory("abime");
        var source = SyntheticMedia.CopyTo(_media.Damaged, dir.Path, "shadowplay.mp4");
        var hashBefore = Sha256(source);
        using var service = NewService();

        var result = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(8.5), TimeSpan.FromSeconds(13), mode, CutEncoderPreference.Cpu));

        Assert.True(result.Success, result.FailureReason);
        var probe = await service.Probe.ProbeAsync(result.OutputPath!);
        Assert.Equal(1, probe.VideoStreamCount);
        Assert.Equal(1, probe.AudioStreamCount);
        Assert.True(probe.StreamStartSpread <= MaxStreamSpread, $"Écart de début entre flux : {probe.StreamStartSpread.TotalMilliseconds} ms");

        var expectedStart = mode == CutMode.Fast ? result.ActualStart!.Value : TimeSpan.FromSeconds(8.5);
        var firstFrame = FrameCode.ToTime(FrameCode.ReadFirstFrameNumber(_media.Tools, result.OutputPath!));
        Assert.True((firstFrame - expectedStart).Duration() <= OneFrame, $"Première image à {firstFrame}, attendu {expectedStart}");

        Assert.Equal(hashBefore, Sha256(source));
        AssertNoTemporaryFiles(dir);
    }

    [Fact]
    public async Task Les_noms_cut_cut_2_cut_3_n_ecrasent_jamais_un_fichier()
    {
        using var dir = new TempDirectory("noms");
        var source = SyntheticMedia.CopyTo(_media.Standard, dir.Path, "clip.mp4");
        var existing = dir.Touch("clip_cut.mp4", content: "fichier existant");
        using var service = NewService();
        var request = new CutRequest(source, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6), CutMode.Fast);

        var second = await service.ExportAsync(request);
        var third = await service.ExportAsync(request);

        Assert.Equal(dir.File("clip_cut_2.mp4"), second.OutputPath);
        Assert.Equal(dir.File("clip_cut_3.mp4"), third.OutputPath);
        Assert.Equal("fichier existant", File.ReadAllText(existing));
        AssertNoTemporaryFiles(dir);
    }

    [Theory]
    [InlineData(6.0, 6.0)]
    [InlineData(8.0, 3.0)]
    [InlineData(25.0, 30.0)]
    [InlineData(-1.0, 3.0)]
    [InlineData(1.0, 1.05)]
    public async Task Une_plage_invalide_echoue_sans_rien_creer(double start, double end)
    {
        using var dir = new TempDirectory("plage");
        var source = SyntheticMedia.CopyTo(_media.Standard, dir.Path, "clip.mp4");
        var hashBefore = Sha256(source);
        using var service = NewService();

        var result = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), CutMode.Fast));

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.FailureReason));
        Assert.False(OriginalDeletionService.CanOfferDeletion(result));
        Assert.Equal(["clip.mp4"], dir.FileNames());
        Assert.Equal(hashBefore, Sha256(source));
    }

    [Fact]
    public async Task Un_echec_de_ffmpeg_laisse_l_original_intact_et_aucun_fichier_partiel()
    {
        using var dir = new TempDirectory("echec");
        var source = SyntheticMedia.CopyTo(_media.Standard, dir.Path, "clip.mp4");
        var hashBefore = Sha256(source);
        using var service = NewService(new FailingRunner(FailingRunner.Step.Export));

        var result = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6), CutMode.Precise, CutEncoderPreference.Cpu));

        Assert.False(result.Success);
        Assert.Contains("Échec simulé", result.FailureReason, StringComparison.Ordinal);
        Assert.False(OriginalDeletionService.CanOfferDeletion(result));
        Assert.Equal(["clip.mp4"], dir.FileNames());
        Assert.Equal(hashBefore, Sha256(source));
    }

    [Fact]
    public async Task Un_echec_de_la_verification_supprime_le_fichier_temporaire()
    {
        using var dir = new TempDirectory("verif");
        var source = SyntheticMedia.CopyTo(_media.Standard, dir.Path, "clip.mp4");
        using var service = NewService(new FailingRunner(FailingRunner.Step.DecodeTest));

        var result = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6), CutMode.Fast));

        Assert.False(result.Success);
        Assert.Contains("décodage d'essai", result.FailureReason, StringComparison.Ordinal);
        Assert.Null(result.Verified);
        Assert.False(OriginalDeletionService.CanOfferDeletion(result));
        Assert.Equal(["clip.mp4"], dir.FileNames());
    }

    [Fact]
    public async Task L_annulation_arrete_ffmpeg_et_supprime_le_fichier_temporaire()
    {
        using var dir = new TempDirectory("annulation");
        var source = SyntheticMedia.CopyTo(_media.LongClip, dir.Path, "long.mp4");
        var hashBefore = Sha256(source);
        using var service = NewService();
        using var cancellation = new CancellationTokenSource();
        var progress = new SynchronousProgress<CutProgress>(p =>
        {
            if (p.Phase == CutPhase.Exporting && p.Fraction > 0)
            {
                cancellation.Cancel();
            }
        });
        cancellation.CancelAfter(TimeSpan.FromSeconds(20));

        var result = await service.ExportAsync(
            new CutRequest(source, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(85), CutMode.Precise, CutEncoderPreference.Cpu),
            progress,
            cancellation.Token);

        Assert.True(result.Cancelled);
        Assert.False(result.Success);
        Assert.False(OriginalDeletionService.CanOfferDeletion(result));
        Assert.Equal(["long.mp4"], dir.FileNames());
        Assert.Equal(hashBefore, Sha256(source));
    }

    [Fact]
    public async Task WebM_mode_precis_refuse_mode_rapide_accepte()
    {
        using var dir = new TempDirectory("webm");
        var source = SyntheticMedia.CopyTo(_media.WebM, dir.Path, "clip.webm");
        using var service = NewService();

        var precise = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), CutMode.Precise));
        Assert.False(precise.Success);
        Assert.Contains("WebM", precise.FailureReason, StringComparison.Ordinal);
        Assert.Equal(["clip.webm"], dir.FileNames());

        var fast = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), CutMode.Fast));
        Assert.True(fast.Success, fast.FailureReason);
        Assert.Equal(dir.File("clip_cut.webm"), fast.OutputPath);
    }

    [Fact]
    public async Task FFmpeg_absent_desactive_le_cut_sans_planter()
    {
        using var dir = new TempDirectory("absent");
        var source = SyntheticMedia.CopyTo(_media.Standard, dir.Path, "clip.mp4");
        var missing = new FfmpegTools(dir.File("pas-de-ffmpeg"), dir.File("pas-de-ffprobe"));
        using var service = new CutService(missing);

        Assert.False(await service.CheckToolsAsync());
        var result = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), CutMode.Fast));
        Assert.False(result.Success);
        Assert.Equal(["clip.mp4"], dir.FileNames());
    }

    [Fact]
    public async Task De_bout_en_bout_le_nouveau_clip_apparait_et_l_original_disparait_apres_oui()
    {
        using var dir = new TempDirectory("bout");
        var source = SyntheticMedia.CopyTo(_media.Standard, dir.Path, "clip_1.mp4");
        SyntheticMedia.CopyTo(_media.Standard, dir.Path, "clip_2.mp4");

        var playlist = new MediaPlaylist();
        playlist.Start(source);
        playlist.Load(FolderScanner.Scan(dir.Path).Entries);
        using var watcher = new FolderWatcher(dir.Path, TimeSpan.FromMilliseconds(100));
        var gate = new object();
        var changes = new List<FolderChange>();
        watcher.ChangesDetected += (_, batch) =>
        {
            lock (gate)
            {
                changes.AddRange(batch);
            }
        };
        watcher.Start();

        using var service = NewService();
        var result = await service.ExportAsync(new CutRequest(source, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8), CutMode.Fast));
        Assert.True(result.Success, result.FailureReason);
        Assert.True(OriginalDeletionService.CanOfferDeletion(result));

        var released = false;
        var deletion = await new OriginalDeletionService().DeleteOriginalAsync(result, () =>
        {
            // Le lecteur ouvre le nouveau clip, l'original n'est plus utilisé.
            released = true;
            return Task.CompletedTask;
        });
        Assert.True(released);
        Assert.True(deletion.Deleted, deletion.Reason);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(result.OutputPath));

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            lock (gate)
            {
                if (changes.Any(c => c.Path == result.OutputPath) && changes.Any(c => c.Path == source && c.Kind == FolderChangeKind.Removed))
                {
                    break;
                }
            }

            Assert.True(DateTime.UtcNow < deadline, "Changements du dossier non reçus.");
            await Task.Delay(50);
        }

        lock (gate)
        {
            foreach (var change in changes)
            {
                change.ApplyTo(playlist);
            }
        }

        Assert.Equal(["clip_1_cut.mp4", "clip_2.mp4"], playlist.Items.Select(i => i.FileName));
        Assert.True(playlist.GoTo(result.OutputPath!));
        Assert.Equal("clip_2.mp4", playlist.PeekNext()!.FileName);
    }

    /// <summary>Exécute réellement FFmpeg sauf pour l'étape à faire échouer.</summary>
    private sealed class FailingRunner(FailingRunner.Step failAt) : IProcessRunner
    {
        public enum Step
        {
            Export,
            DecodeTest,
        }

        public async Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, Action<string>? onOutputLine = null, bool lowPriority = false, CancellationToken cancellationToken = default)
        {
            var isExport = arguments.Contains("-progress");
            var isDecodeTest = arguments.Contains("null") && !arguments.Contains("lavfi");
            if (failAt == Step.Export && isExport)
            {
                // FFmpeg qui plante en laissant un fichier partiel.
                await File.WriteAllTextAsync(arguments[^1], "fichier partiel", cancellationToken);
                return new ProcessResult(1, string.Empty, "Échec simulé de l'encodage");
            }

            if (failAt == Step.DecodeTest && isDecodeTest)
            {
                return new ProcessResult(1, string.Empty, "Invalid data found when processing input");
            }

            return await ProcessRunner.Instance.RunAsync(fileName, arguments, onOutputLine, lowPriority, cancellationToken);
        }
    }

    /// <summary>IProgress sans passage par un contexte de synchronisation (appel immédiat).</summary>
    private sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
