using System.Xml.Linq;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

/// <summary>
/// Vérifications statiques des fichiers XAML de l'application (le projet WPF ne s'exécute pas sous Linux).
/// </summary>
public class XamlBindingTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    public static TheoryData<string> XamlFiles()
    {
        var data = new TheoryData<string>();
        var root = Path.Combine(TestTools.RepositoryRoot, "src", "UltimatePlayer.App");
        foreach (var file in Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetRelativePath(root, file));
        }

        return data;
    }

    /// <summary>
    /// Un élément qui change son propre DataContext résout aussi ses autres liaisons dans ce nouveau contexte.
    /// Une liaison qui repart du chemin du DataContext (« Cut.IsOpen » à côté de DataContext="{Binding Cut}") a donc été
    /// écrite pour le contexte parent et ne trouve rien : c'était la cause du panneau Cut toujours visible.
    /// </summary>
    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void Aucune_liaison_ne_partage_l_element_qui_change_de_DataContext(string relativePath)
    {
        var path = Path.Combine(TestTools.RepositoryRoot, "src", "UltimatePlayer.App", relativePath);
        var document = XDocument.Load(path, LoadOptions.SetLineInfo);
        var problems = new List<string>();

        foreach (var element in document.Descendants())
        {
            var dataContext = element.Attribute("DataContext")?.Value;
            if (dataContext is null || !dataContext.TrimStart().StartsWith("{Binding", StringComparison.Ordinal))
            {
                continue;
            }

            var contextPath = BindingPath(dataContext);
            if (string.IsNullOrEmpty(contextPath))
            {
                continue;
            }

            var line = ((System.Xml.IXmlLineInfo)element).LineNumber;
            foreach (var attribute in element.Attributes().Where(a => a.Name.LocalName != "DataContext"))
            {
                if (IsContextRelativeBinding(attribute.Value) && StartsWithPath(BindingPath(attribute.Value), contextPath))
                {
                    problems.Add($"ligne {line} : {attribute.Name.LocalName}=\"{attribute.Value}\"");
                }
            }

            // Syntaxe « propriété-élément » : <Border.Visibility><Binding Path="…" /></Border.Visibility>.
            foreach (var property in element.Elements().Where(e => e.Name.LocalName.StartsWith(element.Name.LocalName + ".", StringComparison.Ordinal)))
            {
                foreach (var binding in property.Elements(Presentation + "Binding"))
                {
                    if (binding.Attribute("RelativeSource") is null && binding.Attribute("ElementName") is null && binding.Attribute("Source") is null
                        && StartsWithPath(binding.Attribute("Path")?.Value, contextPath))
                    {
                        problems.Add($"ligne {line} : {property.Name.LocalName} lié à « {binding.Attribute("Path")?.Value} »");
                    }
                }
            }
        }

        Assert.True(problems.Count == 0, $"{relativePath} : liaisons résolues dans le DataContext que l'élément se donne lui-même :{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }

    /// <summary>Une propriété donnée à la fois en attribut et en élément (Style="…" et &lt;TextBlock.Style&gt;) fait échouer le chargement.</summary>
    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void Aucune_propriete_n_est_definie_deux_fois(string relativePath)
    {
        var path = Path.Combine(TestTools.RepositoryRoot, "src", "UltimatePlayer.App", relativePath);
        var document = XDocument.Load(path, LoadOptions.SetLineInfo);
        var problems = new List<string>();
        foreach (var element in document.Descendants())
        {
            foreach (var property in element.Elements().Where(e => e.Name.LocalName.StartsWith(element.Name.LocalName + ".", StringComparison.Ordinal)))
            {
                var name = property.Name.LocalName[(element.Name.LocalName.Length + 1)..];
                if (element.Attribute(name) is not null)
                {
                    problems.Add($"ligne {((System.Xml.IXmlLineInfo)element).LineNumber} : {name}");
                }
            }
        }

        Assert.True(problems.Count == 0, $"{relativePath} : propriétés définies deux fois :{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }

    [Fact]
    public void Le_panneau_Cut_se_masque_selon_son_propre_etat()
    {
        var path = Path.Combine(TestTools.RepositoryRoot, "src", "UltimatePlayer.App", "Views", "PlayerOverlay.xaml");
        var document = XDocument.Load(path);
        var panel = document.Descendants().Single(e => (string?)e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "CutPanel");
        Assert.Equal("{Binding Cut}", panel.Attribute("DataContext")?.Value);
        Assert.StartsWith("{Binding IsOpen,", panel.Attribute("Visibility")?.Value, StringComparison.Ordinal);
    }

    /// <summary>Chemin d'une liaison écrite en extension : « {Binding Cut.IsOpen, … } » ou « {Binding Path=Cut.IsOpen} ».</summary>
    private static string? BindingPath(string value)
    {
        var inner = value.Trim().TrimStart('{').TrimEnd('}').Trim();
        if (!inner.StartsWith("Binding", StringComparison.Ordinal))
        {
            return null;
        }

        inner = inner["Binding".Length..].Trim();
        var first = inner.Split(',')[0].Trim();
        if (first.StartsWith("Path=", StringComparison.Ordinal))
        {
            return first["Path=".Length..].Trim();
        }

        if (first.Contains('=', StringComparison.Ordinal))
        {
            var named = inner.Split(',').Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith("Path=", StringComparison.Ordinal));
            return named?["Path=".Length..].Trim();
        }

        return first;
    }

    private static bool StartsWithPath(string? path, string contextPath) =>
        path is not null && (path == contextPath || path.StartsWith(contextPath + ".", StringComparison.Ordinal));

    private static bool IsContextRelativeBinding(string value)
    {
        var trimmed = value.TrimStart();
        if (!trimmed.StartsWith("{Binding", StringComparison.Ordinal))
        {
            return false;
        }

        return !trimmed.Contains("RelativeSource", StringComparison.Ordinal)
               && !trimmed.Contains("ElementName", StringComparison.Ordinal)
               && !trimmed.Contains("Source=", StringComparison.Ordinal);
    }
}
