namespace UltimatePlayer.Core.Media;

/// <summary>
/// Lecture minimale de la structure d'un GIF pour savoir s'il est animé (plus d'une image).
/// Un GIF à une seule image s'affiche comme une photo ; sinon il est lu en boucle par le moteur vidéo.
/// </summary>
public static class GifInspector
{
    /// <summary>Compte les images du GIF, en s'arrêtant à <paramref name="stopAfter"/>. Renvoie 0 si le fichier n'est pas un GIF valide.</summary>
    public static int CountFrames(Stream stream, int stopAfter = 2)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var frames = 0;
        try
        {
            CountFramesCore(stream, stopAfter, ref frames);
        }
        catch (EndOfStreamException)
        {
            // Fichier tronqué : on garde ce qui a été compté.
        }

        return frames;
    }

    /// <summary>Vrai si le fichier GIF contient au moins deux images.</summary>
    public static bool IsAnimated(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
        return CountFrames(stream) >= 2;
    }

    private static void CountFramesCore(Stream stream, int stopAfter, ref int frames)
    {
        Span<byte> header = stackalloc byte[13];
        stream.ReadExactly(header);
        if (header[0] != 'G' || header[1] != 'I' || header[2] != 'F')
        {
            return;
        }

        var packed = header[10];
        if ((packed & 0x80) != 0)
        {
            SkipBytes(stream, 3 * (1 << ((packed & 0x07) + 1)));
        }

        Span<byte> descriptor = stackalloc byte[9];
        while (true)
        {
            var blockType = stream.ReadByte();
            switch (blockType)
            {
                case 0x2C: // Descripteur d'image
                    frames++;
                    if (frames >= stopAfter)
                    {
                        return;
                    }

                    stream.ReadExactly(descriptor);
                    var localPacked = descriptor[8];
                    if ((localPacked & 0x80) != 0)
                    {
                        SkipBytes(stream, 3 * (1 << ((localPacked & 0x07) + 1)));
                    }

                    ReadByteOrThrow(stream); // Taille minimale du code LZW
                    SkipSubBlocks(stream);
                    break;

                case 0x21: // Extension
                    ReadByteOrThrow(stream); // Étiquette
                    SkipSubBlocks(stream);
                    break;

                default:
                    // 0x3B (fin du fichier), fin du flux ou octet inattendu (fichier abîmé) :
                    // on s'arrête sur ce qui a été compté.
                    return;
            }
        }
    }

    private static void SkipSubBlocks(Stream stream)
    {
        while (true)
        {
            var size = ReadByteOrThrow(stream);
            if (size == 0)
            {
                return;
            }

            SkipBytes(stream, size);
        }
    }

    private static int ReadByteOrThrow(Stream stream)
    {
        var value = stream.ReadByte();
        return value < 0 ? throw new EndOfStreamException() : value;
    }

    private static void SkipBytes(Stream stream, int count)
    {
        if (stream.CanSeek)
        {
            if (stream.Position + count > stream.Length)
            {
                throw new EndOfStreamException();
            }

            stream.Seek(count, SeekOrigin.Current);
            return;
        }

        Span<byte> buffer = stackalloc byte[256];
        while (count > 0)
        {
            var chunk = Math.Min(count, buffer.Length);
            stream.ReadExactly(buffer[..chunk]);
            count -= chunk;
        }
    }
}
