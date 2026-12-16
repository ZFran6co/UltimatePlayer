using System.Globalization;

namespace UltimatePlayer.Core.Playback;

/// <summary>Vitesses de lecture proposées et raccourcis associés.</summary>
public static class PlaybackSpeeds
{
    public const double Normal = 1.0;

    /// <summary>Vitesse appliquée pendant le maintien du clic gauche.</summary>
    public const double Hold = 2.0;

    public static IReadOnlyList<double> All { get; } = [0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0];

    public static double Minimum => All[0];

    public static double Maximum => All[^1];

    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Touches 0, 1, 2 et 3 : 1x, 1,5x, 2x et 3x.</summary>
    public static double? FromShortcutDigit(int digit) => digit switch
    {
        0 => 1.0,
        1 => 1.5,
        2 => 2.0,
        3 => 3.0,
        _ => null,
    };

    /// <summary>Libellé français : « 0,25x », « 1x », « 1,5x ».</summary>
    public static string Format(double speed) => speed.ToString("0.##", French) + "x";

    /// <summary>Libellé du bouton de vitesse de la barre de lecture : « x1 », « x1,5 », « x0,25 ».</summary>
    public static string FormatButton(double speed) => "x" + speed.ToString("0.##", French);

    /// <summary>Famille d'une vitesse dans le menu : « Ralenti », « Vitesse normale » ou « Lecture accélérée ».</summary>
    public static string Group(double speed) => IsNormal(speed) ? "Vitesse normale" : speed < Normal ? "Ralenti" : "Lecture accélérée";

    /// <summary>Intitulé à afficher au-dessus de cette vitesse dans le menu (la première de sa famille), sinon null.</summary>
    public static string? GroupHeader(double speed)
    {
        var index = -1;
        for (var i = 0; i < All.Count; i++)
        {
            if (Math.Abs(All[i] - speed) < 1e-9)
            {
                index = i;
                break;
            }
        }

        return index switch
        {
            < 0 => null,
            0 => Group(speed),
            _ => Group(All[index - 1]) == Group(speed) ? null : Group(speed),
        };
    }

    /// <summary>Ramène une valeur quelconque à la vitesse proposée la plus proche.</summary>
    public static double Normalize(double speed)
    {
        if (double.IsNaN(speed) || speed <= 0)
        {
            return Normal;
        }

        var best = All[0];
        foreach (var candidate in All)
        {
            if (Math.Abs(candidate - speed) < Math.Abs(best - speed))
            {
                best = candidate;
            }
        }

        return best;
    }

    public static bool IsNormal(double speed) => Math.Abs(speed - Normal) < 0.001;

    /// <summary>Vitesse suivante ou précédente dans la liste (pour une éventuelle molette ou un raccourci).</summary>
    public static double Step(double current, int direction)
    {
        var index = IndexOf(Normalize(current));
        var target = Math.Clamp(index + Math.Sign(direction), 0, All.Count - 1);
        return All[target];
    }

    private static int IndexOf(double speed)
    {
        for (var i = 0; i < All.Count; i++)
        {
            if (Math.Abs(All[i] - speed) < 0.001)
            {
                return i;
            }
        }

        return 3;
    }
}
