namespace UltimatePlayer.Core.Media;

/// <summary>Résumé, pour les réglages, de ce que Windows a réellement retenu comme application par défaut.</summary>
public sealed record DefaultAppReport(string Summary, string? Pending, bool IsDefaultForAll, int DefaultCount, int Total)
{
    /// <summary>
    /// Construit le résumé à partir de l'état lu dans Windows, extension par extension.
    /// Ne parle de réussite que pour ce que Windows confirme.
    /// </summary>
    public static DefaultAppReport From(IReadOnlyList<(string Extension, MediaKind Kind, bool IsDefault)> states, bool registered)
    {
        ArgumentNullException.ThrowIfNull(states);
        if (!registered)
        {
            return new DefaultAppReport(
                "Ultimate Player n'est pas encore enregistré auprès de Windows pour ce compte.", null, false, 0, states.Count);
        }

        if (states.Count == 0)
        {
            return new DefaultAppReport("Aucun type de fichier à vérifier.", null, false, 0, 0);
        }

        var defaults = states.Count(s => s.IsDefault);
        if (defaults == states.Count)
        {
            return new DefaultAppReport(
                $"Windows confirme : Ultimate Player ouvre par défaut tous ses types de fichiers ({states.Count}).", null, true, defaults, states.Count);
        }

        var parts = new[] { MediaKind.Video, MediaKind.Animation, MediaKind.Audio, MediaKind.Image }
            .Select(kind => (Kind: kind, Items: states.Where(s => s.Kind == kind).ToList()))
            .Where(g => g.Items.Count > 0)
            .Select(g => $"{Label(g.Kind)} {g.Items.Count(i => i.IsDefault)}/{g.Items.Count}");
        var summary = defaults == 0
            ? "Windows n'a encore retenu Ultimate Player pour aucun type de fichier."
            : $"Par défaut selon Windows : {string.Join(" · ", parts)}.";
        var pending = "Pas encore par défaut : " + string.Join(", ", states.Where(s => !s.IsDefault).Select(s => s.Extension)) + ".";
        return new DefaultAppReport(summary, pending, false, defaults, states.Count);
    }

    private static string Label(MediaKind kind) => kind switch
    {
        MediaKind.Video => "vidéos",
        MediaKind.Animation => "GIF",
        MediaKind.Audio => "audio",
        MediaKind.Image => "images",
        _ => kind.ToString(),
    };
}
