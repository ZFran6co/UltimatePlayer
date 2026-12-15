using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltimatePlayer.Core.Media;
using UltimatePlayer.Windows;

namespace UltimatePlayer.App.ViewModels;

/// <summary>Section « Lecteur par défaut » des réglages.</summary>
public partial class PlayerViewModel
{
    [ObservableProperty]
    private string _defaultAppSummary = string.Empty;

    [ObservableProperty]
    private string? _defaultAppPending;

    [ObservableProperty]
    private bool _isDefaultForAll;

    /// <summary>Retour du dernier clic sur le bouton (préparation, ouverture de Windows, erreur).</summary>
    [ObservableProperty]
    private string? _defaultAppMessage;

    [ObservableProperty]
    private bool _defaultAppMessageIsError;

    private static string ExecutablePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, FileAssociationPlan.ExecutableName);

    /// <summary>Relit dans Windows (sans rien écrire) l'état par défaut de chaque extension gérée.</summary>
    public void RefreshDefaultAppStatus()
    {
        try
        {
            var extensions = FileAssociations.SupportedExtensions();
            var states = FileAssociations.GetDefaults(extensions, ExecutablePath)
                .Select(d => (d.Extension, d.Kind, d.IsDefault))
                .ToList();
            var report = DefaultAppReport.From(states, FileAssociations.IsRegistered());
            DefaultAppSummary = report.Summary;
            DefaultAppPending = report.Pending;
            IsDefaultForAll = report.IsDefaultForAll;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            _logger.Warn($"Lecture des associations impossible : {ex.Message}");
            DefaultAppSummary = "Impossible de lire les associations de fichiers de Windows.";
            DefaultAppPending = null;
            IsDefaultForAll = false;
        }
    }

    /// <summary>
    /// « Définir Ultimate Player comme lecteur par défaut » : enregistre les associations (HKCU), puis ouvre la page
    /// officielle de Windows. Windows seul confirme le choix ; l'état affiché est relu, jamais supposé.
    /// </summary>
    [RelayCommand]
    private void SetAsDefaultPlayer()
    {
        var extensions = FileAssociations.SupportedExtensions();
        var registration = FileAssociations.Register(ExecutablePath, extensions);
        if (!registration.Succeeded)
        {
            _logger.Warn($"Enregistrement des associations refusé : {registration.Error}");
            DefaultAppMessage = $"Windows a refusé l'enregistrement des associations ({registration.Error}). Rien n'a été modifié.";
            DefaultAppMessageIsError = true;
            RefreshDefaultAppStatus();
            return;
        }

        _logger.Info($"Associations préparées pour {registration.ExtensionCount} extensions ({ExecutablePath}).");
        var portable = !FileAssociations.IsInstalledCopy(ExecutablePath);
        var portableNote = portable
            ? " Version portable : les associations pointent vers ce dossier ; si vous le déplacez, cliquez de nouveau sur ce bouton."
            : string.Empty;

        if (FileAssociations.OpenDefaultAppsSettings())
        {
            DefaultAppMessage =
                $"Associations préparées pour {registration.ExtensionCount} types de fichiers. Windows doit maintenant confirmer : "
                + "dans la fenêtre des applications par défaut, choisissez Ultimate Player (bouton « Définir par défaut » "
                + "s'il est proposé, sinon type par type). L'état ci-dessus se met à jour à votre retour." + portableNote;
            DefaultAppMessageIsError = false;
        }
        else
        {
            DefaultAppMessage =
                $"Associations préparées pour {registration.ExtensionCount} types de fichiers, mais les Paramètres de Windows "
                + "n'ont pas pu s'ouvrir. Ouvrez Paramètres > Applications > Applications par défaut > Ultimate Player." + portableNote;
            DefaultAppMessageIsError = true;
        }

        RefreshDefaultAppStatus();
    }
}
