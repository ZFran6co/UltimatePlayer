using System.Runtime.InteropServices;
using System.Text;

namespace UltimatePlayer.Media.Mpv;

/// <summary>
/// API C de libmpv (client.h), limitée à ce qu'utilise Ultimate Player. La bibliothèque, libmpv-2.dll, est livrée à côté
/// de l'application (compilation LGPL, voir LICENCES-TIERCES.txt). Toutes les fonctions de l'API client sont sûres
/// d'un thread à l'autre.
/// </summary>
internal static class MpvNative
{
    internal const string Library = "libmpv-2.dll";

    internal const int FormatNone = 0;
    internal const int FormatString = 1;
    internal const int FormatFlag = 3;
    internal const int FormatInt64 = 4;
    internal const int FormatDouble = 5;

    internal const int EventShutdown = 1;
    internal const int EventLogMessage = 2;
    internal const int EventStartFile = 6;
    internal const int EventEndFile = 7;
    internal const int EventFileLoaded = 8;
    internal const int EventVideoReconfig = 17;
    internal const int EventAudioReconfig = 18;
    internal const int EventSeek = 20;
    internal const int EventPlaybackRestart = 21;
    internal const int EventPropertyChange = 22;

    internal const int EndFileEof = 0;
    internal const int EndFileStop = 2;
    internal const int EndFileQuit = 3;
    internal const int EndFileError = 4;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Event
    {
        public int EventId;
        public int Error;
        public ulong ReplyUserdata;
        public IntPtr Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventProperty
    {
        public IntPtr Name;
        public int Format;
        public IntPtr Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventStartFileData
    {
        public long PlaylistEntryId;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventEndFileData
    {
        public int Reason;
        public int Error;
        public long PlaylistEntryId;
        public long PlaylistInsertId;
        public int PlaylistInsertNumEntries;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventLogMessageData
    {
        public IntPtr Prefix;
        public IntPtr Level;
        public IntPtr Text;
        public int LogLevel;
    }

#pragma warning disable SYSLIB1054 // DllImport : signatures simples, aucune génération de code nécessaire.
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern ulong mpv_client_api_version();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr mpv_create();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_initialize(IntPtr ctx);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void mpv_terminate_destroy(IntPtr ctx);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_set_option_string(IntPtr ctx, byte[] name, byte[] data);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_set_property_string(IntPtr ctx, byte[] name, byte[] data);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_set_property(IntPtr ctx, byte[] name, int format, ref double data);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_set_property(IntPtr ctx, byte[] name, int format, ref int data);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_get_property(IntPtr ctx, byte[] name, int format, out double data);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_get_property(IntPtr ctx, byte[] name, int format, out long data);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr mpv_get_property_string(IntPtr ctx, byte[] name);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void mpv_free(IntPtr data);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_command(IntPtr ctx, IntPtr[] args);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_observe_property(IntPtr ctx, ulong replyUserdata, byte[] name, int format);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int mpv_request_log_messages(IntPtr ctx, byte[] minLevel);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr mpv_wait_event(IntPtr ctx, double timeout);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void mpv_wakeup(IntPtr ctx);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr mpv_error_string(int error);
#pragma warning restore SYSLIB1054

    /// <summary>Chaîne UTF-8 terminée par un zéro, forme attendue par libmpv.</summary>
    internal static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + '\0');

    internal static string? FromUtf8(IntPtr text) => text == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(text);

    internal static string ErrorText(int error) => FromUtf8(mpv_error_string(error)) ?? error.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Exécute une commande (liste d'arguments) ; renvoie le code d'erreur de libmpv (0 : succès).</summary>
    internal static int Command(IntPtr ctx, params string[] args)
    {
        var pointers = new IntPtr[args.Length + 1];
        try
        {
            for (var i = 0; i < args.Length; i++)
            {
                pointers[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
            }

            return mpv_command(ctx, pointers);
        }
        finally
        {
            foreach (var pointer in pointers)
            {
                if (pointer != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(pointer);
                }
            }
        }
    }

    internal static string? GetString(IntPtr ctx, string name)
    {
        var value = mpv_get_property_string(ctx, Utf8(name));
        try
        {
            return FromUtf8(value);
        }
        finally
        {
            if (value != IntPtr.Zero)
            {
                mpv_free(value);
            }
        }
    }

    internal static double? GetDouble(IntPtr ctx, string name) =>
        mpv_get_property(ctx, Utf8(name), FormatDouble, out double value) >= 0 ? value : null;

    internal static long? GetInt64(IntPtr ctx, string name) =>
        mpv_get_property(ctx, Utf8(name), FormatInt64, out long value) >= 0 ? value : null;

    internal static int SetDouble(IntPtr ctx, string name, double value) =>
        mpv_set_property(ctx, Utf8(name), FormatDouble, ref value);

    internal static int SetFlag(IntPtr ctx, string name, bool value)
    {
        var flag = value ? 1 : 0;
        return mpv_set_property(ctx, Utf8(name), FormatFlag, ref flag);
    }

    internal static int SetString(IntPtr ctx, string name, string value) =>
        mpv_set_property_string(ctx, Utf8(name), Utf8(value));
}
