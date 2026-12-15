using System.Text.RegularExpressions;
using UltimatePlayer.Core.Media;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

/// <summary>
/// L'installateur écrit exactement l'enregistrement défini par <see cref="FileAssociationPlan"/>, le même que celui du
/// bouton « Définir Ultimate Player comme lecteur par défaut ».
/// </summary>
public class InstallerTests
{
    private const string InstalledExecutable = @"{app}\UltimatePlayer.exe";

    /// <summary>Script de l'installateur, fins de ligne normalisées (Git l'extrait en CRLF, cf. .gitattributes).</summary>
    private static string ReadScript() =>
        File.ReadAllText(Path.Combine(TestTools.RepositoryRoot, "installer", "UltimatePlayer.iss"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Valeurs écrites par l'installateur : (sous-clé, nom, donnée) des lignes « ValueType: string ».</summary>
    private static HashSet<(string Subkey, string Name, string Data)> InstallerValues()
    {
        var values = new HashSet<(string, string, string)>();
        var pattern = new Regex("""^Root: HKA; Subkey: "(?<key>(?:[^"]|"")*)"; ValueType: string; ValueName: "(?<name>(?:[^"]|"")*)"; ValueData: "(?<data>(?:[^"]|"")*)"(?:;|$)""", RegexOptions.Multiline);
        foreach (Match match in pattern.Matches(ReadScript()))
        {
            static string Unquote(string value) => value.Replace("\"\"", "\"", StringComparison.Ordinal);
            values.Add((Unquote(match.Groups["key"].Value), Unquote(match.Groups["name"].Value), Unquote(match.Groups["data"].Value)));
        }

        return values;
    }

    [Fact]
    public void L_installateur_ecrit_exactement_le_plan_d_association()
    {
        var expected = FileAssociationPlan.Build(InstalledExecutable, FileAssociationPlan.InstallerExtensions)
            .Select(v => (v.Subkey, v.Name, v.Data))
            .ToHashSet();
        var actual = InstallerValues();

        var missing = expected.Except(actual).ToList();
        var extra = actual.Except(expected).ToList();
        Assert.True(missing.Count == 0, "Absent de l'installateur : " + string.Join(" | ", missing));
        Assert.True(extra.Count == 0, "En trop dans l'installateur : " + string.Join(" | ", extra));
    }

    [Fact]
    public void HEIC_et_AVIF_ne_sont_pas_declares_par_l_installateur_mais_nettoyes()
    {
        Assert.DoesNotContain(".heic", FileAssociationPlan.InstallerExtensions);
        Assert.DoesNotContain(".avif", FileAssociationPlan.InstallerExtensions);
        var script = ReadScript();
        foreach (var extension in MediaFormats.CodecDependentExtensions)
        {
            Assert.Contains($@"Software\Classes\{extension}\OpenWithProgids""; ValueType: none; ValueName: ""UltimatePlayer.Image""; Flags: deletevalue", script, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Toutes_les_autres_extensions_gerees_sont_declarees()
    {
        var declared = Regex.Matches(ReadScript(), """Software\\Classes\\(\.[a-z0-9]+)\\OpenWithProgids"; ValueType: string""")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(MediaFormats.AllExtensions.Except(MediaFormats.CodecDependentExtensions).ToHashSet(StringComparer.Ordinal), declared);
    }

    [Fact]
    public void L_installation_se_fait_par_utilisateur_sans_droits_administrateur()
    {
        var script = ReadScript();
        Assert.Contains("PrivilegesRequired=lowest", script, StringComparison.Ordinal);
        Assert.Contains(@"DefaultDirName={autopf}\UltimatePlayer", script, StringComparison.Ordinal);
        Assert.DoesNotContain("HKLM", script, StringComparison.Ordinal);
        Assert.Contains(@"Software\RegisteredApplications", script, StringComparison.Ordinal);
        Assert.DoesNotContain("UserChoice", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Le_nom_affiche_est_Ultimate_Player_et_l_identifiant_technique_est_conserve()
    {
        var script = ReadScript();
        Assert.Contains("AppName=Ultimate Player", script, StringComparison.Ordinal);
        Assert.Contains("AppId={{6F1D3C2A-8B4E-4F7A-9C21-5D0E8A7B3F64}", script, StringComparison.Ordinal);
        Assert.Contains(@"Name: ""{autoprograms}\UltimatePlayer.lnk""", script, StringComparison.Ordinal); // ancien raccourci supprimé
    }
}

public class FileAssociationPlanTests
{
    [Fact]
    public void La_commande_d_ouverture_protege_les_espaces_et_les_accents()
    {
        const string exe = @"C:\Users\Élodie Martin\AppData\Local\Programs\UltimatePlayer\UltimatePlayer.exe";
        Assert.Equal("\"" + exe + "\" \"%1\"", FileAssociationPlan.OpenCommand(exe));
        var values = FileAssociationPlan.Build(exe, [".mp4"]);
        Assert.Contains(values, v => v.Subkey == @"Software\Classes\UltimatePlayer.Video\shell\open\command" && v.Data == "\"" + exe + "\" \"%1\"");
    }

    [Fact]
    public void Chaque_extension_va_vers_le_ProgID_de_sa_categorie()
    {
        var values = FileAssociationPlan.Build(@"C:\x\UltimatePlayer.exe", [".mkv", ".gif", ".flac", ".png"]);
        Assert.Contains(values, v => v.Subkey == @"Software\UltimatePlayer\Capabilities\FileAssociations" && v.Name == ".mkv" && v.Data == "UltimatePlayer.Video");
        Assert.Contains(values, v => v.Name == ".gif" && v.Data == "UltimatePlayer.Animation");
        Assert.Contains(values, v => v.Name == ".flac" && v.Data == "UltimatePlayer.Audio");
        Assert.Contains(values, v => v.Subkey == @"Software\Classes\.png\OpenWithProgids" && v.Name == "UltimatePlayer.Image");
        Assert.Contains(values, v => v.Subkey == @"Software\RegisteredApplications" && v.Name == "UltimatePlayer" && v.Data == FileAssociationPlan.CapabilitiesKey);
        Assert.DoesNotContain(values, v => v.Subkey.Contains("UserChoice", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Une_extension_non_geree_est_refusee()
    {
        Assert.Throws<ArgumentException>(() => FileAssociationPlan.Build(@"C:\x\UltimatePlayer.exe", [".exe"]));
    }

    [Fact]
    public void Le_gestionnaire_par_defaut_est_reconnu_par_ProgID_ou_par_executable()
    {
        const string ours = "/opt/UltimatePlayer/UltimatePlayer.exe";
        Assert.True(FileAssociationPlan.IsOurHandler("UltimatePlayer.Video", null, ours));
        Assert.True(FileAssociationPlan.IsOurHandler(@"Applications\UltimatePlayer.exe", null, ours));
        Assert.True(FileAssociationPlan.IsOurHandler("AppX1234", "/opt/UltimatePlayer/UltimatePlayer.exe", ours));
        Assert.False(FileAssociationPlan.IsOurHandler("VLC.mp4", "/opt/vlc/vlc.exe", ours));
        Assert.False(FileAssociationPlan.IsOurHandler(null, null, ours));
    }

    [Fact]
    public void Le_resume_ne_parle_de_reussite_que_si_Windows_la_confirme()
    {
        var none = DefaultAppReport.From([(".mp4", MediaKind.Video, false), (".mkv", MediaKind.Video, false)], registered: true);
        Assert.False(none.IsDefaultForAll);
        Assert.Contains("aucun", none.Summary, StringComparison.Ordinal);
        Assert.Equal("Pas encore par défaut : .mp4, .mkv.", none.Pending);

        var some = DefaultAppReport.From([(".mp4", MediaKind.Video, true), (".mkv", MediaKind.Video, false), (".png", MediaKind.Image, false)], registered: true);
        Assert.Equal("Par défaut selon Windows : vidéos 1/2 · images 0/1.", some.Summary);
        Assert.False(some.IsDefaultForAll);

        var all = DefaultAppReport.From([(".mp4", MediaKind.Video, true)], registered: true);
        Assert.True(all.IsDefaultForAll);
        Assert.Null(all.Pending);

        var unregistered = DefaultAppReport.From([(".mp4", MediaKind.Video, true)], registered: false);
        Assert.False(unregistered.IsDefaultForAll);
        Assert.Contains("pas encore enregistré", unregistered.Summary, StringComparison.Ordinal);
    }
}
