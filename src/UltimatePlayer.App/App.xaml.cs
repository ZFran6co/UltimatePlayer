using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using UltimatePlayer.App.Infrastructure;
using UltimatePlayer.App.ViewModels;
using UltimatePlayer.App.Views;
using UltimatePlayer.Core;
using UltimatePlayer.Core.Cut;
using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Core.Settings;
using UltimatePlayer.Media;
using UltimatePlayer.Windows;

namespace UltimatePlayer.App;

/// <summary>
/// Démarrage : journal, instance unique, réglages, thème, moteur de lecture (initialisé en parallèle),
/// fenêtre principale, puis ouverture du fichier passé par l'Explorateur.
/// </summary>
public partial class App : Application
{
    private IAppLogger _logger = NullLogger.Instance;
    private RollingFileLogger? _fileLogger;
    private SingleInstance? _singleInstance;
    private SettingsService? _settings;
    private LibVlcEngine? _engine;
    private PlayerViewModel? _viewModel;
    private MainWindow? _window;
    private int _unexpectedErrors;
    private UiStallMonitor? _stallMonitor;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            _fileLogger = new RollingFileLogger(AppPaths.LogDirectory);
            _logger = _fileLogger;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Sans journal, l'application reste utilisable.
            Debug.WriteLine($"Journal indisponible : {ex.Message}");
        }

        var files = CommandLine.GetFiles(e.Args);
        _singleInstance = SingleInstance.Acquire(files, _logger);
        if (!_singleInstance.IsPrimary)
        {
            // Fichier transmis à la fenêtre déjà ouverte, qui passe au premier plan.
            Shutdown(0);
            return;
        }

        _logger.Info($"Démarrage d'UltimatePlayer {PlayerViewModel.GetDisplayVersion()} ({Environment.OSVersion}, {(Environment.Is64BitProcess ? "x64" : "x86")}).");
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        _settings = new SettingsService(new SettingsStore(AppPaths.SettingsFile, _logger), _logger);
        ThemeManager.Apply(_settings.Current.Theme);

        // LibVLC se charge sur son propre thread pendant que la fenêtre s'affiche.
        _engine = new LibVlcEngine(new DispatcherSynchronizationContext(Dispatcher), _logger);
        _ = _engine.InitializeAsync();

        var perf = new PerformanceTracker(_logger, () => Process.GetCurrentProcess().StartTime);
        var dialogs = new DialogService();
        var ffmpeg = FfmpegTools.Locate(AppContext.BaseDirectory);
        _viewModel = new PlayerViewModel(_engine, _settings, _logger, perf, dialogs, ffmpeg);
        _stallMonitor = new UiStallMonitor(Dispatcher, _logger, () => perf.Enabled);
        _viewModel.StartupCompleted += (_, _) => _stallMonitor.MarkStartupFinished();
        _window = new MainWindow(_viewModel, _settings, fileToOpen: files.Count > 0);
        perf.Milestone("fenêtre principale construite");
        dialogs.Owner = _window;
        MainWindow = _window;
        _window.Show();
        perf.Milestone("fenêtre principale affichée");

        if (files.Count > 0)
        {
            _viewModel.OpenPath(files[0], "Explorateur");
        }

        _singleInstance.FilesReceived += (_, received) => Dispatcher.BeginInvoke(() =>
        {
            if (received.Count == 0 || _window is null || _viewModel is null)
            {
                return;
            }

            _viewModel.OpenPath(received[0], "autre instance");
            WindowHelpers.BringToFront(new System.Windows.Interop.WindowInteropHelper(_window).Handle);
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _viewModel?.Cut.CancelForShutdown();
            _stallMonitor?.Dispose();
            _viewModel?.Dispose();
            _engine?.Dispose();
            _settings?.Flush();
            _settings?.Dispose();
            _singleInstance?.Dispose();
            _logger.Info("Fermeture.");
        }
        catch (Exception ex)
        {
            _logger.Error("Erreur à la fermeture", ex);
        }
        finally
        {
            _fileLogger?.Dispose();
        }

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger.Error("Exception non gérée (interface)", e.Exception);
        e.Handled = true;
        if (Interlocked.Increment(ref _unexpectedErrors) <= 3)
        {
            var text = $"Une erreur inattendue s'est produite. L'application continue de fonctionner.\n\nDétail : {e.Exception.Message}\n\nJournal : {AppPaths.LogDirectory}";
            if (_window is { IsLoaded: true } window)
            {
                MessageBox.Show(window, text, "UltimatePlayer", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(text, "UltimatePlayer", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        _logger.Error($"Exception non gérée (arrêt : {e.IsTerminating})", e.ExceptionObject as Exception);

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger.Error("Exception non observée d'une tâche", e.Exception);
        e.SetObserved();
    }
}
