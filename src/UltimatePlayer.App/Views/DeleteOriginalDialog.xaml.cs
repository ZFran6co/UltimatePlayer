using System.Windows;
using UltimatePlayer.App.Infrastructure;

namespace UltimatePlayer.App.Views;

/// <summary>
/// Proposition de suppression de l'original après un Cut vérifié. Le résultat n'est vrai que sur un clic
/// explicite du bouton « Oui, supprimer l'original » ; tout le reste (Entrée, Espace, Échap, fermeture) vaut « Non ».
/// </summary>
public partial class DeleteOriginalDialog : Window
{
    private bool _confirmed;

    public DeleteOriginalDialog(string clipName, string originalName)
    {
        InitializeComponent();
        ClipText.Text = $"Clip enregistré : {clipName}";
        OriginalText.Text = $"Original : {originalName}";
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += (_, _) => NoButton.Focus();
    }

    public bool Confirmed => _confirmed;

    private void OnYes(object sender, RoutedEventArgs e)
    {
        _confirmed = true;
        DialogResult = true;
    }

    private void OnNo(object sender, RoutedEventArgs e)
    {
        _confirmed = false;
        DialogResult = false;
    }
}
