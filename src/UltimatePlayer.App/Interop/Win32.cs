using System.Runtime.InteropServices;

namespace UltimatePlayer.App.Interop;

/// <summary>Fonctions Win32 utilisées par la surface vidéo et la fenêtre de contrôles.</summary>
internal static partial class Win32
{
    internal const int WS_CHILD = 0x40000000;
    internal const int WS_VISIBLE = 0x10000000;
    internal const int WS_CLIPCHILDREN = 0x02000000;
    internal const int WS_CLIPSIBLINGS = 0x04000000;
    internal const int WM_MOUSEACTIVATE = 0x0021;
    internal const int WM_ERASEBKGND = 0x0014;
    internal const int MA_ACTIVATE = 1;
    internal const int MA_NOACTIVATE = 3;
    internal const int BLACK_BRUSH = 4;
    internal const int CS_HREDRAW = 0x0002;
    internal const int CS_VREDRAW = 0x0001;
    internal const int IDC_ARROW = 32512;
    internal const uint SWP_NOZORDER = 0x0004;
    internal const uint SWP_NOACTIVATE = 0x0010;
    internal const uint SWP_NOOWNERZORDER = 0x0200;
    internal const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    internal const int WM_SYSCOMMAND = 0x0112;
    internal const int SC_KEYMENU = 0xF100;

    internal delegate IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    internal struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public IntPtr lpszMenuName;
        public IntPtr lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true)]
    internal static partial ushort RegisterClassEx(ref WNDCLASSEX wndClass);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial IntPtr CreateWindowEx(
        int exStyle, string className, string windowName, int style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyWindow(IntPtr hwnd);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    internal static partial IntPtr DefWindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport("gdi32.dll")]
    internal static partial IntPtr GetStockObject(int obj);

    [LibraryImport("user32.dll", EntryPoint = "LoadCursorW")]
    internal static partial IntPtr LoadCursor(IntPtr instance, IntPtr cursorName);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial IntPtr GetModuleHandle(string? moduleName);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetCursorPos(out POINT point);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    /// <summary>Haut de l'écran qui contient la fenêtre, en pixels physiques (null si inconnu).</summary>
    internal static int? MonitorTop(IntPtr hwnd) => MonitorInfo(hwnd)?.rcMonitor.Top;

    /// <summary>Zone de travail (écran moins la barre des tâches) de l'écran qui contient la fenêtre, en pixels physiques.</summary>
    internal static RECT? WorkArea(IntPtr hwnd) => MonitorInfo(hwnd)?.rcWork;

    private static MONITORINFO? MonitorInfo(IntPtr hwnd)
    {
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) ? info : null;
    }

    /// <summary>
    /// Menu système ouvert au clavier (Alt seul ou F10, lParam nul) : refusé. Sans cela, relâcher Alt après Alt+flèche
    /// (image par image) ferait entrer la fenêtre dans le menu système, qui capterait les touches suivantes.
    /// Alt+Espace (lParam = espace) ouvre toujours le menu système.
    /// </summary>
    internal static bool IsKeyboardMenuRequest(int msg, IntPtr wParam, IntPtr lParam) =>
        msg == WM_SYSCOMMAND && ((int)wParam.ToInt64() & 0xFFF0) == SC_KEYMENU && lParam == IntPtr.Zero;
}
