namespace UltimatePlayer.Core.Sorting;

/// <summary>
/// Compare des chemins par nom de fichier, en tri naturel : d'abord le nom sans extension,
/// puis l'extension. C'est ce que fait l'Explorateur (« clip.mp4 » avant « clip (2).mp4 »).
/// </summary>
public sealed class FileNameComparer : IComparer<string>
{
    private readonly NaturalStringComparer _natural;

    public FileNameComparer(NaturalStringComparer? natural = null)
    {
        _natural = natural ?? NaturalStringComparer.Instance;
    }

    public static FileNameComparer Instance { get; } = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        var nameX = Path.GetFileName(x.AsSpan());
        var nameY = Path.GetFileName(y.AsSpan());

        var result = _natural.CompareNatural(Path.GetFileNameWithoutExtension(nameX), Path.GetFileNameWithoutExtension(nameY));
        if (result != 0)
        {
            return result;
        }

        result = _natural.CompareNatural(Path.GetExtension(nameX), Path.GetExtension(nameY));
        if (result != 0)
        {
            return result;
        }

        // Ordre total : départage sur le nom complet puis sur le chemin.
        result = _natural.Compare(nameX.ToString(), nameY.ToString());
        return result != 0 ? result : Math.Sign(string.CompareOrdinal(x, y));
    }
}
