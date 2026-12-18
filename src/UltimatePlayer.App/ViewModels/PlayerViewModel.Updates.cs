using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltimatePlayer.App.Infrastructure;
using UltimatePlayer.Core.Updates;

namespace UltimatePlayer.App.ViewModels;

/// <summary>
/// Section « Mises à jour » des réglages (sous « À propos ») : « Vérifier les mises à jour », puis « Mettre à jour
/// maintenant » quand une version plus récente est publiée.
/// </summary>
public partial class PlayerViewModel
{
    private UpdateService? _updates;
    private UpdateRelease? _availableUpdate;
    private CancellationTokenSource? _updateCancellation;

    [ObservableProperty]
    private string _updateStatus = "Recherchez la dernière version publiée d'Ultimate Player.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand), nameof(InstallUpdateCommand))]
    private bool _isUpdateBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallUpdateCommand))]
    private bool _isUpdateAvailable;

    [ObservableProperty]
    private bool _isUpdateProgressVisible;

    [ObservableProperty]
    private double _updateProgress;

    /// <summary>L'application demande sa fermeture : l'installateur prend le relais.</summary>
    public event EventHandler? UpdateInstallStarted;

    private UpdateService Updates => _updates ??= new UpdateService(_logger, AppVersion);

    /// <summary>Au démarrage : message si une mise à jour vient d'être installée.</summary>
    private void AnnounceCompletedUpdate()
    {
        if (Updates.TakeCompletedUpdate() is { } version)
        {
            UpdateStatus = $"Installation terminée : Ultimate Player {version} est en service.";
            ShowToast($"Mise à jour installée : Ultimate Player {version}", 5);
            _logger.Info($"Mises à jour : version {version} installée et en service.");
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private async Task CheckForUpdatesAsync()
    {
        IsUpdateBusy = true;
        IsUpdateAvailable = false;
        _availableUpdate = null;
        UpdateStatus = "Recherche en cours…";
        _updateCancellation?.Dispose();
        _updateCancellation = new CancellationTokenSource();
        try
        {
            var release = await Updates.CheckAsync(_updateCancellation.Token);
            if (release is null)
            {
                UpdateStatus = $"Ultimate Player est déjà à jour (version {AppVersion}).";
            }
            else
            {
                _availableUpdate = release;
                IsUpdateAvailable = true;
                UpdateStatus = UpdateService.IsInstalledCopy() || UpdateService.DryRun
                    ? $"Mise à jour disponible : version {release.Version} (vous avez la {AppVersion})."
                    : $"Mise à jour disponible : version {release.Version}. Version portable : la nouvelle archive se télécharge depuis la page de la version.";
            }
        }
        catch (UpdateException ex)
        {
            UpdateStatus = Describe(ex);
            _logger.Warn($"Mises à jour : {ex.Message}");
        }
        finally
        {
            IsUpdateBusy = false;
        }
    }

    private bool CanCheckForUpdates() => !IsUpdateBusy;

    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private async Task InstallUpdateAsync()
    {
        if (_availableUpdate is not { } release)
        {
            return;
        }

        if (!UpdateService.IsInstalledCopy() && !UpdateService.DryRun)
        {
            UpdateService.OpenPage(release.PageUrl);
            UpdateStatus = $"Version portable : téléchargez UltimatePlayer-{release.Version}-portable-x64.zip sur la page qui vient de s'ouvrir.";
            return;
        }

        IsUpdateBusy = true;
        IsUpdateProgressVisible = true;
        UpdateProgress = 0;
        UpdateStatus = $"Téléchargement en cours (version {release.Version})…";
        _updateCancellation?.Dispose();
        _updateCancellation = new CancellationTokenSource();
        try
        {
            var progress = new Progress<double>(value =>
            {
                UpdateProgress = value * 100;
                UpdateStatus = $"Téléchargement en cours (version {release.Version}) : {value * 100:0} %";
            });
            var installer = await Updates.DownloadAsync(release, progress, _updateCancellation.Token);
            UpdateStatus = "Préparation de l'installation : installateur vérifié (taille et empreinte SHA-256).";
            if (UpdateService.DryRun)
            {
                _logger.Info($"Mises à jour : essai à blanc, installateur {release.Version} vérifié, non lancé.");
                return;
            }

            Updates.StartInstaller(installer, release.Version);
            UpdateStatus = "Installation en cours : Ultimate Player se ferme et se relancera tout seul.";
            await Task.Delay(800);
            UpdateInstallStarted?.Invoke(this, EventArgs.Empty);
        }
        catch (UpdateException ex)
        {
            UpdateStatus = Describe(ex);
            _logger.Warn($"Mises à jour : {ex.Message}");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.IOException or UnauthorizedAccessException)
        {
            UpdateStatus = $"Erreur : l'installateur n'a pas pu être lancé ({ex.Message}).";
            _logger.Warn($"Mises à jour : lancement de l'installateur impossible : {ex.Message}");
        }
        finally
        {
            IsUpdateBusy = false;
            IsUpdateProgressVisible = false;
        }
    }

    private bool CanInstallUpdate() => IsUpdateAvailable && !IsUpdateBusy;

    private static string Describe(UpdateException ex) => ex.Failure switch
    {
        UpdateFailure.Connection => $"Erreur de connexion : {ex.Message}",
        UpdateFailure.Incompatible => $"Paquet incompatible : {ex.Message}",
        _ => $"Erreur de vérification : {ex.Message}",
    };
}
