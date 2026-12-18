using UltimatePlayer.Core.Updates;

namespace UltimatePlayer.Tests.Core;

public class UpdateCatalogTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static string Release(string tag = "v0.5.0", bool prerelease = false, string host = "github.com", bool withSums = true, string? setupName = null)
    {
        var version = tag.TrimStart('v');
        setupName ??= $"UltimatePlayer-Setup-{version}.exe";
        var sums = withSums
            ? $$""",{ "name": "SHA256SUMS.txt", "size": 203, "browser_download_url": "https://{{host}}/ZFran6co/UltimatePlayer/releases/download/{{tag}}/SHA256SUMS.txt" }"""
            : string.Empty;
        return $$"""
        {
          "tag_name": "{{tag}}", "draft": false, "prerelease": {{(prerelease ? "true" : "false")}},
          "html_url": "https://github.com/ZFran6co/UltimatePlayer/releases/tag/{{tag}}",
          "assets": [
            { "name": "UltimatePlayer-{{version}}-portable-x64.zip", "size": 205000000, "browser_download_url": "https://{{host}}/ZFran6co/UltimatePlayer/releases/download/{{tag}}/UltimatePlayer-{{version}}-portable-x64.zip" },
            { "name": "{{setupName}}", "size": 136681519, "browser_download_url": "https://{{host}}/ZFran6co/UltimatePlayer/releases/download/{{tag}}/{{setupName}}" }{{sums}}
          ]
        }
        """;
    }

    [Fact]
    public void Lit_la_derniere_version_publiee_et_son_installateur()
    {
        var release = UpdateCatalog.Parse(Release());
        Assert.Equal("0.5.0", release.Version);
        Assert.Equal("UltimatePlayer-Setup-0.5.0.exe", release.InstallerName);
        Assert.Equal(136681519, release.InstallerSize);
        Assert.Equal("https://github.com/ZFran6co/UltimatePlayer/releases/download/v0.5.0/UltimatePlayer-Setup-0.5.0.exe", release.InstallerUrl.ToString());
        Assert.EndsWith("/SHA256SUMS.txt", release.ChecksumsUrl.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Refuse_une_preversion_une_autre_source_ou_une_version_sans_empreintes()
    {
        Assert.Equal(UpdateFailure.Verification, Assert.Throws<UpdateException>(() => UpdateCatalog.Parse(Release(prerelease: true))).Failure);
        Assert.Equal(UpdateFailure.Verification, Assert.Throws<UpdateException>(() => UpdateCatalog.Parse(Release(host: "example.com"))).Failure);
        Assert.Equal(UpdateFailure.Verification, Assert.Throws<UpdateException>(() => UpdateCatalog.Parse(Release(withSums: false))).Failure);
        Assert.Equal(UpdateFailure.Verification, Assert.Throws<UpdateException>(() => UpdateCatalog.Parse("{ pas du json")).Failure);
        Assert.Equal(UpdateFailure.Verification, Assert.Throws<UpdateException>(() => UpdateCatalog.Parse(Release(tag: "deps-libmpv"))).Failure);
    }

    [Fact]
    public void Sans_installateur_Windows_le_paquet_est_incompatible()
    {
        var failure = Assert.Throws<UpdateException>(() => UpdateCatalog.Parse(Release(setupName: "UltimatePlayer-0.5.0-arm64.msix")));
        Assert.Equal(UpdateFailure.Incompatible, failure.Failure);
    }

    [Theory]
    [InlineData("0.5.0", "0.4.0", true)]
    [InlineData("0.4.1", "0.4.0", true)]
    [InlineData("1.0.0", "0.9.9", true)]
    [InlineData("0.10.0", "0.9.0", true)]
    [InlineData("0.4.0", "0.4.0", false)]
    [InlineData("0.4.0", "0.5.0", false)]
    [InlineData("0.4.0", "0.0.0-ci.15", true)]
    [InlineData("0.4.0", "0.0.0-dev", true)]
    [InlineData("0.5.0", "0.5.0-beta.2", true)]
    [InlineData("0.5.0-beta.10", "0.5.0-beta.2", true)]
    [InlineData("0.5.0-beta.1", "0.5.0", false)]
    [InlineData("v0.5.0", "0.4.0+abc", true)]
    public void Compare_les_versions(string candidate, string current, bool newer)
    {
        Assert.Equal(newer, UpdateCatalog.IsNewer(candidate, current));
    }

    [Fact]
    public void Trouve_l_empreinte_de_l_installateur()
    {
        var sums = $"{Hash.ToUpperInvariant()}  UltimatePlayer-Setup-0.5.0.exe\r\n{new string('f', 64)}  UltimatePlayer-0.5.0-portable-x64.zip\r\n";
        Assert.Equal(Hash, UpdateCatalog.ExpectedHash(sums, "UltimatePlayer-Setup-0.5.0.exe"));
        Assert.Null(UpdateCatalog.ExpectedHash(sums, "autre.exe"));
        Assert.Null(UpdateCatalog.ExpectedHash("pas une empreinte  UltimatePlayer-Setup-0.5.0.exe", "UltimatePlayer-Setup-0.5.0.exe"));
    }

    [Fact]
    public void Lit_le_numero_sans_exiger_les_fichiers()
    {
        // Une version en cours de construction (fichiers pas encore ajoutés) donne quand même son numéro.
        Assert.Equal("0.5.0", UpdateCatalog.ReadVersion(Release(withSums: false, setupName: "absent.txt")));
        Assert.Throws<UpdateException>(() => UpdateCatalog.ReadVersion(Release(tag: "deps-libmpv")));
    }
}
