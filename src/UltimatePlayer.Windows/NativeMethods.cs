using System.Runtime.InteropServices;

namespace UltimatePlayer.Windows;

internal static partial class NativeMethods
{
    internal const int SW_RESTORE = 9;
    internal const int ASFW_ANY = -1;
    internal const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    internal const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    internal const uint ES_CONTINUOUS = 0x80000000;
    internal const uint ES_SYSTEM_REQUIRED = 0x00000001;
    internal const uint ES_DISPLAY_REQUIRED = 0x00000002;
    internal const uint SHCNE_ASSOCCHANGED = 0x08000000;
    internal const uint SHCNF_IDLIST = 0x0000;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsIconic(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AllowSetForegroundWindow(int dwProcessId);

    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [LibraryImport("kernel32.dll")]
    internal static partial uint SetThreadExecutionState(uint esFlags);

    [LibraryImport("shell32.dll")]
    internal static partial void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    internal const uint ASSOCF_NOTRUNCATE = 0x20;
    internal const uint ASSOCF_INIT_IGNOREUNKNOWN = 0x400;
    internal const uint ASSOCSTR_EXECUTABLE = 2;
    internal const uint ASSOCSTR_PROGID = 20;

    /// <summary>Lecture seule de l'association effective d'une extension (choix de l'utilisateur compris).</summary>
    [LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)]
    internal static unsafe partial int AssocQueryString(uint flags, uint str, string pszAssoc, string? pszExtra, char* pszOut, ref uint pcchOut);
}
