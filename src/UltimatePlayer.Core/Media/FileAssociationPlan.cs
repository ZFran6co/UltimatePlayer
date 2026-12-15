namespace UltimatePlayer.Core.Media;

/// <summary>Valeur de registre à écrire sous HKEY_CURRENT_USER (nom vide : valeur par défaut de la clé).</summary>
public sealed record RegistryValue(string Subkey, string Name, string Data);

/// <summary>
/// Enregistrement d'Ultimate Player auprès de Windows, pour l'utilisateur courant uniquement (HKCU) :
/// ProgID par catégorie, entrée « Ouvrir avec », Capabilities et RegisteredApplications.
/// C'est le mécanisme officiel pour qu'une application soit proposée dans « Applications par défaut ».
/// <para>
/// Les mêmes valeurs sont écrites par l'installateur (installer/UltimatePlayer.iss, vérifié par les tests) et par le
/// bouton « Définir Ultimate Player comme lecteur par défaut ». Le choix par défaut lui-même (clé UserChoice, protégée
/// par Windows) n'est jamais écrit : seul l'utilisateur le confirme dans les Paramètres de Windows.
/// </para>
/// </summary>
public static class FileAssociationPlan
{
    /// <summary>Nom affiché dans Windows.</summary>
    public const string DisplayName = "Ultimate Player";

    /// <summary>Identifiant technique (inchangé depuis la version 0.1 : clés de registre, exécutable).</summary>
    public const string RegisteredAppName = "UltimatePlayer";

    public const string ExecutableName = "UltimatePlayer.exe";

    public const string CapabilitiesKey = @"Software\UltimatePlayer\Capabilities";

    public const string Description = "Lecteur vidéo, audio et photo rapide pour un usage personnel.";

    /// <summary>ProgID d'une catégorie de fichiers.</summary>
    public static string ProgIdFor(MediaKind kind) => kind switch
    {
        MediaKind.Video => "UltimatePlayer.Video",
        MediaKind.Animation => "UltimatePlayer.Animation",
        MediaKind.Audio => "UltimatePlayer.Audio",
        MediaKind.Image => "UltimatePlayer.Image",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Tous les ProgID d'Ultimate Player, avec leur description affichée par l'Explorateur.</summary>
    public static IReadOnlyList<(string ProgId, string TypeName)> ProgIds { get; } =
    [
        ("UltimatePlayer.Video", "Vidéo (Ultimate Player)"),
        ("UltimatePlayer.Animation", "Animation GIF (Ultimate Player)"),
        ("UltimatePlayer.Audio", "Audio (Ultimate Player)"),
        ("UltimatePlayer.Image", "Image (Ultimate Player)"),
    ];

    /// <summary>Extensions enregistrées par l'installateur : toutes, sauf celles qui dépendent d'un codec de Windows.</summary>
    public static IReadOnlyList<string> InstallerExtensions { get; } =
        [.. MediaFormats.AllExtensions.Where(e => !MediaFormats.CodecDependentExtensions.Contains(e))];

    /// <summary>Commande d'ouverture : chemin et fichier entre guillemets (espaces, accents, chemins longs).</summary>
    public static string OpenCommand(string executablePath) => $"\"{executablePath}\" \"%1\"";

    /// <summary>Valeurs à écrire pour cet exécutable et ces extensions.</summary>
    public static IReadOnlyList<RegistryValue> Build(string executablePath, IEnumerable<string> extensions)
    {
        ArgumentException.ThrowIfNullOrEmpty(executablePath);
        ArgumentNullException.ThrowIfNull(extensions);
        var command = OpenCommand(executablePath);
        var icon = $"\"{executablePath}\",0";
        var values = new List<RegistryValue>();

        foreach (var (progId, typeName) in ProgIds)
        {
            values.Add(new($@"Software\Classes\{progId}", "", typeName));
            values.Add(new($@"Software\Classes\{progId}\DefaultIcon", "", icon));
            values.Add(new($@"Software\Classes\{progId}\shell\open", "FriendlyAppName", DisplayName));
            values.Add(new($@"Software\Classes\{progId}\shell\open\command", "", command));
        }

        values.Add(new($@"Software\Classes\Applications\{ExecutableName}", "FriendlyAppName", DisplayName));
        values.Add(new($@"Software\Classes\Applications\{ExecutableName}\shell\open\command", "", command));
        values.Add(new(CapabilitiesKey, "ApplicationName", DisplayName));
        values.Add(new(CapabilitiesKey, "ApplicationDescription", Description));
        values.Add(new(@"Software\RegisteredApplications", RegisteredAppName, CapabilitiesKey));

        foreach (var extension in extensions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var kind = MediaFormats.GetKind(extension);
            if (kind == MediaKind.Unsupported)
            {
                throw new ArgumentException($"Extension non gérée : {extension}", nameof(extensions));
            }

            var progId = ProgIdFor(kind);
            values.Add(new($@"Software\Classes\{extension}\OpenWithProgids", progId, ""));
            values.Add(new($@"Software\Classes\Applications\{ExecutableName}\SupportedTypes", extension, ""));
            values.Add(new($@"{CapabilitiesKey}\FileAssociations", extension, progId));
        }

        return values;
    }

    /// <summary>
    /// Vrai si le gestionnaire par défaut actuel d'une extension (ProgID ou exécutable renvoyé par Windows) est
    /// Ultimate Player.
    /// </summary>
    public static bool IsOurHandler(string? progIdOrApplication, string? executablePath, string ourExecutablePath)
    {
        if (!string.IsNullOrEmpty(progIdOrApplication)
            && (ProgIds.Any(p => string.Equals(p.ProgId, progIdOrApplication, StringComparison.OrdinalIgnoreCase))
                || string.Equals(progIdOrApplication, $@"Applications\{ExecutableName}", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return !string.IsNullOrEmpty(executablePath)
               && string.Equals(Path.GetFullPath(executablePath), Path.GetFullPath(ourExecutablePath), StringComparison.OrdinalIgnoreCase);
    }
}
