using System.IO;
using System.Linq;
using System.Windows;
using Microsoft.Win32;
using UltimatePlayer.App.ViewModels;
using UltimatePlayer.Core.Media;

namespace UltimatePlayer.App.Views;

/// <summary>Boîtes de dialogue de l'application, rattachées à la fenêtre principale.</summary>
public sealed class DialogService : IDialogService
{
    public Window? Owner { get; set; }

    public bool ConfirmDeleteOriginal(string clipName, string originalName)
    {
        var dialog = new DeleteOriginalDialog(clipName, originalName);
        if (Owner is { IsLoaded: true } owner)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
        return dialog.Confirmed;
    }

    public string? PickFileToOpen(string? initialFolder)
    {
        var patterns = string.Join(";", MediaFormats.AllExtensions.Order(StringComparer.Ordinal).Select(e => "*" + e));
        var dialog = new OpenFileDialog
        {
            Title = "Ouvrir un fichier",
            Filter = $"Vidéos, sons et photos|{patterns}|Tous les fichiers|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (initialFolder is not null && Directory.Exists(initialFolder))
        {
            dialog.InitialDirectory = initialFolder;
        }

        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public void ShowMessage(string title, string message)
    {
        if (Owner is { IsLoaded: true } owner)
        {
            MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
