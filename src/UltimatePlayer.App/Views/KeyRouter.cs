using System.Windows.Controls.Primitives;
using System.Windows.Input;
using UltimatePlayer.App.ViewModels;
using UltimatePlayer.Core.Input;

namespace UltimatePlayer.App.Views;

/// <summary>Conversion des touches WPF en raccourcis du lecteur (partagée par la fenêtre principale et celle des contrôles).</summary>
internal static class KeyRouter
{
    /// <summary>Touches dont la répétition (touche maintenue) n'a pas de sens.</summary>
    private static readonly HashSet<ShortcutKey> NoRepeat =
    [
        ShortcutKey.Space, ShortcutKey.F, ShortcutKey.Escape, ShortcutKey.M, ShortcutKey.R, ShortcutKey.I, ShortcutKey.O, ShortcutKey.Z,
        ShortcutKey.Digit0, ShortcutKey.Digit1, ShortcutKey.Digit2, ShortcutKey.Digit3,
    ];

    public static void HandleKeyDown(KeyEventArgs e, PlayerViewModel vm)
    {
        if (e.Handled || IsTyping())
        {
            return; // Raccourcis désactivés pendant la saisie dans un champ texte.
        }

        var key = Map(e.Key == Key.System ? e.SystemKey : e.Key);
        if (key == ShortcutKey.Other)
        {
            return;
        }

        if (e.IsRepeat && NoRepeat.Contains(key))
        {
            e.Handled = true;
            return;
        }

        var modifiers = Keyboard.Modifiers;
        if (vm.HandleKey(key, modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Alt)))
        {
            e.Handled = true;
        }
    }

    public static void HandleTextInput(TextCompositionEventArgs e, PlayerViewModel vm)
    {
        if (e.Handled || IsTyping() || string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        if (vm.HandleText(e.Text))
        {
            e.Handled = true;
        }
    }

    public static bool IsTyping() => Keyboard.FocusedElement is TextBoxBase;

    private static ShortcutKey Map(Key key) => key switch
    {
        Key.Space => ShortcutKey.Space,
        Key.Left => ShortcutKey.Left,
        Key.Right => ShortcutKey.Right,
        Key.Up => ShortcutKey.Up,
        Key.Down => ShortcutKey.Down,
        Key.F => ShortcutKey.F,
        Key.Escape => ShortcutKey.Escape,
        Key.M => ShortcutKey.M,
        Key.D0 or Key.NumPad0 => ShortcutKey.Digit0,
        Key.D1 or Key.NumPad1 => ShortcutKey.Digit1,
        Key.D2 or Key.NumPad2 => ShortcutKey.Digit2,
        Key.D3 or Key.NumPad3 => ShortcutKey.Digit3,
        Key.R => ShortcutKey.R,
        Key.I => ShortcutKey.I,
        Key.Z => ShortcutKey.Z,
        Key.O => ShortcutKey.O,

        // « + » et « − » (pavé numérique compris) arrivent par la saisie de texte, pour éviter un double zoom.
        _ => ShortcutKey.Other,
    };
}
