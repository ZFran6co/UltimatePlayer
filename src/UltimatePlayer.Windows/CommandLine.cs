namespace UltimatePlayer.Windows;

/// <summary>Lecture des arguments reçus de l'Explorateur.</summary>
public static class CommandLine
{
    /// <summary>
    /// Chemins de fichiers passés en argument, traités tels quels (espaces, accents, caractères spéciaux,
    /// chemins longs, UNC) et rendus absolus. Les options éventuelles (commençant par « -- ») sont ignorées.
    /// </summary>
    public static IReadOnlyList<string> GetFiles(IEnumerable<string> args)
    {
        var files = new List<string>();
        foreach (var raw in args)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var trimmed = raw.Trim().Trim('"');
            try
            {
                files.Add(Path.GetFullPath(trimmed));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                files.Add(trimmed);
            }
        }

        return files;
    }
}
