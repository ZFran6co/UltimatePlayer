using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace UltimatePlayer.Media.Images;

/// <summary>
/// Décodage des photos : WIC (le décodeur d'images de Windows) pour JPG, PNG, BMP, GIF, TIFF, et pour
/// WebP, AVIF et HEIC quand les extensions d'images de Windows sont installées ; repli SkiaSharp pour
/// le WebP. L'orientation EXIF est respectée. Les très grandes images peuvent être décodées à la taille
/// d'affichage. Le fichier n'est ouvert qu'en lecture.
/// </summary>
public static class ImageLoader
{
    private const string OrientationQueryJpeg = "/app1/ifd/{ushort=274}";
    private const string OrientationQueryTiff = "/ifd/{ushort=274}";

    /// <summary>Décode l'image. <paramref name="maxPixels"/> limite la taille décodée (côté le plus long) ; <c>null</c> = pleine résolution.</summary>
    public static LoadedImage Load(string path, int? maxPixels = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var extension = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            return LoadWithWic(path, maxPixels, cancellationToken);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or COMException or ArgumentException or InvalidOperationException)
        {
            if (extension == ".webp")
            {
                return LoadWithSkia(path, maxPixels, cancellationToken);
            }

            if (extension is ".avif" or ".heic")
            {
                throw new UnsupportedImageException("Format non pris en charge sur cet ordinateur (installez les extensions d'images de Windows).", ex);
            }

            throw new UnsupportedImageException("Image illisible ou format non pris en charge.", ex);
        }
    }

    private static LoadedImage LoadWithWic(string path, int? maxPixels, CancellationToken cancellationToken)
    {
        // Lecture de l'en-tête : dimensions et orientation, sans décoder les pixels.
        int width;
        int height;
        int orientation;
        using (var probeStream = OpenRead(path))
        {
            var decoder = BitmapDecoder.Create(probeStream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            width = frame.PixelWidth;
            height = frame.PixelHeight;
            orientation = ReadOrientation(frame.Metadata as BitmapMetadata);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var swapsAxes = orientation is >= 5 and <= 8;
        var naturalWidth = swapsAxes ? height : width;
        var naturalHeight = swapsAxes ? width : height;

        var reduce = maxPixels is { } max && Math.Max(width, height) > max;
        var image = new BitmapImage();
        using (var stream = OpenRead(path))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.StreamSource = stream;
            if (reduce)
            {
                // Décodage réduit (très rapide pour les JPEG) ; l'autre côté suit le rapport d'aspect.
                if (width >= height)
                {
                    image.DecodePixelWidth = maxPixels!.Value;
                }
                else
                {
                    image.DecodePixelHeight = maxPixels!.Value;
                }
            }

            image.EndInit();
        }

        BitmapSource result = ApplyOrientation(image, orientation);
        result.Freeze();
        return new LoadedImage(result, naturalWidth, naturalHeight, reduce, "WIC");
    }

    private static LoadedImage LoadWithSkia(string path, int? maxPixels, CancellationToken cancellationToken)
    {
        using var stream = OpenRead(path);
        using var codec = SKCodec.Create(stream) ?? throw new UnsupportedImageException("Image WebP illisible.");
        var size = codec.Info.Size;
        var target = new SKSizeI(size.Width, size.Height);
        var reduce = maxPixels is { } max && Math.Max(size.Width, size.Height) > max;
        if (reduce)
        {
            var ratio = (float)maxPixels!.Value / Math.Max(size.Width, size.Height);
            target = codec.GetScaledDimensions(ratio);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var info = new SKImageInfo(target.Width, target.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            // Le décodeur ne sait pas réduire à cette taille : décodage complet puis mise à l'échelle.
            using var full = SKBitmap.Decode(path) ?? throw new UnsupportedImageException("Image WebP illisible.");
            using var scaled = full.Resize(info, SKSamplingOptions.Default) ?? throw new UnsupportedImageException("Image WebP illisible.");
            return ToLoadedImage(scaled, size, reduce);
        }

        return ToLoadedImage(bitmap, size, reduce);
    }

    private static LoadedImage ToLoadedImage(SKBitmap bitmap, SKSizeI natural, bool reduced)
    {
        var source = BitmapSource.Create(
            bitmap.Width,
            bitmap.Height,
            96,
            96,
            PixelFormats.Pbgra32,
            null,
            bitmap.GetPixels(),
            bitmap.RowBytes * bitmap.Height,
            bitmap.RowBytes);
        source.Freeze();
        return new LoadedImage(source, natural.Width, natural.Height, reduced, "SkiaSharp");
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);

    private static int ReadOrientation(BitmapMetadata? metadata)
    {
        if (metadata is null)
        {
            return 1;
        }

        foreach (var query in new[] { OrientationQueryJpeg, OrientationQueryTiff })
        {
            try
            {
                if (metadata.ContainsQuery(query) && metadata.GetQuery(query) is ushort value && value is >= 1 and <= 8)
                {
                    return value;
                }
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException or COMException)
            {
                // Métadonnées absentes ou illisibles : orientation normale.
            }
        }

        return 1;
    }

    /// <summary>Applique l'orientation EXIF (1 à 8) : rotations et miroirs.</summary>
    private static BitmapSource ApplyOrientation(BitmapSource source, int orientation)
    {
        Transform? transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup { Children = { new ScaleTransform(-1, 1), new RotateTransform(270) } },
            6 => new RotateTransform(90),
            7 => new TransformGroup { Children = { new ScaleTransform(-1, 1), new RotateTransform(90) } },
            8 => new RotateTransform(270),
            _ => null,
        };

        if (transform is null)
        {
            return source;
        }

        var transformed = new TransformedBitmap(source, transform);
        // Matérialise les pixels pour ne pas refaire la transformation à chaque rendu.
        var cached = new CachedBitmap(transformed, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        return cached;
    }
}
