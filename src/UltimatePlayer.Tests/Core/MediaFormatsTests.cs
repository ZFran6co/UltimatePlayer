using UltimatePlayer.Core.Media;

namespace UltimatePlayer.Tests.Core;

public class MediaFormatsTests
{
    [Theory]
    [InlineData("a.mp4", MediaKind.Video)]
    [InlineData("a.MKV", MediaKind.Video)]
    [InlineData("a.ts", MediaKind.Video)]
    [InlineData("a.m4v", MediaKind.Video)]
    [InlineData("a.gif", MediaKind.Animation)]
    [InlineData("a.mp3", MediaKind.Audio)]
    [InlineData("a.opus", MediaKind.Audio)]
    [InlineData("a.wma", MediaKind.Audio)]
    [InlineData("a.jpeg", MediaKind.Image)]
    [InlineData("a.HEIC", MediaKind.Image)]
    [InlineData("a.webp", MediaKind.Image)]
    [InlineData("a.txt", MediaKind.Unsupported)]
    [InlineData("sans_extension", MediaKind.Unsupported)]
    public void La_categorie_vient_de_l_extension(string name, MediaKind expected)
    {
        Assert.Equal(expected, MediaFormats.GetKind(name));
    }

    [Theory]
    [InlineData("clip.tmp")]
    [InlineData("clip.mp4.part")]
    [InlineData("clip.mp4.crdownload")]
    [InlineData("clip_cut.tmp.mp4")]
    [InlineData("clip_cut.2.tmp.mp4")]
    [InlineData("CLIP_CUT.TMP.MP4")]
    public void Les_fichiers_temporaires_sont_ignores(string name)
    {
        Assert.True(MediaFormats.IsTemporaryOrPartial(name));
        Assert.False(MediaFormats.IsPlayable(name));
    }

    [Theory]
    [InlineData("clip.mp4")]
    [InlineData("tmp.mp4")]
    [InlineData("clip_tmp.mp4")]
    public void Les_noms_ordinaires_ne_sont_pas_temporaires(string name)
    {
        Assert.False(MediaFormats.IsTemporaryOrPartial(name));
        Assert.True(MediaFormats.IsPlayable(name));
    }

    [Fact]
    public void Toutes_les_extensions_du_cahier_des_charges_sont_gerees()
    {
        var expected = ".mp4 .mkv .avi .mov .wmv .webm .flv .mpg .mpeg .ts .m4v .gif .mp3 .m4a .aac .flac .wav .ogg .opus .wma .jpg .jpeg .png .webp .bmp .tif .tiff .avif .heic"
            .Split(' ');
        Assert.Equal(expected.Order(), MediaFormats.AllExtensions.Order());
    }

    [Fact]
    public void Seules_les_videos_sont_decoupables()
    {
        Assert.True(MediaFormats.IsCuttable("a.mp4"));
        Assert.False(MediaFormats.IsCuttable("a.gif"));
        Assert.False(MediaFormats.IsCuttable("a.mp3"));
        Assert.False(MediaFormats.IsCuttable("a.jpg"));
    }
}
