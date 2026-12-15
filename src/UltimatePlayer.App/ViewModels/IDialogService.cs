namespace UltimatePlayer.App.ViewModels;

/// <summary>Fenêtres de dialogue, fournies par la vue (les modèles de vue n'ouvrent aucune fenêtre eux-mêmes).</summary>
public interface IDialogService
{
    /// <summary>
    /// Demande s'il faut supprimer l'original après un Cut réussi.
    /// Renvoie vrai uniquement si l'utilisateur clique explicitement sur « Oui, supprimer l'original ».
    /// </summary>
    bool ConfirmDeleteOriginal(string clipName, string originalName);

    /// <summary>Choix d'un fichier à ouvrir (null si annulé).</summary>
    string? PickFileToOpen(string? initialFolder);

    /// <summary>Message important qui demande une lecture attentive (échec de suppression…).</summary>
    void ShowMessage(string title, string message);
}
