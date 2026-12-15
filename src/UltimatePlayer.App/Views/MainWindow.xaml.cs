using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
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
    private DispatcherTimer? _overlayFallback;
    private bool _overlayScheduled;
    private readonly bool _fileToOpen;
    private bool _fullscreen;
    private WindowState _stateBeforeFullscreen = WindowState.Normal;
    private bool _closing;

    /// <param name="fileToOpen">Un fichier sera ouvert juste après l'affichage (lancement depuis l'Explorateur).</param>
    public MainWindow(PlayerViewModel vm, SettingsService settings, bool fileToOpen)
    {
        _vm = vm;
        _settings = settings;
        _fileToOpen = fileToOpen;
        InitializeComponent();
        DataContext = vm;
        RestorePlacement(settings.Current.Window);

        VideoHost.HandleReady += (_, _) =>
        {
            _vm.PerfMilestone("surface vidéo prête");
            _vm.AttachVideoOutput(VideoHost.VideoHandle);
        };
        Root.SizeChanged += (_, e) =>
        {
            _vm.SetViewportSize(e.NewSize.Width, e.NewSize.Height);
            AlignOverlay();
        };
        _vm.FullscreenToggleRequested += (_, _) => ToggleFullscreen();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        LocationChanged += (_, _) => AlignOverlay();
        StateChanged += OnStateChanged;
        Deactivated += (_, _) => _vm.CancelHold();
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
        ThemeManager.ApplyTitleBar(this);
        _vm.SetDpiScale(VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _vm.PerfMilestone("fenêtre chargée");
        _vm.SetViewportSize(Root.ActualWidth, Root.ActualHeight);
        Activate();

        // Les contrôles (fenêtre lourde à construire) attendent la première image, pour ne pas la retarder.
        // Sans fichier à ouvrir, ils sont construits tout de suite ; une minuterie couvre les ouvertures lentes.
        // « Loaded » survient pendant Show(), avant l'ouverture du fichier : l'état du modèle ne suffit pas à décider.
        if (!_fileToOpen || _vm.HasError)
        {
            ScheduleOverlay();
            return;
        }

        _vm.ContentShown += OnContentShown;
        _overlayFallback = new DispatcherTimer(TimeSpan.FromSeconds(1.5), DispatcherPriority.Background, (_, _) => ScheduleOverlay(), Dispatcher);
    }

    private void OnContentShown(object? sender, EventArgs e) => ScheduleOverlay();

    private void ScheduleOverlay()
    {
        _vm.ContentShown -= OnContentShown;
        _overlayFallback?.Stop();
        _overlayFallback = null;
        if (_overlayScheduled)
        {
            return;
        }

        _overlayScheduled = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, CreateOverlay);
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

        _overlayFallback?.Stop();
        _vm.ContentShown -= OnContentShown;
        _overlay?.CloseForShutdown();
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        // Molette reçue par la fenêtre principale (si Windows ne l'envoie pas à la fenêtre survolée) : zoom photo.
        base.OnPreviewMouseWheel(e);
        if (_vm.IsPhotoMode)
        {
            var p = e.GetPosition(Root);
            _vm.PhotoWheel(e.Delta, p.X, p.Y);
            e.Handled = true;
        }
    }
}
