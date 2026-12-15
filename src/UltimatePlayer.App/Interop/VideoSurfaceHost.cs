using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace UltimatePlayer.App.Interop;

/// <summary>
/// Fenêtre native enfant (fond noir) dans laquelle LibVLC dessine la vidéo.
/// WPF ne peut rien dessiner par-dessus une fenêtre native (« airspace ») : les contrôles sont donc
/// affichés dans une fenêtre transparente séparée, alignée sur celle-ci (voir PlayerOverlay).
/// </summary>
public sealed class VideoSurfaceHost : HwndHost
{
    private const string ClassName = "UltimatePlayerVideoSurface";
    private static readonly Win32.WndProc Procedure = WindowProcedure;
    private static bool _classRegistered;

    /// <summary>Handle de la fenêtre native, disponible après <see cref="HandleReady"/>.</summary>
    public IntPtr VideoHandle { get; private set; }

    /// <summary>La fenêtre native existe : la sortie vidéo peut y être attachée.</summary>
    public event EventHandler? HandleReady;

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        EnsureClass();
        var handle = Win32.CreateWindowEx(
            0, ClassName, "Vidéo", Win32.WS_CHILD | Win32.WS_VISIBLE | Win32.WS_CLIPCHILDREN | Win32.WS_CLIPSIBLINGS,
            0, 0, 0, 0, hwndParent.Handle, IntPtr.Zero, Win32.GetModuleHandle(null), IntPtr.Zero);
        if (handle == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Création de la surface vidéo impossible (erreur {Marshal.GetLastWin32Error()}).");
        }

        VideoHandle = handle;
        Dispatcher.BeginInvoke(() => HandleReady?.Invoke(this, EventArgs.Empty));
        return new HandleRef(this, handle);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        VideoHandle = IntPtr.Zero;
        Win32.DestroyWindow(hwnd.Handle);
    }

    private static void EnsureClass()
    {
        if (_classRegistered)
        {
            return;
        }

        var wndClass = new Win32.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<Win32.WNDCLASSEX>(),
            style = Win32.CS_HREDRAW | Win32.CS_VREDRAW,
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Procedure),
            hInstance = Win32.GetModuleHandle(null),
            hCursor = Win32.LoadCursor(IntPtr.Zero, Win32.IDC_ARROW),
            hbrBackground = Win32.GetStockObject(Win32.BLACK_BRUSH),
            lpszClassName = Marshal.StringToHGlobalUni(ClassName), // Conservé pendant toute la vie du processus.
        };

        if (Win32.RegisterClassEx(ref wndClass) == 0)
        {
            var error = Marshal.GetLastWin32Error();
            const int ERROR_CLASS_ALREADY_EXISTS = 1410;
            if (error != ERROR_CLASS_ALREADY_EXISTS)
            {
                throw new InvalidOperationException($"Enregistrement de la classe de fenêtre vidéo impossible (erreur {error}).");
            }
        }

        _classRegistered = true;
    }

    private static IntPtr WindowProcedure(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam) =>
        Win32.DefWindowProc(hwnd, msg, wParam, lParam);
}
