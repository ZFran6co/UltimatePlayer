namespace UltimatePlayer.Core.Input;

/// <summary>Actions du lecteur déclenchées par le clavier.</summary>
public enum PlayerCommand
{
    None,
    TogglePlayPause,
    NextFile,
    PreviousFile,
    SeekForward,
    SeekBackward,
    VolumeUp,
    VolumeDown,
    ToggleFullscreen,

    /// <summary>Quitte le plein écran ; à défaut, ferme le menu ou le mode Cut.</summary>
    Escape,
    ToggleMute,
    SpeedNormal,
    SpeedOneAndHalf,
    Speed2,
    Speed3,
    ToggleLoopClip,
    RotateClockwise,
    ZoomIn,
    ZoomOut,
    CutSetStart,
    CutSetEnd,

    /// <summary>Vidéo : retour du zoom à 100 %. Photo : ajustement à la fenêtre.</summary>
    ResetZoom,

    /// <summary>Alt+→ : pause et image suivante.</summary>
    FrameForward,

    /// <summary>Alt+← : pause et image précédente.</summary>
    FrameBackward,
}

/// <summary>Touches utiles au lecteur, indépendantes de WPF (la vue convertit ses touches).</summary>
public enum ShortcutKey
{
    Other,
    Space,
    Left,
    Right,
    Up,
    Down,
    F,
    Escape,
    M,
    Digit0,
    Digit1,
    Digit2,
    Digit3,
    R,
    I,
    O,
    Z,

    /// <summary>« + » du pavé numérique (le « + » du clavier principal arrive par la saisie de texte).</summary>
    NumPadPlus,

    /// <summary>« − » du pavé numérique.</summary>
    NumPadMinus,
}

/// <summary>Contexte du lecteur au moment de l'appui.</summary>
public enum ShortcutContext
{
    /// <summary>Vidéo, audio ou GIF animé.</summary>
    Media,

    Photo,
}
