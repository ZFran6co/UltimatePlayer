using System.Globalization;

namespace UltimatePlayer.Core.Sorting;

/// <summary>
/// Tri naturel façon Explorateur Windows (StrCmpLogicalW) : insensible à la casse,
/// les suites de chiffres sont comparées comme des nombres (clip_2 avant clip_10),
/// le reste avec une comparaison linguistique (les accents se rangent près de la lettre de base).
/// L'ordre est total et déterministe : deux chaînes différentes ne sont jamais égales.
/// </summary>
public sealed class NaturalStringComparer : IComparer<string>
{
    private const CompareOptions TextOptions =
        CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth;

    private readonly CompareInfo _compareInfo;

    public NaturalStringComparer(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        _compareInfo = culture.CompareInfo;
    }

    /// <summary>Instance partagée, indépendante de la langue du système.</summary>
    public static NaturalStringComparer Instance { get; } = new(CultureInfo.InvariantCulture);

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

        var result = CompareNatural(x.AsSpan(), y.AsSpan());
        if (result != 0)
        {
            return result;
        }

        // Départage pour un ordre total : d'abord sans casse (clip01 / clip1), puis ordinal.
        result = string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
        return result != 0 ? Math.Sign(result) : Math.Sign(string.CompareOrdinal(x, y));
    }

    /// <summary>Comparaison naturelle sans départage (0 si équivalentes : « clip01 » et « Clip1 »).</summary>
    internal int CompareNatural(ReadOnlySpan<char> x, ReadOnlySpan<char> y)
    {
        var ix = 0;
        var iy = 0;
        while (ix < x.Length && iy < y.Length)
        {
            var xDigit = char.IsAsciiDigit(x[ix]);
            var yDigit = char.IsAsciiDigit(y[iy]);

            if (xDigit && yDigit)
            {
                var startX = ix;
                while (ix < x.Length && char.IsAsciiDigit(x[ix]))
                {
                    ix++;
                }

                var startY = iy;
                while (iy < y.Length && char.IsAsciiDigit(y[iy]))
                {
                    iy++;
                }

                var numberX = x[startX..ix].TrimStart('0');
                var numberY = y[startY..iy].TrimStart('0');
                if (numberX.Length != numberY.Length)
                {
                    return numberX.Length < numberY.Length ? -1 : 1;
                }

                var digits = numberX.SequenceCompareTo(numberY);
                if (digits != 0)
                {
                    return Math.Sign(digits);
                }

                continue;
            }

            if (xDigit != yDigit)
            {
                // Un nombre face à du texte : ordre linguistique du reste (chiffres avant lettres,
                // ponctuation avant chiffres, comme l'Explorateur).
                var mixed = _compareInfo.Compare(x[ix..], y[iy..], TextOptions);
                if (mixed != 0)
                {
                    return Math.Sign(mixed);
                }

                return xDigit ? -1 : 1;
            }

            var textStartX = ix;
            while (ix < x.Length && !char.IsAsciiDigit(x[ix]))
            {
                ix++;
            }

            var textStartY = iy;
            while (iy < y.Length && !char.IsAsciiDigit(y[iy]))
            {
                iy++;
            }

            var text = _compareInfo.Compare(x[textStartX..ix], y[textStartY..iy], TextOptions);
            if (text != 0)
            {
                return Math.Sign(text);
            }
        }

        var remainingX = x.Length - ix;
        var remainingY = y.Length - iy;
        return remainingX == remainingY ? 0 : (remainingX < remainingY ? -1 : 1);
    }
}
