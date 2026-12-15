using System.Runtime.InteropServices;

namespace UltimatePlayer.Windows;

/// <summary>
/// Décodeurs d'images installés dans Windows (WIC), y compris ceux des extensions du Microsoft Store (HEIF, AV1) :
/// sert à n'associer HEIC et AVIF que si l'ordinateur sait réellement les ouvrir.
/// </summary>
public static class ImageCodecs
{
    private const uint WICDecoder = 0x1;
    private const uint WICComponentEnumerateDefault = 0x0;
    private static readonly Guid ClsidWicImagingFactory = new("cacaf262-9370-4615-a13b-9f5539da4c0a");

    /// <summary>Extensions (en minuscules, avec le point) qu'au moins un décodeur WIC déclare savoir lire.</summary>
    public static IReadOnlySet<string> DecoderExtensions()
    {
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        object? factoryObject = null;
        IEnumUnknown? enumerator = null;
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidWicImagingFactory, throwOnError: false);
            factoryObject = type is null ? null : Activator.CreateInstance(type);
            if (factoryObject is not IWICImagingFactory factory
                || factory.CreateComponentEnumerator(WICDecoder, WICComponentEnumerateDefault, out enumerator) != 0
                || enumerator is null)
            {
                return extensions;
            }

            while (enumerator.Next(1, out var item, out var fetched) == 0 && fetched == 1)
            {
                try
                {
                    if (item is IWICBitmapCodecInfo info)
                    {
                        foreach (var extension in ReadExtensions(info))
                        {
                            extensions.Add(extension);
                        }
                    }
                }
                finally
                {
                    if (item is not null && Marshal.IsComObject(item))
                    {
                        Marshal.ReleaseComObject(item);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidComObjectException or TypeLoadException)
        {
            // Sans WIC exploitable, seules les extensions sûres sont associées.
        }
        finally
        {
            if (enumerator is not null && Marshal.IsComObject(enumerator))
            {
                Marshal.ReleaseComObject(enumerator);
            }

            if (factoryObject is not null && Marshal.IsComObject(factoryObject))
            {
                Marshal.ReleaseComObject(factoryObject);
            }
        }

        return extensions;
    }

    private static IEnumerable<string> ReadExtensions(IWICBitmapCodecInfo info)
    {
        if (info.GetFileExtensions(0, null, out var length) != 0 || length == 0)
        {
            return [];
        }

        var buffer = new ushort[length]; // UTF-16, sans ambiguïté de marshalling
        if (info.GetFileExtensions(length, buffer, out var actual) != 0)
        {
            return [];
        }

        var count = (int)Math.Max(0, Math.Min(actual, length) - 1);
        var text = new string([.. buffer.Take(count).Select(c => (char)c)]);
        return text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(e => e.StartsWith('.') ? e.ToLowerInvariant() : "." + e.ToLowerInvariant());
    }

    // Interfaces COM de WIC (wincodec.h) : les méthodes inutilisées ne servent qu'à respecter l'ordre de la table virtuelle.
#pragma warning disable CA1707, IDE1006, SA1300
    [ComImport]
    [Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWICImagingFactory
    {
        void CreateDecoderFromFilename();
        void CreateDecoderFromStream();
        void CreateDecoderFromFileHandle();
        void CreateComponentInfo();
        void CreateDecoder();
        void CreateEncoder();
        void CreatePalette();
        void CreateFormatConverter();
        void CreateBitmapScaler();
        void CreateBitmapClipper();
        void CreateBitmapFlipRotator();
        void CreateStream();
        void CreateColorContext();
        void CreateColorTransformer();
        void CreateBitmap();
        void CreateBitmapFromSource();
        void CreateBitmapFromSourceRect();
        void CreateBitmapFromMemory();
        void CreateBitmapFromHBITMAP();
        void CreateBitmapFromHICON();

        [PreserveSig]
        int CreateComponentEnumerator(uint componentTypes, uint options, out IEnumUnknown? enumerator);
    }

    [ComImport]
    [Guid("00000100-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumUnknown
    {
        [PreserveSig]
        int Next(uint count, [MarshalAs(UnmanagedType.IUnknown)] out object? item, out uint fetched);

        void Skip();
        void Reset();
        void Clone();
    }

    [ComImport]
    [Guid("E87A44C4-B76E-4c47-8B09-298EB12A2714")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWICBitmapCodecInfo
    {
        // IWICComponentInfo
        void GetComponentType();
        void GetCLSID();
        void GetSigningStatus();
        void GetAuthor();
        void GetVendorGUID();
        void GetVersion();
        void GetSpecVersion();
        void GetFriendlyName();

        // IWICBitmapCodecInfo
        void GetContainerFormat();
        void GetPixelFormats();
        void GetColorManagementVersion();
        void GetDeviceManufacturer();
        void GetDeviceModels();
        void GetMimeTypes();

        [PreserveSig]
        int GetFileExtensions(uint bufferLength, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] ushort[]? buffer, out uint actualLength);
    }
#pragma warning restore CA1707, IDE1006, SA1300
}
