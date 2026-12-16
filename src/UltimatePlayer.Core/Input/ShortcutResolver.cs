namespace UltimatePlayer.Core.Input;

/// <summary>
/// Table des raccourcis clavier du cahier des charges. Aucune touche ne supprime de fichier.
/// Les raccourcis ne s'appliquent pas pendant la saisie de texte (la vue ne les transmet pas).
/// </summary>
public static class ShortcutResolver
{
    /// <summary>Commande associée à une touche.</summary>
    public static PlayerCommand Resolve(ShortcutKey key, bool shift, bool control, bool alt, ShortcutContext context, bool cutMode)
    {
        var photo = context == ShortcutContext.Photo;
        if (alt && !control && !shift && !photo && key is ShortcutKey.Left or ShortcutKey.Right)
        {
            // Image par image (vidéo) : Alt+→ / Alt+←.
            return key == ShortcutKey.Right ? PlayerCommand.FrameForward : PlayerCommand.FrameBackward;
        }

        if (control || alt)
        {
            // Ctrl et les autres Alt+touche sont laissés au système (Alt+F4, Alt+Entrée…).
            return PlayerCommand.None;
        }

        return key switch
        {
            ShortcutKey.Space => photo ? PlayerCommand.None : PlayerCommand.TogglePlayPause,
            ShortcutKey.Right => shift ? (photo ? PlayerCommand.None : PlayerCommand.SeekForward) : PlayerCommand.NextFile,
            ShortcutKey.Left => shift ? (photo ? PlayerCommand.None : PlayerCommand.SeekBackward) : PlayerCommand.PreviousFile,
            ShortcutKey.Up => photo ? PlayerCommand.None : PlayerCommand.VolumeUp,
            ShortcutKey.Down => photo ? PlayerCommand.None : PlayerCommand.VolumeDown,
            ShortcutKey.F => PlayerCommand.ToggleFullscreen,
            ShortcutKey.Escape => PlayerCommand.Escape,
            ShortcutKey.M => photo ? PlayerCommand.None : PlayerCommand.ToggleMute,

            // Les chiffres valent avec ou sans Maj (clavier AZERTY).
            ShortcutKey.Digit0 => photo ? PlayerCommand.None : PlayerCommand.SpeedNormal,
            ShortcutKey.Digit1 => photo ? PlayerCommand.None : PlayerCommand.SpeedOneAndHalf,
            ShortcutKey.Digit2 => photo ? PlayerCommand.None : PlayerCommand.Speed2,
            ShortcutKey.Digit3 => photo ? PlayerCommand.None : PlayerCommand.Speed3,

            ShortcutKey.R => photo ? PlayerCommand.RotateClockwise : PlayerCommand.ToggleLoopClip,
            ShortcutKey.I => cutMode && !photo ? PlayerCommand.CutSetStart : PlayerCommand.None,
            ShortcutKey.O => cutMode && !photo ? PlayerCommand.CutSetEnd : PlayerCommand.None,
            ShortcutKey.Z => PlayerCommand.ResetZoom,
            ShortcutKey.NumPadPlus => photo ? PlayerCommand.ZoomIn : PlayerCommand.None,
            ShortcutKey.NumPadMinus => photo ? PlayerCommand.ZoomOut : PlayerCommand.None,
            _ => PlayerCommand.None,
        };
    }

    /// <summary>« + » et « − » tapés au clavier principal (quelle que soit sa disposition).</summary>
    public static PlayerCommand ResolveText(string text, ShortcutContext context)
    {
        if (context != ShortcutContext.Photo)
        {
            return PlayerCommand.None;
        }

        return text switch
        {
            "+" => PlayerCommand.ZoomIn,
            "-" or "−" => PlayerCommand.ZoomOut,
            _ => PlayerCommand.None,
        };
    }
}
