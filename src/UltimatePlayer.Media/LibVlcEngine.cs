using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using LibVLCSharp.Shared;
using VlcMedia = LibVLCSharp.Shared.Media;
using UltimatePlayer.Core.Diagnostics;

namespace UltimatePlayer.Media;

/// <summary>
/// Moteur LibVLC. LibVLC et le lecteur sont créés une seule fois puis réutilisés d'un fichier à l'autre.
/// Les appels natifs (qui peuvent bloquer, notamment l'arrêt du média précédent) tournent sur un thread
/// dédié ; les événements natifs, reçus sur les threads de LibVLC, sont renvoyés au thread d'interface.
/// Aucun appel à LibVLC n'est fait depuis un rappel de LibVLC (risque d'interblocage).
/// </summary>
public sealed class LibVlcEngine : IMediaEngine
{
    private const int MaxVlcLogLinesPerMedia = 40;

    private static readonly string[] BaseOptions =
    [
        "--no-osd",
        "--no-video-title-show",
        "--no-snapshot-preview",
        "--no-stats",
        "--no-lua",
        "--no-media-library",
        "--no-spu",
        "--aout=mmdevice,directsound,any",
    ];

    private readonly SynchronizationContext _ui;
    private readonly IAppLogger _logger;
    private readonly bool _forwardVlcLog;
    private readonly BlockingCollection<Action> _queue = new(new ConcurrentQueue<Action>());
    private readonly Thread _worker;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _warmedGate = new();
    private readonly HashSet<string> _warmed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _warmedOrder = new();

    private LibVLC? _libVlc;
    private MediaPlayer? _player;
    private VlcMedia? _media;
    private IntPtr _videoOutput;
    private int _generation;
    private long _pendingSeekMs = -1;
    private long _lastPositionPostTicks;
    private int _vlcLogLines;
    private bool _initializeRequested;
    private bool _logTimings;
    private bool _resyncOnRateChange = true;
    /// <summary>Marque « image entière » (instance unique, comparée par référence).</summary>
    private static readonly string NoCrop = new(['n', 'o', 'n', 'e']);
    private string? _pendingCrop;
    private long _requestedRateBits = BitConverter.DoubleToInt64Bits(1.0);
    private long _openTimestamp;
    private bool _disposed;

    public LibVlcEngine(SynchronizationContext uiContext, IAppLogger? logger = null)
    {
        _ui = uiContext ?? throw new ArgumentNullException(nameof(uiContext));
        _logger = logger ?? NullLogger.Instance;
        _forwardVlcLog = Environment.GetEnvironmentVariable("ULTIMATEPLAYER_VLC_LOG") == "1";
        _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "LibVLC" };
        _worker.Start();
    }

    public bool IsInitialized => _ready.Task.IsCompletedSuccessfully;

    public string? CurrentPath { get; private set; }

    public MediaState State { get; private set; } = MediaState.Idle;

    public bool IsPlaying => State == MediaState.Playing;

    public TimeSpan Position { get; private set; }

    /// <summary>Image par image : position de l'image affichée (thread du moteur), NaN hors de ce mode.</summary>
    private double _stepMs = double.NaN;

    /// <summary>Durée d'une image de la vidéo courante, en millisecondes (30 images/s tant qu'elle n'est pas connue).</summary>
    private double _frameMs = 1000.0 / 30;

    public TimeSpan Duration { get; private set; }

    public bool HasVideo { get; private set; }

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

    public Task<string?> CaptureThumbnailAsync(int width)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            try
            {
                if (_player is null || generation != Volatile.Read(ref _generation))
                {
                    done.TrySetResult(null);
                    return;
                }

                // Pris sur le thread du moteur, avant le recadrage demandé ensuite : l'image est entière.
                var path = Path.Combine(Path.GetTempPath(), $"UltimatePlayer-miniature-{Environment.ProcessId}.png");
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                var taken = _player.TakeSnapshot(0, path, (uint)Math.Max(16, width), 0);
                done.TrySetResult(taken && File.Exists(path) ? path : null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or VLCException)
            {
                _logger.Warn($"Miniature du zoom impossible : {ex.Message}");
                done.TrySetResult(null);
            }
        });
        return done.Task;
    }

    public VideoGeometry? VideoGeometry { get; private set; }

    /// <summary>
    /// Recadrage demandé (zoom). Les demandes s'accumulent pendant un geste de molette ou un déplacement : seule la
    /// dernière est appliquée par le thread du moteur.
    /// </summary>
    public void SetCrop(string? geometry)
    {
        var value = string.IsNullOrEmpty(geometry) ? NoCrop : geometry;
        if (Interlocked.Exchange(ref _pendingCrop, value) is not null)
        {
            return; // Une application est déjà en file : elle prendra la dernière valeur.
        }

        var generation = Volatile.Read(ref _generation);
        Enqueue(() =>
        {
            var latest = Interlocked.Exchange(ref _pendingCrop, null);
            if (latest is null || _player is null || generation != Volatile.Read(ref _generation))
            {
                return; // Fichier changé entre-temps : l'ouverture a déjà remis l'image entière.
            }

            _player.CropGeometry = ReferenceEquals(latest, NoCrop) ? null : latest;
            TimingLog(ReferenceEquals(latest, NoCrop) ? "recadrage supprimé (zoom 100 %)" : $"recadrage {latest}");
        });
    }

    public Task InitializeAsync()
    {
        if (!_initializeRequested)
        {
            _initializeRequested = true;
            Enqueue(InitializeOnWorker);
        }

        return _ready.Task;
    }

    public void AttachVideoOutput(IntPtr windowHandle)
    {
        _videoOutput = windowHandle;
        Enqueue(() =>
        {
            if (_player is not null)
            {
                _player.Hwnd = windowHandle;
            }
        });
    }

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

        // Écrit avant l'ouverture : si LibVLC plante (plantage natif), le clip fautif reste identifiable.
        _logger.Info($"Ouverture : {path}");

        Enqueue(() =>
        {
            if (generation != Volatile.Read(ref _generation) || _libVlc is null || _player is null)
            {
                return; // Remplacé entre-temps par une autre demande (appuis rapides fusionnés).
            }

            _vlcLogLines = 0;
            _stepMs = double.NaN;
            _frameMs = 1000.0 / 30;
            var media = new VlcMedia(_libVlc, path, FromType.FromPath);
            if (options.SoftwareDecoding)
            {
                media.AddOption(":avcodec-hw=none");
            }

            if (options.Loop)
            {
                media.AddOption(":input-repeat=65535");
            }

            if (options.StartPaused)
            {
                media.AddOption(":start-paused");
            }

            if (options.StartTime is { } start && start > TimeSpan.Zero)
            {
                media.AddOption(":start-time=" + start.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture));
            }

            foreach (var extra in options.ExtraOptions ?? [])
            {
                media.AddOption(extra);
            }

            media.StateChanged += (_, e) => Post(generation, () => OnNativeState(e.State));
            media.DurationChanged += (_, e) => Post(generation, () =>
            {
                Duration = TimeSpan.FromMilliseconds(Math.Max(0, e.Duration));
                DurationChanged?.Invoke(this, EventArgs.Empty);
            });

            // Chaque fichier repart de l'image entière : LibVLC garderait sinon le recadrage (zoom) du précédent.
            Interlocked.Exchange(ref _pendingCrop, null);
            if (!string.IsNullOrEmpty(_player.CropGeometry))
            {
                _player.CropGeometry = null;
                TimingLog("recadrage annulé (nouveau fichier, zoom 100 %)");
            }

            var previous = _media;
            _media = media;
            try
            {
                Volatile.Write(ref _openTimestamp, Stopwatch.GetTimestamp());
                _player.Play(media);
                TimingLog("lecture demandée à LibVLC");
                _player.SetRate((float)options.Rate);
            }
            catch (Exception ex) when (ex is VLCException or InvalidOperationException)
            {
                _logger.Error($"Ouverture impossible : {path}", ex);
                Post(generation, () => RaiseError(path, "Le moteur de lecture n'a pas pu ouvrir ce fichier."));
            }

            previous?.Dispose();
        });
    }

    /// <summary>
    /// Préparation d'un fichier voisin : ses premiers et derniers mégaoctets sont lus en arrière-plan pour que
    /// l'ouverture suivante trouve le fichier dans le cache disque (l'index d'un MP4 ShadowPlay est souvent à la fin).
    /// <para>
    /// La version 0.1 demandait à LibVLC une pré-analyse (Media.Parse) puis libérait les plus anciennes ; libérer un
    /// média de LibVLC 3 pendant son analyse peut corrompre sa mémoire. LibVLC n'intervient plus ici.
    /// </para>
    /// </summary>
    public void Prepare(string path)
    {
        lock (_warmedGate)
        {
            if (_warmed.Contains(path))
            {
                return;
            }

            _warmed.Add(path);
            _warmedOrder.Enqueue(path);
            while (_warmedOrder.Count > 16)
            {
                _warmed.Remove(_warmedOrder.Dequeue());
            }
        }

        _ = Task.Run(() => WarmUpFileCache(path));
    }

    private void WarmUpFileCache(string path)
    {
        const int Head = 4 * 1024 * 1024;
        const int Tail = 2 * 1024 * 1024;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            var buffer = new byte[1 << 16];
            var read = 0;
            while (read < Head)
            {
                var count = stream.Read(buffer, 0, buffer.Length);
                if (count <= 0)
                {
                    return;
                }

                read += count;
            }

            if (stream.Length > Head + Tail)
            {
                stream.Seek(-Tail, SeekOrigin.End);
                while (stream.Read(buffer, 0, buffer.Length) > 0)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"Préparation impossible ({ex.Message}) : {path}");
        }
    }

    public void Play()
    {
        var restart = State is MediaState.Ended or MediaState.Stopped;
        Enqueue(() =>
        {
            if (_player is null)
            {
                return;
            }

            _stepMs = double.NaN; // Fin de l'image par image.
            if (restart)
            {
                _player.Stop();
                _player.Play();
            }
            else
            {
                _player.SetPause(false);
            }
        });
    }

    public void Pause() => Enqueue(() => _player?.SetPause(true));

    /// <summary>
    /// Image par image. La position que rapporte LibVLC n'est qu'approchée (quelques centaines de millisecondes) : le
    /// premier appui cale donc l'affichage sur la grille des images par une recherche précise (décodage depuis l'image
    /// clé précédente) une demi-image avant l'image visée, ce qui affiche la première image dont l'horodatage suit, et
    /// donne une position connue. Ensuite : image suivante par la commande « image suivante » de LibVLC (exacte), image
    /// précédente (LibVLC 3 n'en a pas) par la même recherche précise, sur la même grille : avancer puis reculer revient
    /// exactement à la même image (cadence fixe).
    /// </summary>
    public void StepFrame(bool forward)
    {
        var generation = Volatile.Read(ref _generation);
        var start = Position;
        Enqueue(() =>
        {
            if (_player is null || generation != Volatile.Read(ref _generation) || !HasVideo)
            {
                return;
            }

            var frame = _frameMs;
            if (_player.IsPlaying)
            {
                _player.SetPause(true);
            }

            if (double.IsNaN(_stepMs))
            {
                // Premier appui : calage sur l'image voisine de la position approchée.
                var aligned = Math.Round(Math.Max(0, start.TotalMilliseconds) / frame) * frame;
                _stepMs = Math.Max(0, aligned + (forward ? frame : -frame));
                ShowFrameAt(_stepMs, frame);
            }
            else if (forward)
            {
                _player.NextFrame();
                _stepMs += frame;
            }
            else
            {
                _stepMs = Math.Max(0, _stepMs - frame);
                ShowFrameAt(_stepMs, frame);
            }

            var shown = _stepMs;
            TimingLog(FormattableString.Invariant($"image {(forward ? "suivante" : "précédente")} ({shown:0} ms, image de {frame:0.##} ms)"));
            Post(generation, () =>
            {
                Position = TimeSpan.FromMilliseconds(shown);
                PositionChanged?.Invoke(this, EventArgs.Empty);
            });
        });
    }

    /// <summary>Recherche précise une demi-image avant <paramref name="frameMs"/> : LibVLC affiche l'image de cet instant.</summary>
    private void ShowFrameAt(double frameMs, double frame)
    {
        if (_player is not null && _player.IsSeekable)
        {
            _player.Time = (long)Math.Max(0, Math.Round(frameMs - (frame / 2)));
        }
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
            _player?.Stop();
            _media?.Dispose();
            _media = null;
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
            if (_player is null || _media is null || generation != Volatile.Read(ref _generation))
            {
                return;
            }

            _player.Stop();
            _player.Play(_media);
        });
    }

    public void Seek(TimeSpan position)
    {
        var target = (long)Math.Max(0, position.TotalMilliseconds);
        Position = TimeSpan.FromMilliseconds(target);
        if (Interlocked.Exchange(ref _pendingSeekMs, target) >= 0)
        {
            return; // Un déplacement est déjà en file : il prendra la dernière cible.
        }

        Enqueue(() =>
        {
            var latest = Interlocked.Exchange(ref _pendingSeekMs, -1);
            _stepMs = double.NaN;
            if (latest >= 0 && _player is not null && _player.IsSeekable)
            {
                _player.Time = latest;
                TimingLog($"déplacement à {latest} ms");
            }
        });
    }

    /// <summary>
    /// Change la vitesse sans relancer le lecteur ni toucher à la position. Les demandes rapprochées sont fusionnées
    /// (seule la dernière compte), et rien n'est fait si la vitesse est déjà la bonne.
    /// <para>
    /// LibVLC 3 envoie le son à la sortie audio jusqu'à 2 s à l'avance (AOUT_MAX_PREPARE_TIME), déjà traité à l'ancienne
    /// vitesse. Après le changement, ce son ne correspond plus à l'horloge : LibVLC rattrape l'écart en rééchantillonnant
    /// (jusqu'à ±10 %, lentement) ou en vidant ses tampons, d'où un son déformé ou coupé pendant 0,5 à 1 s.
    /// </para>
    /// <para>
    /// Avec <see cref="ResyncOnRateChange"/>, seule la piste audio est relancée (désélectionnée puis resélectionnée) :
    /// LibVLC détruit et recrée le décodeur audio et sa sortie, ce qui jette le son préparé à l'ancienne vitesse ; le son
    /// repart, synchronisé, depuis le démultiplexeur. La vidéo, sa position et ses tampons ne sont pas touchés
    /// (es_out.c : ES_OUT_SET_ES). La v0.2 repositionnait la lecture (MediaPlayer.Time = Time) : la position lue est celle
    /// du démultiplexeur, rafraîchie toutes les 250 ms, d'où un léger retour en arrière et des artefacts de décodage.
    /// </para>
    /// </summary>
    public void SetRate(double rate)
    {
        Interlocked.Exchange(ref _requestedRateBits, BitConverter.DoubleToInt64Bits(rate));
        Enqueue(ApplyRequestedRate);
    }

    private void ApplyRequestedRate()
    {
        if (_player is null)
        {
            return;
        }

        var rate = (float)BitConverter.Int64BitsToDouble(Interlocked.Read(ref _requestedRateBits));
        if (Math.Abs(_player.Rate - rate) < 0.001f)
        {
            return; // Déjà à cette vitesse (demande fusionnée avec une précédente, ou simple rappel).
        }

        _player.SetRate(rate);
        var audioRestarted = false;
        if (ResyncOnRateChange && State is MediaState.Playing or MediaState.Paused)
        {
            // Jamais de repositionnement : seul le son préparé à l'ancienne vitesse est jeté.
            var track = _player.AudioTrack;
            if (track >= 0 && _player.SetAudioTrack(-1))
            {
                audioRestarted = _player.SetAudioTrack(track);
                if (!audioRestarted)
                {
                    _logger.Warn($"Piste audio {track} non resélectionnée après le changement de vitesse.");
                }
            }
        }

        TimingLog($"vitesse {rate:0.##}x appliquée{(audioRestarted ? ", son relancé (position inchangée)" : string.Empty)}");
    }

    public void SetVolume(int volume)
    {
        var clamped = Math.Clamp(volume, 0, 100);
        Enqueue(() =>
        {
            if (_player is not null)
            {
                _player.Volume = clamped;
                TimingLog($"volume {clamped} %");
            }
        });
    }

    public void SetMuted(bool muted) => Enqueue(() =>
    {
        if (_player is not null)
        {
            _player.Mute = muted;
        }
    });

    private void InitializeOnWorker()
    {
        try
        {
            LibVLCSharp.Shared.Core.Initialize();
            var options = new List<string>(BaseOptions);
            if (!_forwardVlcLog)
            {
                options.Add("--quiet");
            }

            _libVlc = new LibVLC(options.ToArray());
            if (_forwardVlcLog)
            {
                _libVlc.Log += OnVlcLog;
            }

            _player = new MediaPlayer(_libVlc)
            {
                // Souris et clavier passent tous par WPF.
                EnableMouseInput = false,
                EnableKeyInput = false,
                EnableHardwareDecoding = true,
            };
            _player.TimeChanged += OnNativeTimeChanged;
            _player.Vout += OnNativeVout;
            _player.EncounteredError += OnNativeError;
            if (_videoOutput != IntPtr.Zero)
            {
                _player.Hwnd = _videoOutput;
            }

            _logger.Info($"LibVLC {_libVlc.Version} initialisé.");
            _ready.TrySetResult();
        }
        catch (Exception ex)
        {
            _logger.Error("Initialisation de LibVLC impossible", ex);
            _ready.TrySetException(ex);
        }
    }

    private void OnNativeTimeChanged(object? sender, MediaPlayerTimeChangedEventArgs e)
    {
        // Limité à environ 10 mises à jour par seconde vers l'interface.
        var now = Environment.TickCount64;
        var last = Interlocked.Read(ref _lastPositionPostTicks);
        if (now - last < 100)
        {
            return;
        }

        Interlocked.Exchange(ref _lastPositionPostTicks, now);
        var generation = Volatile.Read(ref _generation);
        var time = e.Time;
        Post(generation, () =>
        {
            if (Interlocked.Read(ref _pendingSeekMs) >= 0)
            {
                return; // Un déplacement est en cours : on garde la position demandée.
            }

            Position = TimeSpan.FromMilliseconds(Math.Max(0, time));
            PositionChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    private void OnNativeVout(object? sender, MediaPlayerVoutEventArgs e)
    {
        if (e.Count <= 0)
        {
            return;
        }

        TimingLog("sortie vidéo créée");
        var generation = Volatile.Read(ref _generation);
        Post(generation, () =>
        {
            HasVideo = true;
            FirstFrame?.Invoke(this, EventArgs.Empty);
        });

        // La taille de l'image est lue sur le thread du moteur (jamais depuis un rappel de LibVLC).
        Enqueue(() =>
        {
            if (_player is null || generation != Volatile.Read(ref _generation))
            {
                return;
            }

            var geometry = ReadVideoGeometry();
            if (geometry is not null)
            {
                Post(generation, () =>
                {
                    VideoGeometry = geometry;
                    VideoGeometryChanged?.Invoke(this, EventArgs.Empty);
                });
            }
        });
    }

    private VideoGeometry? ReadVideoGeometry()
    {
        uint width = 0;
        uint height = 0;
        if (_player is null || !_player.Size(0, ref width, ref height) || width == 0 || height == 0)
        {
            return null;
        }

        int sarNum = 1, sarDen = 1;
        var orientation = Core.Playback.VideoOrientation.TopLeft;
        try
        {
            foreach (var track in _media?.Tracks ?? [])
            {
                if (track.TrackType != TrackType.Video)
                {
                    continue;
                }

                if (track.Data.Video.SarNum > 0 && track.Data.Video.SarDen > 0)
                {
                    sarNum = (int)track.Data.Video.SarNum;
                    sarDen = (int)track.Data.Video.SarDen;
                }

                if (track.Data.Video.FrameRateNum > 0 && track.Data.Video.FrameRateDen > 0)
                {
                    // Durée d'une image (cadence moyenne du fichier), bornée à des valeurs plausibles.
                    _frameMs = Math.Clamp(1000.0 * track.Data.Video.FrameRateDen / track.Data.Video.FrameRateNum, 1000.0 / 240, 200);
                }

                // Mêmes noms (EXIF) des deux côtés.
                if (!Enum.TryParse(track.Data.Video.Orientation.ToString(), out orientation))
                {
                    orientation = Core.Playback.VideoOrientation.TopLeft;
                }

                break;
            }
        }
        catch (Exception ex) when (ex is VLCException or InvalidOperationException)
        {
            // Pixels carrés et orientation normale par défaut.
        }

        TimingLog($"image {width}x{height}, pixels {sarNum}:{sarDen}, orientation {orientation}");
        return new VideoGeometry((int)width, (int)height, sarNum, sarDen, orientation);
    }

    /// <summary>Étape interne d'une ouverture, avec le temps écoulé depuis la demande faite à LibVLC.</summary>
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

    private void OnNativeError(object? sender, EventArgs e)
    {
        var generation = Volatile.Read(ref _generation);
        var path = CurrentPath;
        Post(generation, () => RaiseError(path ?? string.Empty, "Le moteur de lecture a rencontré une erreur."));
    }

    private void OnNativeState(VLCState state)
    {
        switch (state)
        {
            case VLCState.Opening:
            case VLCState.Buffering:
                if (State is MediaState.Idle or MediaState.Stopped)
                {
                    SetState(MediaState.Opening);
                }

                break;

            case VLCState.Playing:
                var firstPlay = State == MediaState.Opening;
                if (firstPlay)
                {
                    TimingLog("lecture démarrée (reçu sur le thread d'interface)");
                }

                SetState(MediaState.Playing);
                if (firstPlay)
                {
                    // Audio : pas de sortie vidéo, la lecture démarrée tient lieu de première image.
                    _ui.Post(_ => { if (!HasVideo) { FirstFrame?.Invoke(this, EventArgs.Empty); } }, null);
                }

                break;

            case VLCState.Paused:
                SetState(MediaState.Paused);
                break;

            case VLCState.Stopped:
                SetState(MediaState.Stopped);
                break;

            case VLCState.Ended:
                SetState(MediaState.Ended);
                EndReached?.Invoke(this, EventArgs.Empty);
                break;

            case VLCState.Error:
                RaiseError(CurrentPath ?? string.Empty, "Impossible de lire ce fichier.");
                break;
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

    private void OnVlcLog(object? sender, LogEventArgs e)
    {
        if (e.Level < LogLevel.Warning || Interlocked.Increment(ref _vlcLogLines) > MaxVlcLogLinesPerMedia)
        {
            return;
        }

        _logger.Info($"LibVLC [{e.Level}] {e.Module}: {e.Message}");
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
            try
            {
                _player?.Stop();
                _media?.Dispose();

                _player?.Dispose();
                _libVlc?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Warn($"Arrêt de LibVLC : {ex.Message}");
            }
        });
        _disposed = true;
        _queue.CompleteAdding();

        // On n'attend pas indéfiniment un arrêt natif bloqué : le thread est en arrière-plan.
        _worker.Join(TimeSpan.FromSeconds(2));
    }
}
