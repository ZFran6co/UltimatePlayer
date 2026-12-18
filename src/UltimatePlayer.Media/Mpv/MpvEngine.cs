using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.Media.Mpv;

/// <summary>
/// Moteur mpv (libmpv), par défaut depuis la v0.5. Pourquoi mpv plutôt que LibVLC 3 :
/// <list type="bullet">
/// <item>vitesse : mpv change la vitesse sans vider ni relancer le son (tampon audio d'environ 0,2 s, étirement du son
/// appliqué au fil de l'eau) ; LibVLC 3 prépare le son 2 s à l'avance à l'ancienne vitesse ;</item>
/// <item>pause : mpv arrête la sortie audio aussitôt, même à la fin du fichier ; LibVLC 3 y attend que tout le son
/// préparé soit joué en gardant la sortie verrouillée, si bien que la pause n'y prend effet qu'après ;</item>
/// <item>zoom : mpv agrandit et déplace l'image dans sa zone d'affichage (video-zoom, video-pan-x/y), quel que soit le
/// décodage (matériel ou logiciel) et l'orientation ;</item>
/// <item>image par image : mpv sait avancer et reculer d'exactement une image (frame-step, frame-back-step).</item>
/// </list>
/// Les commandes partent d'un thread dédié (jamais du thread d'interface) ; les événements de mpv sont lus sur un second
/// thread puis renvoyés au thread d'interface, et seulement pour le fichier courant.
/// </summary>
public sealed class MpvEngine : IMediaEngine
{
    private const ulong ObserveTimePos = 1;
    private const ulong ObserveDuration = 2;
    private const ulong ObservePause = 3;
    private const ulong ObserveEof = 4;
    private const int MaxLogLinesPerMedia = 40;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly TimeSpan PositionInterval = TimeSpan.FromMilliseconds(80);

    private readonly SynchronizationContext _ui;
    private readonly IAppLogger _logger;
    private readonly FileCacheWarmer _warmer;
    private readonly BlockingCollection<Action> _queue = new(new ConcurrentQueue<Action>());
    private readonly Thread _worker;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private IntPtr _ctx;
    private Thread? _events;
    private IntPtr _videoOutput;
    private bool _initializeRequested;
    private bool _initialized;
    private int _generation;
    private int _loadingGeneration;
    private int _eventGeneration;
    private bool _startPaused;
    private bool _awaitingFirstRestart;
    private long _pendingSeekMs = -1;
    private ZoomRequest? _pendingZoom;
    private bool _zoomed;
    private long _lastPositionPost;
    private long _openTimestamp;
    private int _logLines;
    private bool _logTimings;
    private bool _resyncOnRateChange = true;
    private bool _disposed;

    public MpvEngine(SynchronizationContext uiContext, IAppLogger? logger = null)
    {
        _ui = uiContext ?? throw new ArgumentNullException(nameof(uiContext));
        _logger = logger ?? NullLogger.Instance;
        _warmer = new FileCacheWarmer(_logger);
        _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "mpv" };
        _worker.Start();
    }

    /// <summary>
    /// libmpv-2.dll présente à côté de l'application et assez récente (API client 2.x) ; sinon le moteur de secours
    /// (LibVLC) est utilisé.
    /// </summary>
    public static bool IsAvailable(out string reason)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, MpvNative.Library);
            if (!File.Exists(path))
            {
                reason = $"{MpvNative.Library} absente";
                return false;
            }

            if (!NativeLibrary.TryLoad(path, out _))
            {
                reason = $"{MpvNative.Library} illisible";
                return false;
            }

            var version = MpvNative.mpv_client_api_version();
            if ((version >> 16) < 2)
            {
                reason = $"API client de libmpv trop ancienne ({version >> 16}.{version & 0xFFFF})";
                return false;
            }

            reason = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or IOException)
        {
            reason = ex.Message;
            return false;
        }
    }

    public string Name => "mpv";

    public bool IsInitialized => _ready.Task.IsCompletedSuccessfully;

    public string? CurrentPath { get; private set; }

    public MediaState State { get; private set; } = MediaState.Idle;

    public bool IsPlaying => State == MediaState.Playing;

    public TimeSpan Position { get; private set; }

    public TimeSpan Duration { get; private set; }

    public bool HasVideo { get; private set; }

    public VideoGeometry? VideoGeometry { get; private set; }

    /// <summary>Sans objet avec mpv : la vitesse change sans relancer le son.</summary>
    public bool ResyncOnRateChange
    {
        get => Volatile.Read(ref _resyncOnRateChange);
        set => Volatile.Write(ref _resyncOnRateChange, value);
    }

    public bool LogTimings
    {
        get => Volatile.Read(ref _logTimings);
        set => Volatile.Write(ref _logTimings, value);
    }

    public event EventHandler? PositionChanged;

    public event EventHandler? DurationChanged;

    public event EventHandler? StateChanged;

    public event EventHandler? FirstFrame;

    public event EventHandler? EndReached;

    public event EventHandler<MediaErrorEventArgs>? Error;

    public event EventHandler? VideoGeometryChanged;

    // ----- Initialisation -----

    /// <summary>
    /// Crée mpv et le règle ; l'initialisation (mpv_initialize) attend la fenêtre vidéo, que mpv doit connaître avant de
    /// créer sa sortie vidéo. Le lecteur n'ouvre aucun fichier avant que cette fenêtre soit prête.
    /// </summary>
    public Task InitializeAsync()
    {
        if (!_initializeRequested)
        {
            _initializeRequested = true;
            Enqueue(CreateOnWorker);
        }

        return _ready.Task;
    }

    public void AttachVideoOutput(IntPtr windowHandle)
    {
        _videoOutput = windowHandle;
        Enqueue(() =>
        {
            if (_ctx == IntPtr.Zero)
            {
                return;
            }

            if (!_initialized)
            {
                StartOnWorker();
            }
            else
            {
                MpvNative.SetString(_ctx, "wid", _videoOutput.ToInt64().ToString(Invariant));
            }
        });
    }

    private void CreateOnWorker()
    {
        try
        {
            _ctx = MpvNative.mpv_create();
            if (_ctx == IntPtr.Zero)
            {
                throw new InvalidOperationException("mpv_create a échoué.");
            }

            // Aucun fichier de configuration, script, raccourci ni affichage propre à mpv : tout passe par Ultimate Player.
            foreach (var (name, value) in new[]
            {
                ("config", "no"), ("terminal", "no"), ("load-scripts", "no"), ("ytdl", "no"), ("osc", "no"),
                ("input-default-bindings", "no"), ("input-vo-keyboard", "no"), ("input-cursor", "no"), ("cursor-autohide", "no"),
                ("osd-level", "0"), ("sub-auto", "no"), ("sid", "no"), ("audio-file-auto", "no"),
                ("idle", "yes"), ("force-window", "no"),

                // Fin de fichier : l'image reste affichée et la lecture se met en pause ; Ultimate Player décide de la suite.
                ("keep-open", "yes"),

                // Son : WASAPI ; « null » en dernier recours (aucun périphérique) garde l'horloge audio et la synchronisation.
                ("ao", "wasapi,null"),
                ("audio-pitch-correction", "yes"),

                // Pas d'enchaînement « sans blanc » entre fichiers audio (inutile ici : chaque clip est chargé à part).
                // Activé (valeur par défaut « weak »), mpv considère le son fini dès qu'il a tout confié à la carte son,
                // environ 0,2 à 0,4 s avant la fin réelle ; une pause dans ce dernier instant laisse alors jouer ce reste
                // jusqu'au bout avant de s'appliquer (player/playloop.c, audio/out/buffer.c : ao_set_paused → ao_drain),
                // et la reprise est muette. Désactivé, la fin du son n'est déclarée qu'une fois réellement jouée, et la
                // pause l'arrête aussitôt. Contrepartie : la sortie son est rouverte à chaque fichier.
                ("gapless-audio", "no"),
                ("hwdec", "auto-safe"),
                ("hr-seek", "yes"),
            })
            {
                var rc = MpvNative.mpv_set_option_string(_ctx, MpvNative.Utf8(name), MpvNative.Utf8(value));
                if (rc < 0)
                {
                    _logger.Warn($"Option mpv « {name} » refusée : {MpvNative.ErrorText(rc)}");
                }
            }

            _logger.Info($"mpv créé (API client {MpvNative.mpv_client_api_version() >> 16}.{MpvNative.mpv_client_api_version() & 0xFFFF}).");
            if (_videoOutput != IntPtr.Zero)
            {
                StartOnWorker();
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Création de mpv impossible", ex);
            _ready.TrySetException(ex);
        }
    }

    private void StartOnWorker()
    {
        try
        {
            Check(MpvNative.mpv_set_option_string(_ctx, MpvNative.Utf8("wid"), MpvNative.Utf8(_videoOutput.ToInt64().ToString(Invariant))), "fenêtre vidéo");
            var rc = MpvNative.mpv_initialize(_ctx);
            if (rc < 0)
            {
                throw new InvalidOperationException($"mpv_initialize : {MpvNative.ErrorText(rc)}");
            }

            Check(MpvNative.mpv_request_log_messages(_ctx, MpvNative.Utf8("warn")), "journal");
            Check(MpvNative.mpv_observe_property(_ctx, ObserveTimePos, MpvNative.Utf8("time-pos"), MpvNative.FormatDouble), "time-pos");
            Check(MpvNative.mpv_observe_property(_ctx, ObserveDuration, MpvNative.Utf8("duration"), MpvNative.FormatDouble), "duration");
            Check(MpvNative.mpv_observe_property(_ctx, ObservePause, MpvNative.Utf8("pause"), MpvNative.FormatFlag), "pause");
            Check(MpvNative.mpv_observe_property(_ctx, ObserveEof, MpvNative.Utf8("eof-reached"), MpvNative.FormatFlag), "eof-reached");
            _initialized = true;
            _events = new Thread(EventLoop) { IsBackground = true, Name = "mpv (événements)" };
            _events.Start();
            _logger.Info($"mpv {MpvNative.GetString(_ctx, "mpv-version")} initialisé (FFmpeg {MpvNative.GetString(_ctx, "ffmpeg-version")}).");
            _ready.TrySetResult();
        }
        catch (Exception ex)
        {
            _logger.Error("Initialisation de mpv impossible", ex);
            _ready.TrySetException(ex);
        }
    }

    // ----- Commandes -----

    public void Open(string path, MediaOpenOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(options);
        var generation = Interlocked.Increment(ref _generation);
        CurrentPath = path;
        Position = options.StartTime ?? TimeSpan.Zero;
        Duration = TimeSpan.Zero;
        HasVideo = false;
        VideoGeometry = null;
        SetState(MediaState.Opening);
        Interlocked.Exchange(ref _pendingSeekMs, -1);

        // Écrit avant l'ouverture : en cas de plantage natif, le clip fautif reste identifiable.
        _logger.Info($"Ouverture : {path}");

        Enqueue(() =>
        {
            if (generation != Volatile.Read(ref _generation) || !_initialized)
            {
                return;
            }

            _logLines = 0;
            Volatile.Write(ref _openTimestamp, Stopwatch.GetTimestamp());
            Volatile.Write(ref _loadingGeneration, generation);
            if (_zoomed)
            {
                ApplyZoom(null);
                TimingLog("zone visible : image entière (nouveau fichier, zoom 100 %)");
            }

            // La pause est un état global de mpv : elle est fixée avant chaque ouverture, puis confirmée au chargement.
            _startPaused = options.StartPaused;
            MpvNative.SetFlag(_ctx, "pause", options.StartPaused);
            MpvNative.SetString(_ctx, "hwdec", options.SoftwareDecoding ? "no" : "auto-safe");
            MpvNative.SetString(_ctx, "loop-file", options.Loop ? "inf" : "no");
            MpvNative.SetDouble(_ctx, "speed", options.Rate);
            MpvNative.SetString(_ctx, "start", options.StartTime is { } start && start > TimeSpan.Zero
                ? "+" + start.TotalSeconds.ToString("0.###", Invariant)
                : "none");
            if (options.ExtraOptions is { Count: > 0 })
            {
                _logger.Info("Options LibVLC supplémentaires ignorées par le moteur mpv.");
            }

            var rc = MpvNative.Command(_ctx, "loadfile", path, "replace");
            TimingLog("lecture demandée à mpv");
            if (rc < 0)
            {
                Post(generation, () => RaiseError(path, $"Impossible d'ouvrir ce fichier ({MpvNative.ErrorText(rc)})."));
            }
        });
    }

    public void Prepare(string path) => _warmer.Prepare(path);

    public void Play()
    {
        var ended = State is MediaState.Ended;
        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            if (!_initialized || generation != Volatile.Read(ref _generation))
            {
                return;
            }

            if (ended)
            {
                MpvNative.Command(_ctx, "seek", "0", "absolute+exact");
            }

            MpvNative.SetFlag(_ctx, "pause", false);
            LogSync("reprise");
        });
    }

    public void Pause()
    {
        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            if (!_initialized || generation != Volatile.Read(ref _generation))
            {
                return;
            }

            MpvNative.SetFlag(_ctx, "pause", true);
            LogSync("pause");
            LogSyncLater("pause, 0,5 s après", generation);
        });
    }

    public void Stop()
    {
        Interlocked.Increment(ref _generation);
        CurrentPath = null;
        Position = TimeSpan.Zero;
        Duration = TimeSpan.Zero;
        SetState(MediaState.Stopped);
        Enqueue(() =>
        {
            if (_initialized)
            {
                MpvNative.Command(_ctx, "stop");
            }
        });
    }

    public Task WhenIdleAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed || _queue.IsAddingCompleted)
        {
            done.TrySetResult();
            return done.Task;
        }

        Enqueue(() => done.TrySetResult());
        return done.Task;
    }

    public void Restart()
    {
        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            if (!_initialized || generation != Volatile.Read(ref _generation))
            {
                return;
            }

            MpvNative.Command(_ctx, "seek", "0", "absolute+exact");
            MpvNative.SetFlag(_ctx, "pause", false);
        });
    }

    public void Seek(TimeSpan position)
    {
        var target = (long)Math.Max(0, position.TotalMilliseconds);
        Position = TimeSpan.FromMilliseconds(target);
        if (State == MediaState.Ended)
        {
            // Après la fin, mpv (keep-open) attend en pause sur la dernière image : le déplacement le ramène dans le
            // fichier, toujours en pause. « Lecture » reprendra donc à la position demandée, et non au début.
            SetState(MediaState.Paused);
        }

        if (Interlocked.Exchange(ref _pendingSeekMs, target) >= 0)
        {
            return; // Un déplacement est déjà en file : il prendra la dernière cible.
        }

        Enqueue(() =>
        {
            var latest = Interlocked.Exchange(ref _pendingSeekMs, -1);
            if (latest >= 0 && _initialized)
            {
                MpvNative.Command(_ctx, "seek", (latest / 1000.0).ToString("0.000", Invariant), "absolute+exact");
                TimingLog($"déplacement à {latest} ms");
            }
        });
    }

    /// <summary>Vitesse changée au fil de l'eau : ni relance du son, ni repositionnement, ni vidage des tampons.</summary>
    public void SetRate(double rate)
    {
        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            if (!_initialized)
            {
                return;
            }

            var current = MpvNative.GetDouble(_ctx, "speed") ?? 1.0;
            if (Math.Abs(current - rate) < 0.001)
            {
                return;
            }

            var before = SyncText();
            MpvNative.SetDouble(_ctx, "speed", rate);
            TimingLog(FormattableString.Invariant($"vitesse {rate:0.##}x appliquée (son continu, sans relance ni repositionnement) ; avant : {before}"));
            LogSyncLater(FormattableString.Invariant($"0,4 s après le passage à {rate:0.##}x"), generation);
        });
    }

    public void SetVolume(int volume)
    {
        var clamped = Math.Clamp(volume, 0, 100);
        Enqueue(() =>
        {
            if (_ctx != IntPtr.Zero)
            {
                MpvNative.SetDouble(_ctx, "volume", clamped);
                TimingLog($"volume {clamped} %");
            }
        });
    }

    public void SetMuted(bool muted) => Enqueue(() =>
    {
        if (_ctx != IntPtr.Zero)
        {
            MpvNative.SetFlag(_ctx, "mute", muted);
        }
    });

    /// <summary>Image par image exacte, dans les deux sens (mpv met la lecture en pause).</summary>
    public void StepFrame(bool forward)
    {
        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            if (!_initialized || generation != Volatile.Read(ref _generation) || !HasVideo)
            {
                return;
            }

            MpvNative.Command(_ctx, forward ? "frame-step" : "frame-back-step");
            TimingLog($"image {(forward ? "suivante" : "précédente")} (exacte)");
        });
    }

    /// <summary>
    /// Zoom par agrandissement : l'image entière, agrandie, est posée dans la zone d'affichage (video-zoom en log2,
    /// video-pan-x/y en fractions de l'image agrandie) ; mpv ne dessine que ce qui est dans la zone. Les demandes
    /// rapprochées (molette, déplacement) sont fusionnées.
    /// </summary>
    public void SetZoom(ZoomView? view)
    {
        if (Interlocked.Exchange(ref _pendingZoom, new ZoomRequest(view)) is not null)
        {
            return;
        }

        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            var latest = Interlocked.Exchange(ref _pendingZoom, null);
            if (latest is null || !_initialized || generation != Volatile.Read(ref _generation))
            {
                return;
            }

            ApplyZoom(latest.View);
            TimingLog(latest.View is { } v
                ? FormattableString.Invariant($"zone visible {v.Visible.ToGeometry()} (zoom {Math.Round(v.Zoom * 100):0} %, décalage {v.PanX:0.0000} ; {v.PanY:0.0000})")
                : "zone visible : image entière (zoom 100 %)");
        });
    }

    private void ApplyZoom(ZoomView? view)
    {
        MpvNative.SetDouble(_ctx, "video-zoom", view is { } v ? Math.Log2(v.Zoom) : 0);
        MpvNative.SetDouble(_ctx, "video-pan-x", view?.PanX ?? 0);
        MpvNative.SetDouble(_ctx, "video-pan-y", view?.PanY ?? 0);
        _zoomed = view is not null;
    }

    public Task<string?> CaptureThumbnailAsync(int width)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            try
            {
                if (!_initialized || generation != Volatile.Read(ref _generation))
                {
                    done.TrySetResult(null);
                    return;
                }

                // Image vidéo seule (ni zoom ni affichage de mpv), demandée avant tout agrandissement.
                var path = Path.Combine(Path.GetTempPath(), $"UltimatePlayer-miniature-{Environment.ProcessId}.jpg");
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                var rc = MpvNative.Command(_ctx, "screenshot-to-file", path, "video");
                done.TrySetResult(rc >= 0 && File.Exists(path) ? path : null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warn($"Miniature du zoom impossible : {ex.Message}");
                done.TrySetResult(null);
            }
        });
        return done.Task;
    }

    // ----- Événements de mpv (thread dédié) -----

    private void EventLoop()
    {
        while (true)
        {
            var pointer = MpvNative.mpv_wait_event(_ctx, -1);
            if (pointer == IntPtr.Zero)
            {
                continue;
            }

            var ev = Marshal.PtrToStructure<MpvNative.Event>(pointer);
            try
            {
                if (ev.EventId == MpvNative.EventShutdown)
                {
                    MpvNative.mpv_terminate_destroy(_ctx);
                    _ctx = IntPtr.Zero;
                    return;
                }

                HandleEvent(ev);
            }
            catch (Exception ex)
            {
                _logger.Error("Événement de mpv", ex);
            }
        }
    }

    private void HandleEvent(MpvNative.Event ev)
    {
        var generation = Volatile.Read(ref _eventGeneration);
        switch (ev.EventId)
        {
            case MpvNative.EventLogMessage:
                var log = Marshal.PtrToStructure<MpvNative.EventLogMessageData>(ev.Data);
                if (Interlocked.Increment(ref _logLines) <= MaxLogLinesPerMedia)
                {
                    _logger.Info($"mpv [{MpvNative.FromUtf8(log.Level)}] {MpvNative.FromUtf8(log.Prefix)}: {MpvNative.FromUtf8(log.Text)?.TrimEnd()}");
                }

                break;

            case MpvNative.EventStartFile:
                Volatile.Write(ref _eventGeneration, Volatile.Read(ref _loadingGeneration));
                _awaitingFirstRestart = true;
                break;

            case MpvNative.EventFileLoaded:
                OnFileLoaded(generation);
                break;

            case MpvNative.EventVideoReconfig:
                OnVideoReconfig(generation);
                break;

            case MpvNative.EventPlaybackRestart:
                if (_awaitingFirstRestart)
                {
                    _awaitingFirstRestart = false;
                    TimingLog("première image affichée par mpv");
                    Post(generation, () =>
                    {
                        if (State == MediaState.Opening)
                        {
                            SetState(_startPaused ? MediaState.Paused : MediaState.Playing);
                        }

                        FirstFrame?.Invoke(this, EventArgs.Empty);
                    });
                }

                break;

            case MpvNative.EventPropertyChange:
                OnPropertyChange(ev, generation);
                break;

            case MpvNative.EventEndFile:
                var end = Marshal.PtrToStructure<MpvNative.EventEndFileData>(ev.Data);
                if (end.Reason == MpvNative.EndFileError)
                {
                    var message = MpvNative.ErrorText(end.Error);
                    var path = CurrentPath ?? string.Empty;
                    _logger.Warn($"mpv : lecture impossible ({message}) : {path}");
                    Post(generation, () => RaiseError(path, $"Impossible de lire ce fichier ({message})."));
                }

                break;
        }
    }

    private void OnFileLoaded(int generation)
    {
        var duration = MpvNative.GetDouble(_ctx, "duration") ?? 0;
        var video = MpvNative.GetString(_ctx, "vid");
        var audio = MpvNative.GetString(_ctx, "aid");
        var hasVideo = !string.IsNullOrEmpty(video) && video != "no";
        var hasAudio = !string.IsNullOrEmpty(audio) && audio != "no";
        TimingLog($"fichier chargé ({(hasVideo ? "vidéo" : "sans vidéo")}, {(hasAudio ? "son" : "sans son")}, décodage {MpvNative.GetString(_ctx, "hwdec-current") ?? "?"})");

        // Lecture lancée seulement maintenant que mpv confirme le chargement (pause confirmée, quelle qu'ait été la précédente).
        var startPaused = _startPaused;
        Enqueue(() =>
        {
            if (_initialized && generation == Volatile.Read(ref _generation))
            {
                MpvNative.SetFlag(_ctx, "pause", startPaused);
            }
        });

        Post(generation, () =>
        {
            HasVideo = hasVideo;
            if (duration > 0)
            {
                Duration = TimeSpan.FromSeconds(duration);
                DurationChanged?.Invoke(this, EventArgs.Empty);
            }

            if (!hasVideo && !hasAudio)
            {
                RaiseError(CurrentPath ?? string.Empty, "Ce fichier ne contient ni image ni son lisible.");
            }
        });
    }

    private void OnVideoReconfig(int generation)
    {
        var width = MpvNative.GetInt64(_ctx, "video-params/dw") ?? 0;
        var height = MpvNative.GetInt64(_ctx, "video-params/dh") ?? 0;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var rotate = MpvNative.GetInt64(_ctx, "video-params/rotate") ?? 0;
        var orientation = (((rotate % 360) + 360) % 360) switch
        {
            90 => VideoOrientation.RightTop,
            180 => VideoOrientation.BottomRight,
            270 => VideoOrientation.LeftBottom,
            _ => VideoOrientation.TopLeft,
        };

        // Taille d'affichage (forme des pixels déjà appliquée) ; mpv redresse lui-même l'image et place le zoom dessus.
        var geometry = new VideoGeometry((int)width, (int)height, 1, 1, orientation);
        TimingLog($"image {width}x{height}, rotation {rotate}°");
        Post(generation, () =>
        {
            HasVideo = true;
            VideoGeometry = geometry;
            VideoGeometryChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    private void OnPropertyChange(MpvNative.Event ev, int generation)
    {
        var property = Marshal.PtrToStructure<MpvNative.EventProperty>(ev.Data);
        if (property.Data == IntPtr.Zero || property.Format == MpvNative.FormatNone)
        {
            return;
        }

        switch (ev.ReplyUserdata)
        {
            case ObserveTimePos:
                var seconds = Marshal.PtrToStructure<double>(property.Data);
                var now = Stopwatch.GetTimestamp();
                if (Stopwatch.GetElapsedTime(Volatile.Read(ref _lastPositionPost), now) < PositionInterval)
                {
                    return;
                }

                Volatile.Write(ref _lastPositionPost, now);
                Post(generation, () =>
                {
                    if (Interlocked.Read(ref _pendingSeekMs) >= 0)
                    {
                        return; // Un déplacement est en cours : on garde la position demandée.
                    }

                    Position = TimeSpan.FromSeconds(Math.Max(0, seconds));
                    PositionChanged?.Invoke(this, EventArgs.Empty);
                });
                break;

            case ObserveDuration:
                var duration = Marshal.PtrToStructure<double>(property.Data);
                Post(generation, () =>
                {
                    Duration = TimeSpan.FromSeconds(Math.Max(0, duration));
                    DurationChanged?.Invoke(this, EventArgs.Empty);
                });
                break;

            case ObservePause:
                var paused = Marshal.ReadInt32(property.Data) != 0;
                Post(generation, () =>
                {
                    if (State is MediaState.Playing or MediaState.Paused)
                    {
                        SetState(paused ? MediaState.Paused : MediaState.Playing);
                    }
                });
                break;

            case ObserveEof:
                if (Marshal.ReadInt32(property.Data) != 0)
                {
                    TimingLog("fin du fichier (dernière image affichée)");
                    Post(generation, () =>
                    {
                        if (State is MediaState.Playing or MediaState.Paused or MediaState.Opening)
                        {
                            SetState(MediaState.Ended);
                            EndReached?.Invoke(this, EventArgs.Empty);
                        }
                    });
                }
                else
                {
                    // Déplacement après la fin : mpv reste en pause (keep-open) ; l'état suit la pause réelle.
                    var pausedNow = MpvNative.GetString(_ctx, "pause") == "yes";
                    Post(generation, () =>
                    {
                        if (State == MediaState.Ended)
                        {
                            SetState(pausedNow ? MediaState.Paused : MediaState.Playing);
                        }
                    });
                }

                break;
        }
    }

    // ----- Journal de synchronisation (journal des performances seulement) -----

    /// <summary>Positions de l'image et du son, écart de synchronisation et vitesse, telles que mpv les mesure.</summary>
    private string SyncText()
    {
        var video = MpvNative.GetDouble(_ctx, "time-pos");
        var audio = MpvNative.GetDouble(_ctx, "audio-pts");
        var avsync = MpvNative.GetDouble(_ctx, "avsync");
        var speed = MpvNative.GetDouble(_ctx, "speed");
        var paused = MpvNative.GetString(_ctx, "pause");
        return FormattableString.Invariant(
            $"image {Format(video)} s, son {Format(audio)} s, écart A/V {(avsync is { } a ? $"{a * 1000:0}" : "?")} ms, vitesse {speed:0.##}x, pause {paused}");

        static string Format(double? value) => value is { } v ? v.ToString("0.000", Invariant) : "?";
    }

    private void LogSync(string moment)
    {
        if (LogTimings && _initialized)
        {
            TimingLog($"synchro ({moment}) : {SyncText()}");
        }
    }

    private void LogSyncLater(string moment, int generation)
    {
        if (!LogTimings)
        {
            return;
        }

        Timer? timer = null;
        timer = new Timer(_ =>
        {
            timer?.Dispose();
            Enqueue(() =>
            {
                if (generation == Volatile.Read(ref _generation))
                {
                    LogSync(moment);
                }
            });
        }, null, TimeSpan.FromMilliseconds(moment.StartsWith("pause", StringComparison.Ordinal) ? 500 : 400), Timeout.InfiniteTimeSpan);
    }

    private void TimingLog(string step)
    {
        if (!LogTimings)
        {
            return;
        }

        var started = Volatile.Read(ref _openTimestamp);
        var elapsed = started == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(started);
        _logger.Info($"Perf moteur : {step} (+{elapsed.TotalMilliseconds:0} ms, thread {Environment.CurrentManagedThreadId})");
    }

    // ----- Outils -----

    private void Check(int rc, string what)
    {
        if (rc < 0)
        {
            _logger.Warn($"mpv ({what}) : {MpvNative.ErrorText(rc)}");
        }
    }

    private void RaiseError(string path, string message)
    {
        if (State == MediaState.Error)
        {
            return;
        }

        SetState(MediaState.Error);
        Error?.Invoke(this, new MediaErrorEventArgs(path, message));
    }

    private void SetState(MediaState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Post(int generation, Action action)
    {
        _ui.Post(_ =>
        {
            if (!_disposed && generation == Volatile.Read(ref _generation))
            {
                action();
            }
        }, null);
    }

    private void Enqueue(Action action)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _queue.Add(action);
        }
        catch (InvalidOperationException)
        {
            // File fermée : arrêt en cours.
        }
    }

    private void WorkerLoop()
    {
        foreach (var action in _queue.GetConsumingEnumerable())
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _logger.Error("Erreur du moteur de lecture", ex);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Enqueue(() =>
        {
            if (_ctx == IntPtr.Zero)
            {
                return;
            }

            if (_events is not null)
            {
                // Le thread des événements reçoit alors l'arrêt et libère mpv lui-même.
                MpvNative.Command(_ctx, "quit");
            }
            else
            {
                MpvNative.mpv_terminate_destroy(_ctx);
                _ctx = IntPtr.Zero;
            }
        });
        _disposed = true;
        _queue.CompleteAdding();
        _worker.Join(TimeSpan.FromSeconds(2));
        _events?.Join(TimeSpan.FromSeconds(2));
    }

    private sealed record ZoomRequest(ZoomView? View);
}
