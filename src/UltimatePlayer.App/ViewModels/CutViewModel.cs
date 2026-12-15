using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltimatePlayer.App.Infrastructure;
using UltimatePlayer.Core.Cut;
using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Core.Media;
using UltimatePlayer.Core.Playback;
using UltimatePlayer.Core.Playlist;
using UltimatePlayer.Core.Settings;

namespace UltimatePlayer.App.ViewModels;

/// <summary>
/// Mode Cut : sélection d'un passage, aperçu, export en arrière-plan (mode rapide ou précis), puis
/// proposition — jamais automatique — de supprimer l'original.
/// </summary>
public sealed partial class CutViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan MinimumSelection = TimeSpan.FromMilliseconds(100);

    private readonly PlayerViewModel _player;
    private readonly IAppLogger _logger;
    private readonly CutService? _service;
    private readonly OriginalDeletionService _deletion;
    private readonly DispatcherDelayTimer _keyframeTimer = new();
    private CancellationTokenSource? _exportCancellation;
    private CancellationTokenSource? _keyframeCancellation;
    private TimeSpan _start;
    private TimeSpan _end;
    private bool _previewActive;
    private bool _toolsChecked;

    public CutViewModel(PlayerViewModel player, FfmpegTools? tools, IAppLogger logger)
    {
        _player = player;
        _logger = logger;
        _deletion = new OriginalDeletionService(logger: logger);
        if (tools is not null)
        {
            _service = new CutService(tools, logger: logger);
            _ = CheckToolsAsync();
        }
        else
        {
            _unavailableReason = "FFmpeg est introuvable (dossier tools de l'application) : le Cut est désactivé.";
            _logger.Warn("FFmpeg introuvable : Cut désactivé.");
        }
    }

    /// <summary>Raison pour laquelle le Cut n'est pas disponible (null s'il l'est).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsToolAvailable))]
    private string? _unavailableReason;

    public bool IsToolAvailable => _service is not null && UnavailableReason is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBackgroundExportVisible))]
    private bool _isOpen;

    /// <summary>Export en cours alors que le panneau est fermé : une pastille de progression reste affichée.</summary>
    public bool IsBackgroundExportVisible => IsExporting && !IsOpen;

    public bool IsPreciseInfoVisible => IsPreciseMode || !IsPreciseAvailable;

    [ObservableProperty]
    private string? _sourcePath;

    [ObservableProperty]
    private string _sourceName = string.Empty;

    [ObservableProperty]
    private double _durationSeconds;

    [ObservableProperty]
    private double _startSeconds;

    [ObservableProperty]
    private double _endSeconds;

    [ObservableProperty]
    private string _startText = "0:00:00.000";

    [ObservableProperty]
    private string _endText = "0:00:00.000";

    [ObservableProperty]
    private string _selectionText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFastMode), nameof(IsPreciseMode), nameof(IsPreciseInfoVisible))]
    private CutMode _mode = CutMode.Fast;

    public bool IsFastMode
    {
        get => Mode == CutMode.Fast;
        set
        {
            if (value)
            {
                Mode = CutMode.Fast;
            }
        }
    }

    public bool IsPreciseMode
    {
        get => Mode == CutMode.Precise;
        set
        {
            if (value)
            {
                Mode = CutMode.Precise;
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreciseInfoVisible))]
    private bool _isPreciseAvailable = true;

    [ObservableProperty]
    private string _fastStartText = string.Empty;

    [ObservableProperty]
    private string _preciseInfoText = "Réencodage H.264 haute qualité, coupe à l'image près. Plus long. HDR non garanti.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExport), nameof(IsBackgroundExportVisible))]
    private bool _isExporting;

    [ObservableProperty]
    private double _progressFraction;

    [ObservableProperty]
    private bool _isProgressIndeterminate = true;

    [ObservableProperty]
    private string _progressText = string.Empty;

    [ObservableProperty]
    private string _remainingText = string.Empty;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _statusIsError;

    public bool CanExport => !IsExporting && IsToolAvailable && SourcePath is not null && _end - _start >= MinimumSelection;

    /// <summary>Le fichier courant peut être découpé (vidéo lisible, outils présents, aucun export en cours).</summary>
    public bool CanOpenFor(string? path) => IsToolAvailable && path is not null && MediaFormats.IsCuttable(path);

    private async Task CheckToolsAsync()
    {
        if (_service is null || _toolsChecked)
        {
            return;
        }

        _toolsChecked = true;
        try
        {
            // Après le démarrage : ne concurrence pas l'ouverture du premier fichier.
            await Task.Delay(TimeSpan.FromSeconds(3));
            if (!await _service.CheckToolsAsync())
            {
                UnavailableReason = "FFmpeg ou ffprobe ne démarre pas : le Cut est désactivé.";
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Vérification de FFmpeg impossible", ex);
            UnavailableReason = "FFmpeg ou ffprobe ne démarre pas : le Cut est désactivé.";
        }
    }

    /// <summary>Ouvre le mode Cut sur le fichier courant.</summary>
    public void Open()
    {
        var path = _player.Playlist.Current?.Path;
        if (!IsToolAvailable)
        {
            _player.ShowToast(UnavailableReason ?? "Cut indisponible.", 4);
            return;
        }

        if (path is null || !MediaFormats.IsCuttable(path) || !_player.IsMediaMode || _player.IsAudioMode)
        {
            _player.ShowToast("Le Cut s'applique aux vidéos.", 3);
            return;
        }

        if (_player.HasError || _player.CurrentDuration <= TimeSpan.Zero)
        {
            _player.ShowToast("Le Cut est disponible une fois la vidéo lue (durée connue).", 3);
            return;
        }

        if (!PathComparison.AreSame(SourcePath, path))
        {
            SourcePath = path;
            SourceName = Path.GetFileName(path);
            DurationSeconds = _player.CurrentDuration.TotalSeconds;
            IsPreciseAvailable = CutCommandBuilder.SupportsPreciseMode(path);
            if (!IsPreciseAvailable)
            {
                Mode = CutMode.Fast;
            }

            if (!IsExporting)
            {
                StatusMessage = null;
            }

            SetRange(TimeSpan.Zero, _player.CurrentDuration);
        }

        PreciseInfoText = IsPreciseAvailable
            ? "Réencodage H.264 haute qualité, coupe à l'image près. Plus long. HDR non garanti."
            : "Mode précis indisponible pour les fichiers WebM (le H.264 n'y est pas autorisé).";
        IsOpen = true;
        _player.UpdatePins();
        ExportCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    public void Close()
    {
        StopPreview();
        IsOpen = false;
        _player.UpdatePins();
    }

    /// <summary>Navigation vers un autre fichier : la sélection appartenait au fichier précédent.</summary>
    internal void OnCurrentFileChanging()
    {
        StopPreview();
        if (IsOpen)
        {
            IsOpen = false;
            _player.UpdatePins();
        }

        if (!IsExporting)
        {
            SourcePath = null;
        }
    }

    internal void OnDurationChanged()
    {
        if (IsOpen && PathComparison.AreSame(SourcePath, _player.Playlist.Current?.Path) && _player.CurrentDuration > TimeSpan.Zero)
        {
            DurationSeconds = _player.CurrentDuration.TotalSeconds;
        }
    }

    internal void OnPositionChanged(TimeSpan position)
    {
        if (_previewActive && position >= _end)
        {
            _previewActive = false;
            _player.PauseAt(_end);
        }
    }

    internal void OnPlaybackStateChanged()
    {
        if (_previewActive && !_player.IsPlaying && _player.Engine.State is not Media.MediaState.Opening)
        {
            _previewActive = false;
        }
    }

    [RelayCommand]
    public void SetStartToCurrent()
    {
        if (!IsOpen)
        {
            return;
        }

        var position = _player.CurrentPosition;
        var end = position >= _end - MinimumSelection ? Max(position + MinimumSelection, _end) : _end;
        SetRange(position, Min(end, Duration));
    }

    [RelayCommand]
    public void SetEndToCurrent()
    {
        if (!IsOpen)
        {
            return;
        }

        var position = _player.CurrentPosition;
        var start = position <= _start + MinimumSelection ? Min(position - MinimumSelection, _start) : _start;
        SetRange(Max(start, TimeSpan.Zero), position);
    }

    /// <summary>Joue la sélection puis met en pause à la fin.</summary>
    [RelayCommand]
    private void Preview()
    {
        if (!IsOpen)
        {
            return;
        }

        _player.SeekTo(_start);
        _player.Play();
        _previewActive = true;
    }

    internal void StopPreview() => _previewActive = false;

    /// <summary>Validation d'un champ de temps (Entrée ou sortie du champ).</summary>
    [RelayCommand]
    private void CommitStartText()
    {
        if (TimeFormat.TryParsePrecise(StartText, out var start) && start >= TimeSpan.Zero && start <= _end - MinimumSelection)
        {
            SetRange(start, _end);
        }
        else
        {
            ShowStatus("Début invalide : format h:mm:ss.mmm, avant la fin.", isError: true);
            StartText = TimeFormat.Precise(_start);
        }
    }

    [RelayCommand]
    private void CommitEndText()
    {
        if (TimeFormat.TryParsePrecise(EndText, out var end) && end <= Duration && end >= _start + MinimumSelection)
        {
            SetRange(_start, end);
        }
        else
        {
            ShowStatus("Fin invalide : format h:mm:ss.mmm, après le début et avant la fin de la vidéo.", isError: true);
            EndText = TimeFormat.Precise(_end);
        }
    }

    /// <summary>Glissement des poignées de la frise (secondes).</summary>
    partial void OnStartSecondsChanged(double value)
    {
        var start = TimeSpan.FromSeconds(value);
        if (Math.Abs((start - _start).TotalMilliseconds) >= 0.5)
        {
            SetRange(start, _end, fromTimeline: true);
        }
    }

    partial void OnEndSecondsChanged(double value)
    {
        var end = TimeSpan.FromSeconds(value);
        if (Math.Abs((end - _end).TotalMilliseconds) >= 0.5)
        {
            SetRange(_start, end, fromTimeline: true);
        }
    }

    partial void OnModeChanged(CutMode value)
    {
        if (value == CutMode.Precise && !IsPreciseAvailable)
        {
            Mode = CutMode.Fast;
            return;
        }

        ScheduleKeyframeLookup();
    }

    private TimeSpan Duration => TimeSpan.FromSeconds(DurationSeconds);

    private void SetRange(TimeSpan start, TimeSpan end, bool fromTimeline = false)
    {
        var duration = Duration;
        start = Clamp(start, TimeSpan.Zero, duration);
        end = Clamp(end, TimeSpan.Zero, duration);
        if (end - start < MinimumSelection)
        {
            if (fromTimeline)
            {
                // Les poignées ne se croisent pas : on garde l'écart minimal.
                if (start != _start)
                {
                    start = Max(TimeSpan.Zero, end - MinimumSelection);
                }
                else
                {
                    end = Min(duration, start + MinimumSelection);
                }
            }
            else
            {
                end = Min(duration, start + MinimumSelection);
            }
        }

        _start = start;
        _end = end;
        StartSeconds = start.TotalSeconds;
        EndSeconds = end.TotalSeconds;
        StartText = TimeFormat.Precise(start);
        EndText = TimeFormat.Precise(end);
        SelectionText = $"Durée de la sélection : {TimeFormat.Precise(end - start)}";
        OnPropertyChanged(nameof(CanExport));
        ExportCommand.NotifyCanExecuteChanged();
        ScheduleKeyframeLookup();
    }

    private void ScheduleKeyframeLookup()
    {
        _keyframeCancellation?.Cancel();
        if (Mode != CutMode.Fast || SourcePath is null || _service is null)
        {
            FastStartText = string.Empty;
            return;
        }

        FastStartText = "Recherche de l'image clé…";
        _keyframeTimer.Start(TimeSpan.FromMilliseconds(300), () => _ = LookupKeyframeAsync());
    }

    private async Task LookupKeyframeAsync()
    {
        if (_service is null || SourcePath is not { } source)
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        _keyframeCancellation = cancellation;
        var start = _start;
        try
        {
            var actual = await _service.FindFastModeStartAsync(source, start, cancellation.Token);
            if (cancellation.IsCancellationRequested)
            {
                return;
            }

            FastStartText = actual is { } a
                ? $"Début réel : {TimeFormat.Precise(a)} — précision limitée aux images clés."
                : "Précision limitée aux images clés (début réel inconnu).";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.Warn($"Recherche d'image clé impossible : {ex.Message}");
            FastStartText = "Précision limitée aux images clés.";
        }
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (_service is null || SourcePath is not { } source || IsExporting)
        {
            return;
        }

        StopPreview();
        var encoder = _player.Settings.Current.PreciseEncoder == PreciseEncoder.Cpu ? CutEncoderPreference.Cpu : CutEncoderPreference.Auto;
        var request = new CutRequest(source, _start, _end, Mode, encoder);
        var cancellation = new CancellationTokenSource();
        _exportCancellation = cancellation;
        IsExporting = true;
        ExportCommand.NotifyCanExecuteChanged();
        StatusMessage = null;
        ProgressFraction = 0;
        IsProgressIndeterminate = true;
        ProgressText = "Préparation…";
        RemainingText = request.Mode == CutMode.Fast ? "quelques secondes" : string.Empty;
        _player.UpdatePins();
        _logger.Info($"Cut {request.Mode} demandé : {source} [{TimeFormat.Precise(request.Start)} → {TimeFormat.Precise(request.End)}]");

        CutResult result;
        try
        {
            var progress = new Progress<CutProgress>(OnProgress);
            result = await _service.ExportAsync(request, progress, cancellation.Token);
        }
        catch (Exception ex)
        {
            _logger.Error("Cut : erreur inattendue", ex);
            result = CutResult.Failed("Erreur inattendue pendant l'export : l'original est intact.");
        }
        finally
        {
            IsExporting = false;
            _exportCancellation = null;
            cancellation.Dispose();
            ExportCommand.NotifyCanExecuteChanged();
            _player.UpdatePins();
        }

        if (result.Cancelled)
        {
            ShowStatus(result.FailureReason ?? "Export annulé : l'original est intact.", isError: false);
            return;
        }

        if (!result.Success || result.OutputPath is null)
        {
            ShowStatus(result.FailureReason ?? "L'export a échoué : l'original est intact.", isError: true);
            return;
        }

        var clipName = Path.GetFileName(result.OutputPath);
        var details = result.ActualStart is { } actual && request.Mode == CutMode.Fast
            ? $" (début réel {TimeFormat.Precise(actual)})"
            : string.Empty;
        ShowStatus($"Clip enregistré : {clipName}{details}.", isError: false);
        _player.RefreshFile(result.OutputPath);
        await OfferOriginalDeletionAsync(result);
    }

    private void OnProgress(CutProgress progress)
    {
        switch (progress.Phase)
        {
            case CutPhase.Preparing:
                ProgressText = "Préparation…";
                IsProgressIndeterminate = true;
                break;
            case CutPhase.Exporting:
                if (progress.Fraction is { } fraction)
                {
                    IsProgressIndeterminate = false;
                    ProgressFraction = fraction;
                    ProgressText = $"Export en cours… {fraction * 100:0} %";
                }
                else
                {
                    IsProgressIndeterminate = true;
                    ProgressText = "Export en cours…";
                }

                if (Mode == CutMode.Fast)
                {
                    RemainingText = "quelques secondes";
                }
                else if (progress.Remaining is { } remaining)
                {
                    RemainingText = FormatRemaining(remaining);
                }

                break;
            case CutPhase.Verifying:
                IsProgressIndeterminate = true;
                ProgressText = "Vérification du clip…";
                RemainingText = string.Empty;
                break;
            case CutPhase.Finalizing:
                IsProgressIndeterminate = true;
                ProgressText = "Finalisation…";
                RemainingText = string.Empty;
                break;
        }
    }

    private static string FormatRemaining(TimeSpan remaining)
    {
        if (remaining < TimeSpan.FromSeconds(10))
        {
            return "quelques secondes";
        }

        if (remaining < TimeSpan.FromMinutes(1))
        {
            return $"environ {Math.Ceiling(remaining.TotalSeconds / 5) * 5:0} s restantes";
        }

        return $"environ {(int)remaining.TotalMinutes} min {remaining.Seconds:00} s restantes";
    }

    [RelayCommand]
    private void CancelExport() => _exportCancellation?.Cancel();

    /// <summary>Annule l'export en cours (fermeture de l'application) ; le fichier temporaire est supprimé par le service.</summary>
    internal void CancelForShutdown() => _exportCancellation?.Cancel();

    /// <summary>
    /// Après un Cut vérifié uniquement : la boîte de dialogue propose de supprimer l'original. « Non » est le choix
    /// par défaut (Entrée, Espace, Échap, fermeture). Aucune suppression sans clic explicite sur « Oui ».
    /// </summary>
    private async Task OfferOriginalDeletionAsync(CutResult result)
    {
        if (!OriginalDeletionService.CanOfferDeletion(result) || result.Verified is not { } verified)
        {
            return;
        }

        var confirmed = _player.Dialogs.ConfirmDeleteOriginal(Path.GetFileName(verified.OutputPath), Path.GetFileName(verified.SourcePath));
        if (!confirmed)
        {
            _logger.Info("Suppression de l'original refusée : les deux fichiers sont conservés.");
            return;
        }

        _logger.Info($"Suppression de l'original confirmée par l'utilisateur : {verified.SourcePath}");
        DeletionResult deletion;
        try
        {
            deletion = await _deletion.DeleteOriginalAsync(
                result,
                () => _player.ReleaseOriginalForDeletionAsync(verified.SourcePath, verified.OutputPath));
        }
        catch (Exception ex)
        {
            _logger.Error("Suppression de l'original : erreur inattendue", ex);
            deletion = new DeletionResult(DeletionOutcome.Failed, "Erreur inattendue : les deux fichiers sont conservés.");
        }

        _player.OnOriginalDeletionFinished(verified.SourcePath, deletion.Deleted || deletion.Outcome == DeletionOutcome.AlreadyGone);
        if (deletion.Deleted)
        {
            ShowStatus($"Original supprimé. Seul le clip découpé est conservé : {Path.GetFileName(verified.OutputPath)}.", isError: false);
            _player.ShowToast("Original supprimé : seul le clip découpé est conservé.", 4);
        }
        else if (deletion.Outcome == DeletionOutcome.AlreadyGone)
        {
            ShowStatus("L'original n'existait plus : seul le clip découpé est présent.", isError: false);
        }
        else
        {
            var reason = deletion.Reason ?? "Suppression impossible : les deux fichiers sont conservés.";
            ShowStatus(reason, isError: true);
            _player.Dialogs.ShowMessage("Suppression impossible", reason);
        }
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusMessage = message;
        StatusIsError = isError;
        if (!IsOpen)
        {
            _player.ShowToast(message, isError ? 6 : 4);
        }
    }

    private static TimeSpan Clamp(TimeSpan value, TimeSpan min, TimeSpan max) => value < min ? min : value > max ? max : value;

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    public void Dispose()
    {
        _exportCancellation?.Cancel();
        _keyframeCancellation?.Cancel();
        _keyframeTimer.Dispose();
        _service?.Dispose();
    }
}
