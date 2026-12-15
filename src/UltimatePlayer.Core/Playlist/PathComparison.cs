namespace UltimatePlayer.Core.Playlist;

/// <summary>Comparaison de chemins adaptée au système : insensible à la casse sous Windows.</summary>
public static class PathComparison
{
    public static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static StringComparison Comparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static bool AreSame(string? a, string? b) => string.Equals(a, b, Comparison);
}
