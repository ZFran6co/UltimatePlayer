namespace UltimatePlayer.Core.Playlist;

/// <summary>Résultat d'une mise à jour en direct de la liste (ajout, suppression, renommage).</summary>
/// <param name="Changed">La liste a changé.</param>
/// <param name="CurrentRemoved">Le fichier en cours a disparu : l'application doit ouvrir <paramref name="NewCurrent"/>.</param>
/// <param name="NewCurrent">Nouveau fichier courant si le précédent a disparu (<c>null</c> si la liste est vide).</param>
/// <param name="CurrentRenamed">Le fichier en cours a été renommé : même média, nouveau chemin.</param>
public readonly record struct PlaylistUpdate(bool Changed, bool CurrentRemoved = false, PlaylistItem? NewCurrent = null, bool CurrentRenamed = false)
{
    public static PlaylistUpdate None => default;
}
