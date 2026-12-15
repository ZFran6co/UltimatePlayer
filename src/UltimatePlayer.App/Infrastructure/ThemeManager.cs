using System.Windows;
using System.Windows.Interop;
using UltimatePlayer.Core.Settings;
using UltimatePlayer.Windows;

namespace UltimatePlayer.App.Infrastructure;

/// <summary>Bascule entre les thèmes sombre et clair (dictionnaire de couleurs remplacé à chaud).</summary>
public static class ThemeManager
{
    private static ResourceDictionary? _current;

    public static AppTheme Theme { get; private set; } = AppTheme.Dark;

    public static void Apply(AppTheme theme)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var dictionary = new ResourceDictionary
        {
            Source = new Uri(theme == AppTheme.Light ? "/UltimatePlayer;component/Themes/Light.xaml" : "/UltimatePlayer;component/Themes/Dark.xaml", UriKind.Relative),
        };

        var merged = app.Resources.MergedDictionaries;
        if (_current is not null)
        {
            merged.Remove(_current);
        }

        merged.Insert(0, dictionary);
        _current = dictionary;
        Theme = theme;
        foreach (Window window in app.Windows)
        {
            ApplyTitleBar(window);
        }
    }

    /// <summary>Barre de titre sombre ou claire selon le thème (Windows 10 20H1 et suivants).</summary>
    public static void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            WindowHelpers.ApplyDarkTitleBar(handle, Theme == AppTheme.Dark);
        }
    }
}
