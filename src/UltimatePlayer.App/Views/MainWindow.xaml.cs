using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using UltimatePlayer.App.Infrastructure;
using UltimatePlayer.App.Interop;
using UltimatePlayer.App.ViewModels;
using UltimatePlayer.Core.Settings;

namespace UltimatePlayer.App.Views;

/// <summary>
/// Fenêtre principale : vidéo en pleine fenêtre (ou photo). Une fenêtre transparente de contrôles (PlayerOverlay)
/// lui appartient et reste alignée sur sa zone cliente.
/// </summary>
public partial class MainWindow : Window
{
    private readonly PlayerViewModel _vm;
    private readonly SettingsService _settings;
    private PlayerOverlay? _overlay;
    private bool _videoAttached;
    private bool _fullscreen;
    private WindowState _stateBeforeFullscreen = WindowState.Normal;
    private bool _closing;

    public MainWindow(PlayerViewModel vm, SettingsService settings)
    {
        _vm = vm;
        _settings = settings;
        InitializeComponent();
        DataContext = vm;
        RestorePlacement(settings.Current.Window);

        VideoHost.HandleReady += (_, _) =>
        {
            _vm.PerfMilestone("surface vidéo prête");
            StartVideoWhenReady();
        };
        Root.SizeChanged += (_, e) =>
        {
            _vm.SetViewportSize(e.NewSize.Width, e.NewSize.Height);
            AlignOverlay();
        };
        _vm.FullscreenToggleRequested += (_, _) => ToggleFullscreen();
        _vm.MinimizeRequested += (_, _) => WindowState = WindowState.Minimized;
        _vm.VideoShapeKnown += (_, aspect) => Dispatcher.BeginInvoke(() => FitWindowToVideo(aspect));
        _vm.CloseRequested += (_, _) => Close();
        _vm.UpdateInstallStarted += (_, _) => Close(); // l'installateur remplace l'application puis la relance

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        LocationChanged += (_, _) => AlignOverlay();
        StateChanged += OnStateChanged;
        Deactivated += (_, _) => _vm.CancelHold();
        Activated += (_, _) =>
        {
            // Retour des Paramètres de Windows : l'état « lecteur par défaut » est relu.
            if (_vm.IsSettingsOpen)
            {
                _vm.RefreshDefaultAppStatus();
            }
        };
        DpiChanged += (_, e) =>
        {
            _vm.SetDpiScale(e.NewDpi.DpiScaleX);
            Dispatcher.BeginInvoke(AlignOverlay);
        };
        PreviewKeyDown += (_, e) => KeyRouter.HandleKeyDown(e, _vm);
        PreviewTextInput += (_, e) => KeyRouter.HandleTextInput(e, _vm);
        Drop += (_, e) => OpenDropped(e);
        DragOver += (_, e) => SetDropEffect(e);
        Closing += OnClosing;
    }

    internal bool IsShuttingDown => _closing;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (Win32.IsKeyboardMenuRequest(msg, wParam, lParam))
                {
                    handled = true; // Voir Win32.IsKeyboardMenuRequest (image par image avec Alt+flèches).
                }

                return IntPtr.Zero;
            });
        }

        ThemeManager.ApplyTitleBar(this);
        _vm.SetDpiScale(VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _vm.PerfMilestone("fenêtre chargée");
        _vm.SetViewportSize(Root.ActualWidth, Root.ActualHeight);
        Activate();
        StartVideoWhenReady();
    }

    /// <summary>
    /// Affiche les contrôles, puis seulement ensuite confie la surface vidéo à LibVLC (qui démarre alors la lecture en attente).
    /// Cet ordre est voulu : afficher la fenêtre transparente pendant que LibVLC crée sa sortie vidéo dans la fenêtre
    /// principale a figé l'interface jusqu'à 17 s sur le runner Windows de la CI.
    /// </summary>
    private void StartVideoWhenReady()
    {
        if (!IsLoaded || VideoHost.VideoHandle == IntPtr.Zero || _videoAttached || _closing)
        {
            return;
        }

        CreateOverlay();
        _videoAttached = true;
        _vm.AttachVideoOutput(VideoHost.VideoHandle);
    }

    private void CreateOverlay()
    {
        if (_overlay is not null || _closing)
        {
            return;
        }

        // Le propriétaire doit être déjà affiché : la fenêtre des contrôles suit alors ses déplacements et sa réduction.
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        _overlay = new PlayerOverlay(_vm, this) { Owner = this };
        var built = stopwatch.Elapsed;
        _overlay.Show();
        AlignOverlay();
        _vm.PerfMilestone($"contrôles affichés (construction {built.TotalMilliseconds:0} ms, affichage {(stopwatch.Elapsed - built).TotalMilliseconds:0} ms)");
        _vm.StartupFinished();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            _vm.CancelHold();
            return;
        }

        Dispatcher.BeginInvoke(AlignOverlay);
    }

    /// <summary>Place la fenêtre des contrôles exactement sur la zone cliente (en pixels physiques).</summary>
    internal void AlignOverlay()
    {
        if (!IsLoaded || WindowState == WindowState.Minimized || PresentationSource.FromVisual(Root) is null)
        {
            return;
        }

        if (_overlay is null)
        {
            return;
        }

        var overlayHandle = new WindowInteropHelper(_overlay).Handle;
        if (overlayHandle == IntPtr.Zero)
        {
            return;
        }

        var topLeft = Root.PointToScreen(new Point(0, 0));
        var bottomRight = Root.PointToScreen(new Point(Root.ActualWidth, Root.ActualHeight));
        Win32.SetWindowPos(
            overlayHandle, IntPtr.Zero,
            (int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y),
            (int)Math.Round(bottomRight.X - topLeft.X), (int)Math.Round(bottomRight.Y - topLeft.Y),
            Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER);
    }

    private void ToggleFullscreen()
    {
        _vm.CancelHold();
        if (!_fullscreen)
        {
            _stateBeforeFullscreen = WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;

            // Passer par « Normal » garantit que la fenêtre maximisée sans bordure couvre aussi la barre des tâches.
            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
            }

            WindowState = WindowState.Maximized;
            _fullscreen = true;
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowState = _stateBeforeFullscreen;
            _fullscreen = false;
        }

        _vm.IsFullscreen = _fullscreen;
        Dispatcher.BeginInvoke(AlignOverlay);
    }

    /// <summary>
    /// Fenêtre ni agrandie ni en plein écran, vidéo horizontale : la hauteur de la fenêtre suit la forme de la vidéo, à
    /// largeur constante, pour que l'image occupe toute la largeur sans bandes noires sur les côtés (avec une barre de
    /// titre classique, une fenêtre de 1280×720 laisse une zone vidéo d'environ 1264×681, plus large que du 16:9).
    /// Une vidéo verticale ne change pas la fenêtre (bandes latérales normales) ; l'image n'est jamais étirée ni rognée.
    /// </summary>
    private void FitWindowToVideo(double aspect)
    {
        if (!_vm.FitWindowToVideo || _fullscreen || WindowState != WindowState.Normal || aspect < 1.0
            || Root.ActualWidth <= 0 || Root.ActualHeight <= 0)
        {
            return;
        }

        var delta = Math.Round(Root.ActualWidth / aspect) - Root.ActualHeight;
        if (Math.Abs(delta) < 2)
        {
            return;
        }

        var height = Math.Max(MinHeight, ActualHeight + delta);
        var top = Top;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero && Win32.WorkArea(handle) is { } work && PresentationSource.FromVisual(this)?.CompositionTarget is { } target)
        {
            var area = new Rect(target.TransformFromDevice.Transform(new Point(work.Left, work.Top)), target.TransformFromDevice.Transform(new Point(work.Right, work.Bottom)));
            height = Math.Min(height, area.Height);
            if (top + height > area.Bottom)
            {
                top = Math.Max(area.Top, area.Bottom - height);
            }
        }

        Top = top;
        Height = height;
        _vm.PerfMilestone(FormattableString.Invariant($"fenêtre adaptée à la vidéo (zone vidéo {Root.ActualWidth:0}x{Root.ActualHeight + (height - ActualHeight):0})"));
    }

    internal void OpenDropped(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            _vm.OpenPath(files[0], "glisser-déposer");
            Activate();
        }
    }

    internal static void SetDropEffect(DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void RestorePlacement(WindowPlacement? placement)
    {
        if (placement is null)
        {
            return;
        }

        // Ne restaure que si la fenêtre reste visible sur l'un des écrans actuels.
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var bounds = new Rect(placement.Left, placement.Top, placement.Width, placement.Height);
        if (!screen.IntersectsWith(bounds) || Rect.Intersect(screen, bounds).Width < 100 || Rect.Intersect(screen, bounds).Height < 60)
        {
            return;
        }

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = placement.Left;
        Top = placement.Top;
        Width = placement.Width;
        Height = placement.Height;
        if (placement.Maximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _closing = true;
        _vm.CancelHold();
        var bounds = RestoreBounds;
        var maximized = WindowState == WindowState.Maximized && !_fullscreen;
        if (_fullscreen)
        {
            maximized = _stateBeforeFullscreen == WindowState.Maximized;
        }

        if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0)
        {
            _settings.Update(s => s.Window = new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, maximized));
        }

        _overlay?.CloseForShutdown();
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        // Molette reçue par la fenêtre principale (si Windows ne l'envoie pas à la fenêtre survolée) :
        // zoom de la vidéo pendant le maintien du clic droit, sinon zoom photo.
        base.OnPreviewMouseWheel(e);
        if (_overlay?.TryZoomWithWheel(e.Delta, e.GetPosition(Root)) == true)
        {
            e.Handled = true;
        }
        else if (_vm.IsPhotoMode)
        {
            var p = e.GetPosition(Root);
            _vm.PhotoWheel(e.Delta, p.X, p.Y);
            e.Handled = true;
        }
    }
}
