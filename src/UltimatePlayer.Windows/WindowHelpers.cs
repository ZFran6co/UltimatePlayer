namespace UltimatePlayer.Windows;

/// <summary>Petits services natifs liés aux fenêtres.</summary>
public static class WindowHelpers
{
    /// <summary>Barre de titre sombre (Windows 10 20H1 et suivants, Windows 11).</summary>
    public static void ApplyDarkTitleBar(IntPtr hwnd, bool dark)
    {
        if (hwnd == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            return;
        }

        var value = dark ? 1 : 0;
        var attribute = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985)
            ? NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE
            : NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1;
        _ = NativeMethods.DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
    }

    /// <summary>Restaure la fenêtre si elle est réduite et la passe au premier plan.</summary>
    public static void BringToFront(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (NativeMethods.IsIconic(hwnd))
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        }

        NativeMethods.SetForegroundWindow(hwnd);
    }

    /// <summary>Autorise l'instance déjà ouverte à passer au premier plan (appelé par la seconde instance).</summary>
    public static void AllowAnyProcessToTakeForeground() => NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
}

/// <summary>Empêche la mise en veille de l'écran pendant la lecture d'une vidéo.</summary>
public static class DisplayKeepAlive
{
    private static bool _active;

    public static void Set(bool keepDisplayOn)
    {
        if (_active == keepDisplayOn)
        {
            return;
        }

        _active = keepDisplayOn;
        _ = NativeMethods.SetThreadExecutionState(keepDisplayOn
            ? NativeMethods.ES_CONTINUOUS | NativeMethods.ES_DISPLAY_REQUIRED | NativeMethods.ES_SYSTEM_REQUIRED
            : NativeMethods.ES_CONTINUOUS);
    }
}
