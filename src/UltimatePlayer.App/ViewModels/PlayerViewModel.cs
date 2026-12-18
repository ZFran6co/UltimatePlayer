using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltimatePlayer.App.Infrastructure;
using UltimatePlayer.Core;
using UltimatePlayer.Core.Cut;
using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Core.Folders;
using UltimatePlayer.Core.Media;
using UltimatePlayer.Core.Playback;
using UltimatePlayer.Core.Playlist;
using UltimatePlayer.Media;
using UltimatePlayer.Media.Images;
using UltimatePlayer.Windows;

namespace UltimatePlayer.App.ViewModels;

/// <summary>Ce qui est affiché : rien, une vidéo (ou un GIF animé), un audio ou une photo.</summary>
public enum DisplayMode
{
    Empty,
    Video,
    Audio,
    Photo,
}

/// <summary>
/// Modèle de vue du lecteur : liste temporaire du dossier, navigation, lecture, photos, réglages.
/// Tout s'exécute sur le thread d'interface ; les opérations lentes (analyse du dossier, décodage des photos,
/// appels au moteur natif) sont faites ailleurs et ne bloquent jamais l'interface.
/// </summary>
public sealed partial class PlayerViewModel : ObservableObject, IPlaybackSpeedTarget, IDisposable
{
    private static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(10);

    /// <summary>ULTIMATEPLAYER_PERF_LOG=1 active le journal de performance sans toucher aux réglages (test de fumée).</summary>
    private static readonly bool PerfLogForced = Environment.GetEnvironmentVariable("ULTIMATEPLAYER_PERF_LOG") == "1";

    private readonly IMediaEngine _engine;
    private readonly SettingsService _settings;
    private readonly IAppLogger _logger;
    private readonly PerformanceTracker _perf;
    private readonly IDialogService _dialogs;
    private readonly Dispatcher _dispatcher;
    private readonly ImagePreloader _images = new();
    private readonly MediaPlaylist _playlist;
    private readonly ControlsAutoHide _autoHide;
    private bool? _appliedMute;
    private readonly HoldToSpeedController _hold;
    private readonly NavigationCoalescer<PlaylistItem> _coalescer;
    private readonly DispatcherDelayTimer _toastTimer = new();
    private readonly DispatcherDelayTimer _volumeTimer = new();
    private readonly List<FolderChange> _pendingChanges = [];

    private CancellationTokenSource? _scanCancellation;
    private FolderWatcher? _watcher;
    private bool _videoAttached;
    private PendingOpen? _pendingOpen;
    private static readonly TimeSpan FirstFrameDeadline = TimeSpan.FromSeconds(15);
    private DispatcherDelayTimer? _firstFrameWatchdog;
    private bool _firstFrameSeen;
    private bool _engineFailed;
    private bool _softwareForCurrent;
    private TimeSpan _lastPosition;
    private string _openOrigin = "ouverture";
    private string? _pathBeingDeleted;
    private bool _disposed;

    public PlayerViewModel(IMediaEngine engine, SettingsService settings, IAppLogger logger, PerformanceTracker perf, IDialogService dialogs, FfmpegTools? ffmpeg)
    {
        _engine = engine;
        _settings = settings;
        _logger = logger;
        _perf = perf;
        _dialogs = dialogs;
        _dispatcher = Dispatcher.CurrentDispatcher;

        var s = settings.Current;
        _playlist = new MediaPlaylist(s.SortOrder) { LoopFolder = s.LoopFolder };
        _playlist.SetShuffle(s.Shuffle);
        _volume = s.Volume;
        _loopClip = s.LoopClip;
        _shuffle = s.Shuffle;
        _autoPlayNext = s.AutoPlayNext;
        _loopFolder = s.LoopFolder;
        _sortOrder = s.SortOrder;
        _theme = s.Theme;
        _decoding = s.Decoding;
        _engineChoice = s.Engine;
        _preciseEncoder = s.PreciseEncoder;
        _showSeekButtons = s.ShowSeekButtons;
        _fitWindowToVideo = s.FitWindowToVideo;
        _showNavigationButtons = s.ShowNavigationButtons;
        _persistentSpeedBadge = s.PersistentSpeedBadge;
        _hideDelaySeconds = s.ControlsHideDelaySeconds;
        _performanceLog = s.PerformanceLog;
        _perf.Enabled = s.PerformanceLog || PerfLogForced;
        _engine.LogTimings = _perf.Enabled;
        _engine.ResyncOnRateChange = s.SpeedChangeResync;

        _autoHide = new ControlsAutoHide(new DispatcherDelayTimer(), TimeSpan.FromSeconds(s.ControlsHideDelaySeconds));
        _autoHide.VisibilityChanged += (_, _) =>
        {
            ControlsVisible = _autoHide.IsVisible;
            IsHudHiddenByUser = _autoHide.IsHiddenByUser;
        };
        _hold = new HoldToSpeedController(this, new DispatcherDelayTimer(DispatcherPriority.Input));
        _hold.ShortClick += (_, _) => TogglePlayPause();
        _hold.DoubleClick += (_, _) => ToggleFullscreen();
        _hold.BoostStarted += (_, _) => IsBoosting = true;
        _hold.BoostEnded += (_, _) => IsBoosting = false;
        _hold.Swiped += (_, direction) => Navigate(direction == SwipeDirection.Next ? +1 : -1, "glissement");
        _hold.Panned += (_, delta) => PanVideo(delta.X, delta.Y);
        _coalescer = new NavigationCoalescer<PlaylistItem>(new DispatcherDelayTimer(DispatcherPriority.Input), OpenCoalesced);

        _engine.StateChanged += OnEngineStateChanged;
        _engine.PositionChanged += OnEnginePositionChanged;
        _engine.DurationChanged += OnEngineDurationChanged;
        _engine.FirstFrame += OnEngineFirstFrame;
        _engine.VideoGeometryChanged += OnEngineVideoGeometryChanged;
        _engine.EndReached += OnEngineEndReached;
        _engine.Error += OnEngineError;

        Cut = new CutViewModel(this, ffmpeg, logger);
        Cut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CutViewModel.IsToolAvailable) or nameof(CutViewModel.UnavailableReason))
            {
                OnPropertyChanged(nameof(CanCut));
            }
        };
        AppVersion = GetDisplayVersion();

        if (settings.RecoveredFromCorruption)
        {
            ShowToast("Réglages illisibles : valeurs par défaut restaurées (copie conservée dans settings.json.bak).", 6);
        }

        _ = WatchEngineInitializationAsync();
        UpdatePins();
        AnnounceCompletedUpdate();
    }

    /// <summary>Plein écran demandé (double-clic, touche F, bouton) : la fenêtre bascule.</summary>
    public event EventHandler? FullscreenToggleRequested;


    public CutViewModel Cut { get; }

    public IMediaEngine Engine => _engine;

    public string AppVersion { get; }

    /// <summary>Moteur de lecture en service (« mpv » ou « LibVLC »).</summary>
    public string EngineName => _engine.Name;

    /// <summary>Moteur demandé dans les réglages (pris en compte au lancement suivant).</summary>
    [ObservableProperty]
    private Core.Settings.PlaybackEngine _engineChoice;

    partial void OnEngineChoiceChanged(Core.Settings.PlaybackEngine value) => _settings.Update(s => s.Engine = value);

    public string LogFolder => AppPaths.LogDirectory;

    internal MediaPlaylist Playlist => _playlist;

    internal SettingsService Settings => _settings;

    internal IDialogService Dialogs => _dialogs;

    // ----- État affiché -----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVideoMode), nameof(IsAudioMode), nameof(IsPhotoMode), nameof(IsEmpty), nameof(IsMediaMode), nameof(IsVideoSurfaceVisible))]
    [NotifyPropertyChangedFor(nameof(IsSpeedBadgeVisible), nameof(IsPersistentBadgeVisible), nameof(CanCut))]
    private DisplayMode _mode = DisplayMode.Empty;

    public bool IsVideoMode => Mode == DisplayMode.Video;

    public bool IsAudioMode => Mode == DisplayMode.Audio;

    public bool IsPhotoMode => Mode == DisplayMode.Photo;

    public bool IsEmpty => Mode == DisplayMode.Empty;

    /// <summary>Vidéo, audio ou GIF animé : la barre de lecture est affichée.</summary>
    public bool IsMediaMode => Mode is DisplayMode.Video or DisplayMode.Audio;

    /// <summary>La surface vidéo native est masquée en mode photo (la photo est dessinée par WPF à sa place).</summary>
    public bool IsVideoSurfaceVisible => Mode != DisplayMode.Photo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    private string _title = "Ultimate Player";

    public string WindowTitle => _playlist.Current is null ? "Ultimate Player" : $"{Title} — Ultimate Player";

    [ObservableProperty]
    private string _positionLabel = string.Empty;

    [ObservableProperty]
    private bool _canGoNext;

    [ObservableProperty]
    private bool _canGoPrevious;

    [ObservableProperty]
    private bool _isPlaying;

    [ObservableProperty]
    private double _positionSeconds;

    [ObservableProperty]
    private double _durationSeconds;

    [ObservableProperty]
    private string _elapsedText = "0:00";

    [ObservableProperty]
    private string _durationText = "0:00";

    [ObservableProperty]
    private bool _canSeek;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumePercentText))]
    private int _volume;

    /// <summary>Volume affiché à côté de la barre : « 80 % ».</summary>
    public string VolumePercentText => $"{Volume} %";

    [ObservableProperty]
    private bool _isMuted;

    /// <summary>Vitesse effective du lecteur (2x pendant un maintien du clic).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpeedText), nameof(SpeedButtonText), nameof(IsSpeedBadgeVisible), nameof(IsPersistentBadgeVisible))]
    private double _speed = PlaybackSpeeds.Normal;

    /// <summary>Bouton de vitesse de la barre de lecture : la vitesse réellement active (« x1 », « x2 » pendant le maintien).</summary>
    public string SpeedButtonText => PlaybackSpeeds.FormatButton(Speed);

    /// <summary>Vitesse choisie par l'utilisateur (celle qui sera rétablie après un maintien).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedSpeedText))]
    private double _selectedSpeed = PlaybackSpeeds.Normal;

    public string SelectedSpeedText => PlaybackSpeeds.IsNormal(SelectedSpeed) ? "Normale" : PlaybackSpeeds.Format(SelectedSpeed);

    public string SpeedText => PlaybackSpeeds.Format(Speed);

    public bool IsSpeedBadgeVisible => IsMediaMode && !HasError && !PlaybackSpeeds.IsNormal(Speed) && !IsBoosting;

    /// <summary>Petit badge qui reste visible quand les contrôles sont masqués et que la vitesse n'est pas 1x.</summary>
    public bool IsPersistentBadgeVisible => IsSpeedBadgeVisible && PersistentSpeedBadge && !ControlsVisible && !IsHudHiddenByUser;

    /// <summary>
    /// Clic droit : tout le HUD est masqué (contrôles, flèches, badges, messages) jusqu'au prochain vrai mouvement de souris.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPersistentBadgeVisible))]
    private bool _isHudHiddenByUser;

    public IReadOnlyList<SpeedOption> SpeedOptions { get; } = [.. PlaybackSpeeds.All.Select(v => new SpeedOption(v) { IsSelected = PlaybackSpeeds.IsNormal(v) })];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSpeedBadgeVisible), nameof(IsPersistentBadgeVisible))]
    private bool _isBoosting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPersistentBadgeVisible))]
    private bool _controlsVisible = true;

    [ObservableProperty]
    private bool _isFullscreen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCut))]
    private bool _hasError;

    [ObservableProperty]
    private string _errorTitle = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _canRetrySoftware;

    [ObservableProperty]
    private string? _toastText;

    [ObservableProperty]
    private bool _isToastVisible;

    [ObservableProperty]
    private string _volumeIndicatorText = string.Empty;

    [ObservableProperty]
    private bool _isVolumeIndicatorVisible;

    [ObservableProperty]
    private bool _isQuickMenuOpen;

    [ObservableProperty]
    private bool _isSpeedMenuOpen;

    [ObservableProperty]
    private bool _isSettingsOpen;

    public IReadOnlyList<double> Speeds => PlaybackSpeeds.All;

    // ----- Ouverture -----

    /// <summary>Ouvre un fichier (Explorateur, glisser-déposer, seconde instance) : la liste du dossier est construite.</summary>
    public void OpenPath(string path, string origin)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException)
        {
            ShowError("Chemin invalide", path, retry: false);
            return;
        }

        CloseMenus();
        if (!File.Exists(fullPath))
        {
            _logger.Warn($"Fichier introuvable : {fullPath}");
            ShowError("Fichier introuvable", $"« {Path.GetFileName(fullPath)} » n'existe plus ou n'est pas accessible.", retry: false);
            return;
        }

        if (MediaFormats.GetKind(fullPath) == MediaKind.Unsupported)
        {
            ShowError("Format non pris en charge", $"Ultimate Player n'ouvre pas les fichiers « {Path.GetExtension(fullPath)} ».", retry: false);
            return;
        }

        _openOrigin = origin;
        var folder = Path.GetDirectoryName(fullPath);
        if (_playlist.IsLoaded && PathComparison.Comparer.Equals(_playlist.FolderPath, folder) && _playlist.GoTo(fullPath))
        {
            ShowCurrent(immediate: true);
            return;
        }

        _playlist.Start(fullPath, SafeLastWrite(fullPath));
        ShowCurrent(immediate: true);
        if (folder is not null)
        {
            _ = LoadFolderAsync(folder, fullPath);
        }
    }

    /// <summary>La surface vidéo native existe : la vidéo peut y être dirigée.</summary>
    public void AttachVideoOutput(IntPtr handle)
    {
        _engine.AttachVideoOutput(handle);
        _videoAttached = true;
        if (_pendingOpen is { } pending)
        {
            _pendingOpen = null;
            if (PathComparison.AreSame(_playlist.Current?.Path, pending.Item.Path))
            {
                OpenMedia(pending.Item, pending.Animation, pending.Start);
            }
        }
    }

    private async Task WatchEngineInitializationAsync()
    {
        try
        {
            await _engine.InitializeAsync();
        }
        catch (Exception ex)
        {
            _engineFailed = true;
            _logger.Error("Moteur de lecture indisponible", ex);
            if (IsMediaMode)
            {
                ShowEngineFailure();
            }
        }
    }

    private void ShowEngineFailure() =>
        ShowError("Le moteur de lecture n'a pas pu démarrer", $"Le moteur {_engine.Name} est absent ou endommagé : réinstallez Ultimate Player, ou choisissez l'autre moteur dans les réglages. Les photos restent consultables.", retry: false);

    private async Task LoadFolderAsync(string folder, string openedFile)
    {
        _scanCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        _pendingChanges.Clear();
        StartWatcher(folder);
        var stopwatch = Stopwatch.StartNew();
        FolderScanResult result;
        try
        {
            result = await Task.Run(() => FolderScanner.Scan(folder, openedFile, cancellation.Token), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cancellation.IsCancellationRequested || !ReferenceEquals(_scanCancellation, cancellation))
        {
            return;
        }

        if (!result.Succeeded)
        {
            _logger.Warn($"Analyse du dossier impossible ({result.Error}) : {folder}");
            ShowToast(result.Error ?? "Dossier inaccessible.", 6);
            return;
        }

        _playlist.Load(result.Entries);
        _perf.Record($"Analyse du dossier ({_playlist.Count} fichiers)", stopwatch.Elapsed);
        if (_pendingChanges.Count > 0)
        {
            var changes = _pendingChanges.ToList();
            _pendingChanges.Clear();
            ApplyFolderChanges(changes);
        }

        UpdateHeader();
        UpdateNavigation();
        PrepareNeighbors();
    }

    private void StartWatcher(string folder)
    {
        _watcher?.Dispose();
        _watcher = null;
        try
        {
            var watcher = new FolderWatcher(folder);
            watcher.ChangesDetected += (_, changes) => _dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(_watcher, watcher))
                {
                    ApplyFolderChanges(changes);
                }
            });
            watcher.Error += (_, ex) => _dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(_watcher, watcher))
                {
                    OnWatcherError(ex);
                }
            });
            watcher.Start();
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            _logger.Warn($"Suivi du dossier impossible ({ex.Message}) : {folder}");
        }
    }

    private void OnWatcherError(Exception ex)
    {
        _logger.Warn($"Suivi du dossier interrompu : {ex.Message}");
        var folder = _playlist.FolderPath;
        if (folder is not null && !Directory.Exists(folder))
        {
            ShowToast("Dossier introuvable ou inaccessible (clé USB retirée, disque réseau coupé ?).", 6);
        }
    }

    /// <summary>Après un Cut : prise en compte immédiate du nouveau fichier (sans attendre le suivi du dossier).</summary>
    internal void RefreshFile(string path)
    {
        if (!_playlist.IsLoaded || !PathComparison.Comparer.Equals(Path.GetDirectoryName(path), _playlist.FolderPath))
        {
            return;
        }

        var update = FileEntry.FromDisk(path) is { } entry ? _playlist.AddOrUpdate(entry) : _playlist.Remove(path);
        if (update.Changed)
        {
            UpdateHeader();
            UpdateNavigation();
            PrepareNeighbors();
        }
    }

    private void ApplyFolderChanges(IReadOnlyList<FolderChange> changes)
    {
        if (!_playlist.IsLoaded)
        {
            _pendingChanges.AddRange(changes);
            return;
        }

        var removedName = default(string);
        PlaylistItem? replacement = null;
        var currentRemoved = false;
        foreach (var change in changes)
        {
            var currentName = _playlist.Current?.FileName;
            var update = change.ApplyTo(_playlist);
            if (update.CurrentRemoved)
            {
                currentRemoved = true;
                removedName = currentName;
                replacement = update.NewCurrent;
            }
        }

        if (currentRemoved)
        {
            _logger.Info($"Fichier courant supprimé ou déplacé hors de l'application : {removedName}");
            if (replacement is not null)
            {
                ShowToast($"« {removedName} » a été supprimé ou déplacé : passage au fichier suivant.", 4);
                _openOrigin = "fichier courant supprimé";
                ShowCurrent(immediate: true);
            }
            else
            {
                ShowEmpty("Le dossier ne contient plus aucun fichier lisible.");
            }
        }

        UpdateHeader();
        UpdateNavigation();
        PrepareNeighbors();
    }

    // ----- Navigation -----

    [RelayCommand]
    private void Next() => Navigate(+1, "suivant");

    [RelayCommand]
    private void Previous() => Navigate(-1, "précédent");

    private void Navigate(int direction, string origin)
    {
        if (!_playlist.IsLoaded)
        {
            return; // Flèches actives une fois l'analyse du dossier terminée.
        }

        var item = direction > 0 ? _playlist.GoNext() : _playlist.GoPrevious();
        if (item is null)
        {
            return; // Fin de liste : rien (sauf « Boucler le dossier »).
        }

        _openOrigin = origin;
        ShowCurrent(immediate: false);
    }

    /// <summary>Met à jour l'en-tête tout de suite ; l'ouverture réelle est fusionnée si les appuis sont rapprochés.</summary>
    private void ShowCurrent(bool immediate)
    {
        var item = _playlist.Current;
        if (item is null)
        {
            ShowEmpty(null);
            return;
        }

        UpdateHeader();
        UpdateNavigation();
        Cut.OnCurrentFileChanging();
        if (immediate)
        {
            _coalescer.Reset();
        }

        _coalescer.Request(item);
    }

    private void OpenCoalesced(PlaylistItem requested)
    {
        var item = _playlist.Current ?? requested;
        OpenItem(item);
    }

    private void OpenItem(PlaylistItem item)
    {
        ClearError();
        _hold.Cancel();
        _lastPosition = TimeSpan.Zero;
        _softwareForCurrent = _settings.Current.Decoding == Core.Settings.DecodingMode.Software;
        _perf.OpenRequested(item.FileName, _openOrigin);
        switch (item.Kind)
        {
            case MediaKind.Image:
                _ = ShowPhotoAsync(item);
                break;
            case MediaKind.Animation:
                _ = OpenAnimationAsync(item);
                break;
            case MediaKind.Video:
            case MediaKind.Audio:
                OpenMedia(item, animation: false, start: null);
                break;
            default:
                ShowError("Format non pris en charge", $"« {item.FileName} » ne peut pas être lu.", retry: false);
                break;
        }

        PrepareNeighbors();
    }

    private async Task OpenAnimationAsync(PlaylistItem item)
    {
        bool animated;
        try
        {
            animated = await Task.Run(() => GifInspector.IsAnimated(item.Path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            animated = false;
        }

        if (!PathComparison.AreSame(_playlist.Current?.Path, item.Path))
        {
            return;
        }

        if (animated && !_engineFailed)
        {
            OpenMedia(item, animation: true, start: null);
        }
        else
        {
            await ShowPhotoAsync(item);
        }
    }

    private void OpenMedia(PlaylistItem item, bool animation, TimeSpan? start)
    {
        ClearVideoZoom(); // Chaque fichier s'ouvre à 100 %.
        PhotoSource = null;
        Mode = item.Kind == MediaKind.Audio ? DisplayMode.Audio : DisplayMode.Video;
        PositionSeconds = start?.TotalSeconds ?? 0;
        DurationSeconds = 0;
        ElapsedText = TimeFormat.Clock(start ?? TimeSpan.Zero);
        DurationText = "0:00";
        CanSeek = false;
        OnPropertyChanged(nameof(IsSpeedBadgeVisible));
        UpdatePins();
        if (_engineFailed)
        {
            ShowEngineFailure();
            return;
        }

        if (!_videoAttached)
        {
            _pendingOpen = new PendingOpen(item, animation, start);
            return;
        }

        var extra = new List<string>();
        if (animation)
        {
            // Les GIF animés passent par le démultiplexeur FFmpeg de LibVLC et tournent en boucle.
            extra.Add(":demux=avformat");
        }

        extra.AddRange(_settings.Current.AdvancedLibVlcOptions);
        var options = new MediaOpenOptions(
            SoftwareDecoding: _softwareForCurrent,
            Loop: animation,
            Rate: Speed,
            StartTime: start,
            ExtraOptions: extra);
        _engine.Open(item.Path, options);
        WatchFirstFrame(item.Path);
    }

    /// <summary>
    /// Surveillance de la première image : si le moteur n'a rien affiché au bout de <see cref="FirstFrameDeadline"/> (et
    /// n'a signalé aucune erreur), un message l'explique au lieu de laisser un écran noir, avec le journal pour comprendre.
    /// </summary>
    private void WatchFirstFrame(string path)
    {
        _firstFrameSeen = false;
        _firstFrameWatchdog ??= new DispatcherDelayTimer();
        _firstFrameWatchdog.Start(FirstFrameDeadline, () =>
        {
            if (_firstFrameSeen || HasError || !IsMediaMode || !PathComparison.AreSame(_engine.CurrentPath, path))
            {
                return;
            }

            _logger.Warn($"Aucune image ni son après {FirstFrameDeadline.TotalSeconds:0} s (moteur {_engine.Name}, état {_engine.State}) : {path}");
            ShowError(
                "La lecture ne démarre pas",
                $"Le moteur de lecture ({_engine.Name}) n'a rien affiché après {FirstFrameDeadline.TotalSeconds:0} secondes. Réessayez, passez au fichier suivant ou essayez le décodage logiciel. Le détail est dans le journal.",
                retry: !_softwareForCurrent);
        });
    }

    private void ShowEmpty(string? message)
    {
        ClearVideoZoom();
        _coalescer.Reset();
        _engine.Stop();
        _images.Clear();
        PhotoSource = null;
        Mode = DisplayMode.Empty;
        IsPlaying = false;
        DisplayKeepAlive.Set(false);
        Title = "Ultimate Player";
        PositionLabel = string.Empty;
        UpdateNavigation();
        UpdatePins();
        if (message is not null)
        {
            ShowToast(message, 5);
        }
    }

    private void UpdateHeader()
    {
        var current = _playlist.Current;
        Title = current?.FileName ?? "Ultimate Player";
        PositionLabel = _playlist.IsLoaded ? _playlist.PositionText : string.Empty;
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(CanCut));
    }

    private void UpdateNavigation()
    {
        CanGoNext = _playlist.IsLoaded && _playlist.CanGoNext;
        CanGoPrevious = _playlist.IsLoaded && _playlist.CanGoPrevious;
    }

    /// <summary>Prépare les voisins (métadonnées des vidéos, décodage des photos) pour une navigation rapide.</summary>
    private void PrepareNeighbors()
    {
        if (!_playlist.IsLoaded)
        {
            _images.Retain([_playlist.Current?.Path]);
            return;
        }

        var current = _playlist.Current;
        var next = _playlist.PeekNext();
        var previous = _playlist.PeekPrevious();
        _images.Retain([current?.Path, next?.Path, previous?.Path]);
        foreach (var neighbor in new[] { next, previous })
        {
            if (neighbor is null || PathComparison.AreSame(neighbor.Path, _pathBeingDeleted) || PathComparison.AreSame(neighbor.Path, current?.Path))
            {
                continue;
            }

            switch (neighbor.Kind)
            {
                case MediaKind.Image:
                    _images.Preload(neighbor.Path);
                    break;
                case MediaKind.Video:
                case MediaKind.Audio:
                    if (!_engineFailed)
                    {
                        _engine.Prepare(neighbor.Path);
                    }

                    break;
            }
        }
    }

    // ----- Événements du moteur -----

    private void OnEngineStateChanged(object? sender, EventArgs e)
    {
        if (!IsMediaMode)
        {
            return;
        }

        IsPlaying = _engine.IsPlaying;
        if (!IsPlaying)
        {
            _hold.Cancel();
        }

        DisplayKeepAlive.Set(IsPlaying && Mode == DisplayMode.Video);
        UpdatePins();
        Cut.OnPlaybackStateChanged();
    }

    private void OnEnginePositionChanged(object? sender, EventArgs e)
    {
        var position = _engine.Position;
        _lastPosition = position;
        PositionSeconds = position.TotalSeconds;
        ElapsedText = TimeFormat.Clock(position, _engine.Duration);
        Cut.OnPositionChanged(position);
    }

    private void OnEngineDurationChanged(object? sender, EventArgs e)
    {
        var duration = _engine.Duration;
        DurationSeconds = duration.TotalSeconds;
        DurationText = TimeFormat.Clock(duration);
        ElapsedText = TimeFormat.Clock(_engine.Position, duration);
        CanSeek = duration > TimeSpan.Zero;
        Cut.OnDurationChanged();
    }

    private void OnEngineFirstFrame(object? sender, EventArgs e)
    {
        _firstFrameSeen = true;
        _firstFrameWatchdog?.Stop();
        // Le volume et la sourdine sont réappliqués : la sortie audio est recréée à chaque média.
        // La vitesse, elle, appartient au lecteur et a été donnée à l'ouverture : la renvoyer ici ne ferait que
        // déclencher un recalage inutile.
        _engine.SetVolume(Volume);
        ApplyMute(force: true);

        // Le moteur signale aussi le démarrage de la lecture (seule « première image » d'un son) ;
        // pour une vidéo, la première image est la création de la sortie vidéo, qui arrive ensuite.
        if (Mode == DisplayMode.Video && !_engine.HasVideo)
        {
            return;
        }

        _perf.FirstFrame();
    }

    private void OnEngineEndReached(object? sender, EventArgs e)
    {
        var duration = _engine.Duration;
        if (duration > TimeSpan.Zero && PlaybackEnd.IsPremature(_lastPosition, duration))
        {
            _logger.Warn($"Lecture interrompue à {TimeFormat.Clock(_lastPosition)} (durée annoncée {TimeFormat.Clock(duration)}) : {_engine.CurrentPath}");
            ShowError(
                $"Lecture interrompue à {TimeFormat.Clock(_lastPosition, duration)}",
                "Le fichier semble endommagé ou incomplet.",
                retry: !_softwareForCurrent);
            return;
        }

        PositionSeconds = DurationSeconds;
        ElapsedText = DurationText;
        if (LoopClip)
        {
            _engine.Restart();
            return;
        }

        if (AutoPlayNext && _playlist.IsLoaded && _playlist.CanGoNext)
        {
            Navigate(+1, "lecture automatique");
        }
    }

    private void OnEngineError(object? sender, MediaErrorEventArgs e)
    {
        _hold.Cancel();
        _firstFrameWatchdog?.Stop();
        _logger.Error($"Lecture impossible ({e.Message}) : {e.Path}");
        var hint = _softwareForCurrent
            ? "Le fichier est peut-être endommagé, incomplet ou dans un format non pris en charge."
            : "Le fichier est peut-être endommagé ou incompatible avec le décodage matériel.";
        ShowError("Impossible de lire ce fichier", $"{e.Message} {hint}", retry: !_softwareForCurrent);
    }

    // ----- Erreurs et messages -----

    private void ShowError(string title, string message, bool retry)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        CanRetrySoftware = retry && IsMediaMode && !_engineFailed;
        HasError = true;
        IsPlaying = false;
        DisplayKeepAlive.Set(false);
        UpdatePins();
    }

    private void ClearError()
    {
        if (HasError)
        {
            HasError = false;
            UpdatePins();
        }
    }

    [RelayCommand]
    private void SkipToNext()
    {
        ClearError();
        Navigate(+1, "passer au suivant");
    }

    [RelayCommand]
    private void RetryInSoftware()
    {
        var item = _playlist.Current;
        if (item is null)
        {
            return;
        }

        ClearError();
        _softwareForCurrent = true;
        var resume = _lastPosition > TimeSpan.FromSeconds(2) ? _lastPosition - TimeSpan.FromSeconds(1) : (TimeSpan?)null;
        _logger.Info($"Nouvel essai en décodage logiciel : {item.Path}");
        _perf.OpenRequested(item.FileName, "décodage logiciel");
        OpenMedia(item, animation: item.Kind == MediaKind.Animation, start: resume);
    }

    public void ShowToast(string text, double seconds = 2.5)
    {
        ToastText = text;
        IsToastVisible = true;
        _toastTimer.Start(TimeSpan.FromSeconds(seconds), () => IsToastVisible = false);
    }

    // ----- Lecture -----

    [RelayCommand]
    public void TogglePlayPause()
    {
        if (!IsMediaMode || HasError)
        {
            return;
        }

        _hold.Cancel();
        Cut.StopPreview();
        if (_engine.IsPlaying)
        {
            _engine.Pause();
        }
        else
        {
            _engine.Play();
        }

        _autoHide.Activity();
    }

    [RelayCommand]
    private void SeekForward() => SeekBy(SeekStep);

    [RelayCommand]
    private void SeekBackward() => SeekBy(-SeekStep);

    /// <summary>
    /// Image par image (Alt+→ / Alt+←), vidéo seulement : la lecture se met en pause et chaque appui avance ou recule
    /// d'une image ; elle ne reprend qu'à la demande (Espace, clic).
    /// </summary>
    private void StepFrame(bool forward)
    {
        if (!IsVideoMode || HasError || !_engine.HasVideo)
        {
            return;
        }

        _hold.Cancel();
        _engine.StepFrame(forward);
        ShowToast(forward ? "Image par image · suivante" : "Image par image · précédente", 1.0);
    }

    /// <summary>Bouton « +30 s » de la barre (Maj+→ garde son pas de 10 s).</summary>
    [RelayCommand]
    private void SkipForward30() => SeekBy(TimeSpan.FromSeconds(30));

    private void SeekBy(TimeSpan delta)
    {
        if (!IsMediaMode || !CanSeek)
        {
            return;
        }

        SeekTo(PlaybackEnd.ClampSeek(_engine.Position, delta, _engine.Duration));
    }

    /// <summary>Déplacement demandé par la barre de progression (en secondes).</summary>
    [RelayCommand]
    private void SeekToSeconds(double seconds) => SeekTo(TimeSpan.FromSeconds(Math.Max(0, seconds)));

    internal void SeekTo(TimeSpan position)
    {
        if (!IsMediaMode || !CanSeek)
        {
            return;
        }

        var duration = _engine.Duration;
        if (duration > TimeSpan.Zero && position > duration)
        {
            position = duration;
        }

        // Déplacement après la fin du clip : la lecture reprend à la position choisie (état lu avant le déplacement,
        // que le moteur peut changer).
        var ended = _engine.State == MediaState.Ended;
        _engine.Seek(position);
        _lastPosition = position;
        PositionSeconds = position.TotalSeconds;
        ElapsedText = TimeFormat.Clock(position, duration);
        if (ended)
        {
            _engine.Play();
        }
    }

    internal void PauseAt(TimeSpan position)
    {
        _engine.Pause();
        SeekTo(position);
    }

    internal void Play()
    {
        if (IsMediaMode && !_engine.IsPlaying)
        {
            _engine.Play();
        }
    }

    internal TimeSpan CurrentPosition => _engine.Position;

    internal TimeSpan CurrentDuration => _engine.Duration;

    partial void OnVolumeChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, 100);
        if (clamped != value)
        {
            Volume = clamped;
            return;
        }

        _engine.SetVolume(clamped);
        if (IsMuted && clamped > 0)
        {
            IsMuted = false;
        }

        _settings.Update(s => s.Volume = clamped);
    }

    partial void OnIsMutedChanged(bool value) => ApplyMute();

    partial void OnSpeedChanged(double value)
    {
        _engine.SetRate(value);
        ApplyMute();
    }

    /// <summary>Sourdine effective (M, ou « muteAboveTwoX »), envoyée au moteur seulement si elle change.</summary>
    private void ApplyMute(bool force = false)
    {
        var muted = IsMuted || (_settings.Current.MuteAboveTwoX && Speed > PlaybackSpeeds.Hold + 0.001);
        if (!force && _appliedMute == muted)
        {
            return; // Rien à changer : pas d'appel natif superflu à chaque changement de vitesse.
        }

        _appliedMute = muted;
        _engine.SetMuted(muted);
    }

    [RelayCommand]
    private void ToggleMute()
    {
        IsMuted = !IsMuted;
        ShowVolumeIndicator();
    }

    private void ChangeVolume(int delta)
    {
        Volume = Math.Clamp(Volume + delta, 0, 100);
        if (delta > 0)
        {
            IsMuted = false;
        }

        ShowVolumeIndicator();
    }

    private void ShowVolumeIndicator()
    {
        VolumeIndicatorText = IsMuted ? "Son coupé" : $"Volume {Volume} %";
        IsVolumeIndicatorVisible = true;
        _volumeTimer.Start(TimeSpan.FromSeconds(1.2), () => IsVolumeIndicatorVisible = false);
    }

    /// <summary>Choix d'une vitesse (menu ou touches 0/1/2/3). Pendant un maintien, elle sera appliquée au relâchement.</summary>
    [RelayCommand]
    private void ChooseSpeed(SpeedOption? option)
    {
        if (option is not null)
        {
            SetSpeed(option.Value);
        }
    }

    public void SetSpeed(double speed)
    {
        if (!IsMediaMode)
        {
            return;
        }

        var normalized = PlaybackSpeeds.Normalize(speed);
        SelectedSpeed = normalized;
        if (!_hold.TryDeferSpeedChange(normalized))
        {
            Speed = normalized;
        }

        IsSpeedMenuOpen = false;
        ShowToast($"Vitesse {PlaybackSpeeds.Format(normalized)}", 1.2);
    }

    // ----- Maintien du clic gauche (2x) -----

    /// <summary>Appui du bouton gauche sur la zone vidéo (la vue a capturé la souris).</summary>
    /// <param name="clickCount">Nombre de clics rapprochés (2 pour un double-clic).</param>
    /// <param name="x">Position de l'appui dans la zone vidéo (unités d'interface), pour le glissement.</param>
    /// <param name="y">Position verticale.</param>
    public void VideoPressed(int clickCount, double x, double y)
    {
        // Photo ajustée à la fenêtre (pas de déplacement possible) : seul le glissement a un effet.
        if (!IsMediaMode && !(IsPhotoMode && !CanPanPhoto))
        {
            return;
        }

        CloseMenus();
        _hold.Press(clickCount, x, y, IsPhotoMode ? DragMode.Swipe : VideoDragMode);
    }

    /// <summary>Déplacement de la souris pendant l'appui : glissement vers le fichier précédent ou suivant.</summary>
    public void VideoMoved(double x, double y) => _hold.Move(x, y);

    public void VideoReleased() => _hold.Release();

    /// <summary>Perte de capture ou de focus, fenêtre réduite, bascule du plein écran, Échap…</summary>
    public void CancelHold() => _hold.Cancel();

    bool IPlaybackSpeedTarget.IsPlaying => IsMediaMode && _engine.IsPlaying && !HasError;

    // ----- Plein écran, menus, contrôles -----

    [RelayCommand]
    public void ToggleFullscreen()
    {
        _hold.Cancel();
        FullscreenToggleRequested?.Invoke(this, EventArgs.Empty);
    }

    partial void OnIsFullscreenChanged(bool value)
    {
        _hold.Cancel();
        if (!value)
        {
            HideWindowBar();
        }
    }

    /// <summary>Action explicite (clavier, clic) : les contrôles réapparaissent.</summary>
    public void UserActivity() => _autoHide.Activity();

    /// <summary>Mouvement réel de la souris (position à l'écran) : les contrôles réapparaissent s'il est assez net.</summary>
    public void PointerMoved(double x, double y) => _autoHide.PointerMoved(x, y);

    /// <summary>Clic droit sur la vidéo : masque tout le HUD sans toucher à la lecture.</summary>
    public void HideHud(double x, double y)
    {
        CloseMenus();
        _autoHide.HideByUser(x, y);
    }

    public void SetControlsHovered(bool hovered) => _autoHide.SetPin(ControlsPin.Hover, hovered);

    [RelayCommand]
    private void ToggleQuickMenu()
    {
        var open = !IsQuickMenuOpen;
        CloseMenus();
        IsQuickMenuOpen = open;
    }

    [RelayCommand]
    private void OpenSpeedMenu()
    {
        IsQuickMenuOpen = false;
        IsSpeedMenuOpen = true;
    }

    /// <summary>Bouton « x1 » : ouvre ou ferme le menu des vitesses.</summary>
    [RelayCommand]
    private void ToggleSpeedMenu()
    {
        var open = !IsSpeedMenuOpen;
        CloseMenus();
        IsSpeedMenuOpen = open && IsMediaMode;
    }

    [RelayCommand]
    private void OpenSettings()
    {
        IsQuickMenuOpen = false;
        IsSpeedMenuOpen = false;
        RefreshDefaultAppStatus();
        IsSettingsOpen = true;
    }

    [RelayCommand]
    public void CloseMenus()
    {
        IsQuickMenuOpen = false;
        IsSpeedMenuOpen = false;
    }

    [RelayCommand]
    private void CloseSettings() => IsSettingsOpen = false;

    [RelayCommand]
    private void OpenCut()
    {
        CloseMenus();
        IsSettingsOpen = false;
        Cut.Open();
    }

    partial void OnIsQuickMenuOpenChanged(bool value) => UpdatePins();

    partial void OnIsSpeedMenuOpenChanged(bool value) => UpdatePins();

    partial void OnIsSettingsOpenChanged(bool value) => UpdatePins();

    partial void OnHasErrorChanged(bool value)
    {
        OnPropertyChanged(nameof(CanZoomVideo));
        OnPropertyChanged(nameof(IsSpeedBadgeVisible));
        OnPropertyChanged(nameof(IsPersistentBadgeVisible));
    }

    partial void OnSelectedSpeedChanged(double value)
    {
        foreach (var option in SpeedOptions)
        {
            option.IsSelected = Math.Abs(option.Value - value) < 0.001;
        }
    }

    /// <summary>Le menu « Découper (Cut) » est utilisable : vidéo lue sans erreur et FFmpeg présent.</summary>
    public bool CanCut => IsVideoMode && !HasError && Cut.IsToolAvailable && Cut.CanOpenFor(_playlist.Current?.Path);

    internal void UpdatePins()
    {
        _autoHide.SetPin(ControlsPin.Menu, IsQuickMenuOpen || IsSpeedMenuOpen);
        _autoHide.SetPin(ControlsPin.Panel, IsSettingsOpen || Cut.IsOpen || HasError);
        _autoHide.SetPin(ControlsPin.Paused, Mode == DisplayMode.Empty || (IsMediaMode && !IsPlaying));
    }

    [RelayCommand]
    private void OpenFile()
    {
        var path = _dialogs.PickFileToOpen(_playlist.FolderPath);
        if (path is not null)
        {
            OpenPath(path, "ouvrir");
        }
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { LogFolder }, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"Ouverture du dossier des journaux impossible : {ex.Message}");
        }
    }

    // ----- Suppression de l'original après un Cut -----

    /// <summary>
    /// Le lecteur ouvre le clip découpé et relâche l'original (aucun fichier n'est supprimé ici).
    /// Se termine quand le moteur a effectivement fermé l'original.
    /// </summary>
    internal async Task ReleaseOriginalForDeletionAsync(string originalPath, string clipPath)
    {
        _pathBeingDeleted = originalPath;
        _images.Clear();
        RefreshFile(clipPath);
        if (_playlist.GoTo(clipPath))
        {
            UpdateHeader();
            UpdateNavigation();
            Cut.OnCurrentFileChanging();
            _openOrigin = "clip découpé";
            _coalescer.Reset();
            OpenItem(_playlist.Current!);
        }
        else if (PathComparison.Comparer.Equals(_engine.CurrentPath, originalPath))
        {
            _engine.Stop();
        }

        await Task.WhenAny(_engine.WhenIdleAsync(), Task.Delay(TimeSpan.FromSeconds(5)));
    }

    internal void OnOriginalDeletionFinished(string originalPath, bool deleted)
    {
        _pathBeingDeleted = null;
        if (deleted)
        {
            var update = _playlist.Remove(originalPath);
            if (update.Changed)
            {
                UpdateHeader();
                UpdateNavigation();
            }
        }

        PrepareNeighbors();
    }

    // ----- Réglages -----

    [ObservableProperty]
    private bool _loopClip;

    [ObservableProperty]
    private bool _shuffle;

    [ObservableProperty]
    private bool _autoPlayNext;

    /// <summary>Fenêtre adaptée à la forme des vidéos horizontales (réglage enregistré).</summary>
    [ObservableProperty]
    private bool _fitWindowToVideo;

    partial void OnFitWindowToVideoChanged(bool value) => _settings.Update(s => s.FitWindowToVideo = value);

    [ObservableProperty]
    private bool _loopFolder;

    [ObservableProperty]
    private PlaylistSortOrder _sortOrder;

    [ObservableProperty]
    private Core.Settings.AppTheme _theme;

    [ObservableProperty]
    private Core.Settings.DecodingMode _decoding;

    [ObservableProperty]
    private Core.Settings.PreciseEncoder _preciseEncoder;

    [ObservableProperty]
    private bool _showSeekButtons;

    [ObservableProperty]
    private bool _showNavigationButtons;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPersistentBadgeVisible))]
    private bool _persistentSpeedBadge;

    [ObservableProperty]
    private int _hideDelaySeconds;

    [ObservableProperty]
    private bool _performanceLog;

    partial void OnLoopClipChanged(bool value) => _settings.Update(s => s.LoopClip = value);

    partial void OnShuffleChanged(bool value)
    {
        _playlist.SetShuffle(value);
        _settings.Update(s => s.Shuffle = value);
        UpdateNavigation();
        PrepareNeighbors();
    }

    partial void OnAutoPlayNextChanged(bool value) => _settings.Update(s => s.AutoPlayNext = value);

    partial void OnLoopFolderChanged(bool value)
    {
        _playlist.LoopFolder = value;
        _settings.Update(s => s.LoopFolder = value);
        UpdateNavigation();
        PrepareNeighbors();
    }

    partial void OnSortOrderChanged(PlaylistSortOrder value)
    {
        _playlist.SortOrder = value;
        _settings.Update(s => s.SortOrder = value);
        UpdateHeader();
        UpdateNavigation();
        PrepareNeighbors();
    }

    partial void OnThemeChanged(Core.Settings.AppTheme value)
    {
        ThemeManager.Apply(value);
        _settings.Update(s => s.Theme = value);
    }

    partial void OnDecodingChanged(Core.Settings.DecodingMode value) => _settings.Update(s => s.Decoding = value);

    partial void OnPreciseEncoderChanged(Core.Settings.PreciseEncoder value) => _settings.Update(s => s.PreciseEncoder = value);

    partial void OnShowSeekButtonsChanged(bool value) => _settings.Update(s => s.ShowSeekButtons = value);

    partial void OnShowNavigationButtonsChanged(bool value) => _settings.Update(s => s.ShowNavigationButtons = value);

    partial void OnPersistentSpeedBadgeChanged(bool value) => _settings.Update(s => s.PersistentSpeedBadge = value);

    partial void OnHideDelaySecondsChanged(int value)
    {
        _autoHide.HideDelay = TimeSpan.FromSeconds(value);
        _settings.Update(s => s.ControlsHideDelaySeconds = value);
        _autoHide.Activity();
    }

    partial void OnPerformanceLogChanged(bool value)
    {
        _perf.Enabled = value || PerfLogForced;
        _engine.LogTimings = _perf.Enabled;
        _settings.Update(s => s.PerformanceLog = value);
    }

    [RelayCommand]
    private void ToggleLoopClip()
    {
        LoopClip = !LoopClip;
        ShowToast(LoopClip ? "Boucle du clip activée" : "Boucle du clip désactivée", 1.5);
    }

    /// <summary>Étape du démarrage, pour le journal des performances.</summary>
    internal void PerfMilestone(string what) => _perf.Milestone(what);

    /// <summary>Fenêtre et contrôles prêts : les gels suivants ne sont plus attribués au démarrage.</summary>
    internal event EventHandler? StartupCompleted;

    internal void StartupFinished() => StartupCompleted?.Invoke(this, EventArgs.Empty);

    /// <summary>Version lisible (celle de l'étiquette Git, sans l'empreinte du commit).</summary>
    internal static string GetDisplayVersion()
    {
        var informational = typeof(PlayerViewModel).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion;
        return string.IsNullOrEmpty(informational) ? "?" : informational.Split('+')[0];
    }

    private static DateTime SafeLastWrite(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _scanCancellation?.Cancel();
        _watcher?.Dispose();
        Cut.Dispose();
        _images.Dispose();
        _toastTimer.Dispose();
        _volumeTimer.Dispose();
        DisplayKeepAlive.Set(false);
    }

    private sealed record PendingOpen(PlaylistItem Item, bool Animation, TimeSpan? Start);
}
