using UltimatePlayer.Core.Media;

namespace UltimatePlayer.Tests.Core;

public class GifInspectorTests
{
    // GIF 1x1 minimal : en-tête, palette globale de 2 couleurs, une image.
    private static byte[] Gif(int frames, bool withExtension = true)
    {
        var bytes = new List<byte>();
        bytes.AddRange("GIF89a"u8.ToArray());
        bytes.AddRange([1, 0, 1, 0, 0x80, 0, 0]); // 1x1, palette globale de 2 entrées
        bytes.AddRange([0, 0, 0, 255, 255, 255]);
        if (withExtension)
        {
            bytes.AddRange([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8.ToArray(), 3, 1, 0, 0, 0]); // boucle infinie
        }

        for (var i = 0; i < frames; i++)
        {
            bytes.AddRange([0x21, 0xF9, 4, 0, 10, 0, 0, 0]); // contrôle graphique
            bytes.AddRange([0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0]); // descripteur d'image
            bytes.AddRange([2, 2, 0x4C, 0x01, 0]); // données LZW
        }

        bytes.Add(0x3B);
        return [.. bytes];
    }

    [Fact]
    public void Un_gif_a_une_image_n_est_pas_anime()
    {
        Assert.Equal(1, GifInspector.CountFrames(new MemoryStream(Gif(1))));
    }

    [Fact]
    public void Un_gif_a_plusieurs_images_est_anime()
    {
        Assert.Equal(2, GifInspector.CountFrames(new MemoryStream(Gif(5))));
        Assert.Equal(5, GifInspector.CountFrames(new MemoryStream(Gif(5)), stopAfter: 10));
    }

    [Fact]
    public void Un_fichier_qui_n_est_pas_un_gif_donne_zero()
    {
        Assert.Equal(0, GifInspector.CountFrames(new MemoryStream("PNG garbage data"u8.ToArray())));
    }

    [Fact]
    public void Un_gif_tronque_ne_plante_pas()
    {
        var gif = Gif(3);
        // En-tête (38 octets) + une image complète (23 octets) + le début de la deuxième.
        Assert.Equal(1, GifInspector.CountFrames(new MemoryStream(gif[..(38 + 23 + 2)])));
        Assert.Equal(2, GifInspector.CountFrames(new MemoryStream(gif[..(38 + 23 + 23)])));
    }
}
