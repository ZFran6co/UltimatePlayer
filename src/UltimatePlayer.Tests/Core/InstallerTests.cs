using UltimatePlayer.Core.Media;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

/// <summary>L'installateur déclare exactement les extensions gérées par l'application.</summary>
public class InstallerTests
{
    private static string ReadScript() =>
        File.ReadAllText(Path.Combine(TestTools.RepositoryRoot, "installer", "UltimatePlayer.iss"));

    [Fact]
    public void Chaque_extension_geree_est_declaree_dans_l_installateur()
    {
        var script = ReadScript();
        foreach (var extension in MediaFormats.AllExtensions)
        {
            var progId = MediaFormats.GetKind(extension) switch
            {
                MediaKind.Video => "UltimatePlayer.Video",
                MediaKind.Animation => "UltimatePlayer.Animation",
                MediaKind.Audio => "UltimatePlayer.Audio",
                MediaKind.Image => "UltimatePlayer.Image",
                _ => throw new InvalidOperationException(extension),
            };

            Assert.Contains($@"Software\Classes\{extension}\OpenWithProgids""; ValueType: string; ValueName: ""{progId}""", script, StringComparison.Ordinal);
            Assert.Contains($@"FileAssociations""; ValueType: string; ValueName: ""{extension}""; ValueData: ""{progId}""", script, StringComparison.Ordinal);
            Assert.Contains($@"SupportedTypes""; ValueType: string; ValueName: ""{extension}""", script, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void L_installateur_ne_declare_aucune_extension_non_geree()
    {
        var script = ReadScript();
        var declared = System.Text.RegularExpressions.Regex.Matches(script, @"Software\\Classes\\(\.[a-z0-9]+)\\OpenWithProgids")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(MediaFormats.AllExtensions.ToHashSet(StringComparer.Ordinal), declared);
    }

    [Fact]
    public void L_installation_se_fait_par_utilisateur_sans_droits_administrateur()
    {
        var script = ReadScript();
        Assert.Contains("PrivilegesRequired=lowest", script, StringComparison.Ordinal);
        Assert.Contains(@"DefaultDirName={autopf}\UltimatePlayer", script, StringComparison.Ordinal);
        Assert.DoesNotContain("HKLM", script, StringComparison.Ordinal);
        Assert.Contains(@"Software\RegisteredApplications", script, StringComparison.Ordinal);
    }
}
