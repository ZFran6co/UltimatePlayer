using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Core.Media;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.Core.Cut;

/// <summary>
/// Découpage d'un passage de vidéo dans un nouveau fichier, sans jamais modifier l'original :
/// FFmpeg écrit dans un fichier temporaire du même dossier, qui n'est renommé en nom final
/// qu'après vérification (flux, pistes audio, durée, décodage d'essai complet).
/// En cas d'échec ou d'annulation, le fichier temporaire est supprimé.
/// </summary>
public sealed class CutService : IDisposable
{
    private static readonly TimeSpan MinimumSelection = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan PreciseTolerance = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan FastTolerance = TimeSpan.FromMilliseconds(500);

    private readonly FfmpegTools _tools;
    private readonly IProcessRunner _runner;
    private readonly FfprobeClient _probe;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _nvencGate = new(1, 1);
    private bool? _nvencAvailable;

    public CutService(FfmpegTools tools, IProcessRunner? runner = null, IAppLogger? logger = null)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _runner = runner ?? ProcessRunner.Instance;
        _probe = new FfprobeClient(tools.FfprobePath, _runner);
        _logger = logger ?? NullLogger.Instance;
    }

    public FfprobeClient Probe => _probe;

    /// <summary>Vérifie que ffmpeg et ffprobe se lancent (sinon le Cut est désactivé).</summary>
    public async Task<bool> CheckToolsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var ffmpeg = await _runner.RunAsync(_tools.FfmpegPath, ["-hide_banner", "-version"], cancellationToken: cancellationToken).ConfigureAwait(false);
            var ffprobe = await _runner.RunAsync(_tools.FfprobePath, ["-hide_banner", "-version"], cancellationToken: cancellationToken).ConfigureAwait(false);
            return ffmpeg.Succeeded && ffprobe.Succeeded;
        }
        catch (InvalidOperationException ex)
        {
            _logger.Warn($"FFmpeg indisponible : {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Début réel d'un export en mode rapide : l'image clé au plus tard à <paramref name="start"/>.
    /// L'interface l'affiche avant l'export, avec la mention « Précision limitée aux images clés ».
    /// </summary>
    public async Task<TimeSpan?> FindFastModeStartAsync(string sourcePath, TimeSpan start, CancellationToken cancellationToken = default)
    {
        var probe = await _probe.ProbeAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        return await _probe.FindKeyframeAtOrBeforeAsync(sourcePath, start, probe.StartTime, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>NVENC est-il accepté par la carte ? Testé une fois par session, au premier export précis.</summary>
    public async Task<bool> IsNvencAvailableAsync(CancellationToken cancellationToken = default)
    {
        if (_nvencAvailable is { } known)
        {
            return known;
        }

        await _nvencGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_nvencAvailable is null)
            {
                try
                {
                    var result = await _runner.RunAsync(_tools.FfmpegPath, CutCommandBuilder.BuildNvencProbe(), cancellationToken: cancellationToken).ConfigureAwait(false);
                    _nvencAvailable = result.Succeeded;
                }
                catch (InvalidOperationException)
                {
                    _nvencAvailable = false;
                }

                _logger.Info($"NVENC {(_nvencAvailable == true ? "disponible" : "indisponible")} pour le mode précis.");
            }

            return _nvencAvailable.Value;
        }
        finally
        {
            _nvencGate.Release();
        }
    }

    /// <summary>Exporte le passage demandé. Ne lève pas d'exception : le résultat décrit l'échec éventuel.</summary>
    public async Task<CutResult> ExportAsync(CutRequest request, IProgress<CutProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? temporaryPath = null;
        var temporaryIsOurs = false;
        try
        {
            progress?.Report(new CutProgress(CutPhase.Preparing));
            var source = Path.GetFullPath(request.SourcePath);
            if (!File.Exists(source))
            {
                return CutResult.Failed("Fichier source introuvable.");
            }

            if (!MediaFormats.IsCuttable(source))
            {
                return CutResult.Failed("Le Cut ne s'applique qu'aux vidéos.");
            }

            if (request.Mode == CutMode.Precise && !CutCommandBuilder.SupportsPreciseMode(source))
            {
                return CutResult.Failed("Mode précis indisponible pour les fichiers WebM (H.264 interdit dans ce format) : utilisez le mode rapide.");
            }

            MediaProbe sourceProbe;
            try
            {
                sourceProbe = await _probe.ProbeAsync(source, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidDataException ex)
            {
                return CutResult.Failed($"Analyse du fichier impossible : {ex.Message}");
            }

            if (sourceProbe.VideoStreamCount == 0)
            {
                return CutResult.Failed("Le fichier ne contient pas de flux vidéo.");
            }

            var start = request.Start;
            var end = request.End;
            var rangeError = ValidateRange(ref end, start, sourceProbe.Duration);
            if (rangeError is not null)
            {
                return CutResult.Failed(rangeError);
            }

            // Début réel et encodeur.
            TimeSpan actualStart;
            string encoder;
            if (request.Mode == CutMode.Fast)
            {
                var keyframe = await _probe.FindKeyframeAtOrBeforeAsync(source, start, sourceProbe.StartTime, cancellationToken).ConfigureAwait(false);
                if (keyframe is null)
                {
                    _logger.Warn($"Cut rapide : aucune image clé trouvée avant {TimeFormat.Precise(start)}, début demandé conservé.");
                }

                actualStart = keyframe ?? start;
                encoder = CutCommandBuilder.CopyEncoder;
            }
            else
            {
                actualStart = start;
                encoder = request.Encoder == CutEncoderPreference.Auto && await IsNvencAvailableAsync(cancellationToken).ConfigureAwait(false)
                    ? CutCommandBuilder.NvencEncoder
                    : CutCommandBuilder.CpuEncoder;
            }

            var outputPath = CutNaming.GetAvailableOutputPath(source, File.Exists);
            temporaryPath = CutNaming.GetTemporaryPath(outputPath, File.Exists);
            temporaryIsOurs = true;
            _logger.Info($"Cut {request.Mode} {TimeFormat.Precise(start)} → {TimeFormat.Precise(end)} (début réel {TimeFormat.Precise(actualStart)}, {encoder}) : {source}");

            progress?.Report(new CutProgress(CutPhase.Exporting, 0));
            var exportDuration = end - actualStart;
            var run = await RunExportAsync(request.Mode, source, temporaryPath, actualStart, end, encoder, exportDuration, progress, cancellationToken).ConfigureAwait(false);

            if (!run.Succeeded && encoder == CutCommandBuilder.NvencEncoder && !IsAlreadyExists(run))
            {
                // NVENC accepté au test mais en échec sur ce fichier : nouvel essai au processeur.
                _logger.Warn($"NVENC en échec ({run.LastErrorLine}) : nouvel essai avec libx264.");
                TryDelete(temporaryPath);
                encoder = CutCommandBuilder.CpuEncoder;
                run = await RunExportAsync(request.Mode, source, temporaryPath, actualStart, end, encoder, exportDuration, progress, cancellationToken).ConfigureAwait(false);
            }

            if (!run.Succeeded)
            {
                if (IsAlreadyExists(run))
                {
                    // Un autre programme a créé ce nom entre-temps : ce fichier n'est pas le nôtre.
                    temporaryIsOurs = false;
                }

                var detail = string.IsNullOrWhiteSpace(run.LastErrorLine) ? $"code {run.ExitCode}" : run.LastErrorLine;
                return Fail($"FFmpeg a échoué : {detail}");
            }

            progress?.Report(new CutProgress(CutPhase.Verifying));
            var verification = await VerifyAsync(temporaryPath, sourceProbe, request.Mode, start, end, actualStart, cancellationToken).ConfigureAwait(false);
            if (verification.Error is not null)
            {
                return Fail(verification.Error);
            }

            progress?.Report(new CutProgress(CutPhase.Finalizing));
            var finalPath = MoveToFinalName(temporaryPath, source);
            temporaryIsOurs = false;
            var length = new FileInfo(finalPath).Length;
            _logger.Info($"Cut réussi et vérifié : {finalPath} ({length} octets, {TimeFormat.Precise(verification.Duration)})");

            return new CutResult
            {
                Success = true,
                OutputPath = finalPath,
                ActualStart = actualStart,
                VideoEncoder = encoder,
                Verified = new VerifiedCut(source, finalPath, length, verification.Duration, DateTime.UtcNow),
            };
        }
        catch (OperationCanceledException)
        {
            if (temporaryIsOurs)
            {
                TryDelete(temporaryPath);
            }

            _logger.Info("Cut annulé par l'utilisateur.");
            return CutResult.WasCancelled();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or System.Text.Json.JsonException)
        {
            _logger.Error("Cut en échec", ex);
            return Fail($"Export impossible : {ex.Message}");
        }

        CutResult Fail(string reason)
        {
            if (temporaryIsOurs)
            {
                TryDelete(temporaryPath);
            }

            _logger.Warn($"Cut en échec : {reason}");
            return CutResult.Failed(reason);
        }
    }

    private static string? ValidateRange(ref TimeSpan end, TimeSpan start, TimeSpan duration)
    {
        if (start < TimeSpan.Zero)
        {
            return "Le début doit être positif.";
        }

        if (end <= start)
        {
            return "Plage invalide : le début doit précéder la fin.";
        }

        if (duration > TimeSpan.Zero)
        {
            if (start >= duration)
            {
                return "Le début dépasse la durée du fichier.";
            }

            if (end > duration)
            {
                // Le lecteur et ffprobe peuvent différer de quelques centièmes : on borne à la durée réelle.
                if (end - duration > TimeSpan.FromSeconds(1))
                {
                    return "La fin dépasse la durée du fichier.";
                }

                end = duration;
            }
        }

        return end - start < MinimumSelection ? "Sélection trop courte (0,1 s au minimum)." : null;
    }

    private async Task<ProcessResult> RunExportAsync(
        CutMode mode,
        string source,
        string temporaryPath,
        TimeSpan actualStart,
        TimeSpan end,
        string encoder,
        TimeSpan exportDuration,
        IProgress<CutProgress>? progress,
        CancellationToken cancellationToken)
    {
        var args = mode == CutMode.Fast
            ? CutCommandBuilder.BuildFast(source, temporaryPath, actualStart, end)
            : CutCommandBuilder.BuildPrecise(source, temporaryPath, actualStart, end, encoder);

        var parser = new FfmpegProgressParser(exportDuration);
        return await _runner.RunAsync(
            _tools.FfmpegPath,
            args,
            line =>
            {
                if (parser.Feed(line) is { } update)
                {
                    progress?.Report(update);
                }
            },
            lowPriority: mode == CutMode.Precise,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<(string? Error, TimeSpan Duration)> VerifyAsync(
        string file,
        MediaProbe sourceProbe,
        CutMode mode,
        TimeSpan start,
        TimeSpan end,
        TimeSpan actualStart,
        CancellationToken cancellationToken)
    {
        var info = new FileInfo(file);
        if (!info.Exists || info.Length == 0)
        {
            return ("Le fichier produit est vide.", TimeSpan.Zero);
        }

        MediaProbe output;
        try
        {
            output = await _probe.ProbeAsync(file, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            return ($"Le fichier produit est illisible : {ex.Message}", TimeSpan.Zero);
        }

        if (output.VideoStreamCount < 1)
        {
            return ("Le fichier produit ne contient pas de flux vidéo.", output.Duration);
        }

        if (output.AudioStreamCount != sourceProbe.AudioStreamCount)
        {
            return ($"Le fichier produit contient {output.AudioStreamCount} piste(s) audio au lieu de {sourceProbe.AudioStreamCount}.", output.Duration);
        }

        var selection = end - start;
        var tolerance = mode == CutMode.Precise ? PreciseTolerance : (start - actualStart) + FastTolerance;
        var gap = (output.Duration - selection).Duration();
        if (gap > tolerance)
        {
            return ($"Durée du fichier produit ({TimeFormat.Precise(output.Duration)}) différente de la sélection ({TimeFormat.Precise(selection)}).", output.Duration);
        }

        var decode = await _runner.RunAsync(_tools.FfmpegPath, CutCommandBuilder.BuildDecodeTest(file), cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!decode.Succeeded)
        {
            return ($"Le décodage d'essai complet du fichier produit a échoué : {decode.LastErrorLine}", output.Duration);
        }

        return (null, output.Duration);
    }

    /// <summary>Renomme le fichier temporaire en nom final libre, sans jamais écraser un fichier existant.</summary>
    private static string MoveToFinalName(string temporaryPath, string source)
    {
        for (var attempt = 0; ; attempt++)
        {
            // Revérifié juste avant le renommage : un fichier a pu apparaître pendant l'export.
            var finalPath = CutNaming.GetAvailableOutputPath(source, File.Exists);
            try
            {
                File.Move(temporaryPath, finalPath, overwrite: false);
                return finalPath;
            }
            catch (IOException) when (attempt < 10 && File.Exists(finalPath) && File.Exists(temporaryPath))
            {
                // Course perdue : on prend le nom libre suivant.
            }
        }
    }

    private static bool IsAlreadyExists(ProcessResult result) =>
        result.StandardError.Contains("already exists", StringComparison.OrdinalIgnoreCase);

    private void TryDelete(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // FFmpeg vient d'être arrêté et peut tenir encore le fichier un instant.
                Thread.Sleep(100);
                if (attempt == 4)
                {
                    _logger.Warn($"Fichier temporaire non supprimé ({path}) : {ex.Message}");
                }
            }
        }
    }

    public void Dispose() => _nvencGate.Dispose();
}
