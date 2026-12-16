using UltimatePlayer.Core.Input;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.App.ViewModels;

/// <summary>Raccourcis clavier (la vue convertit les touches WPF et ignore la saisie dans les champs texte).</summary>
public sealed partial class PlayerViewModel
{
    private const int VolumeStep = 5;

    private ShortcutContext Context => IsPhotoMode ? ShortcutContext.Photo : ShortcutContext.Media;

    /// <summary>Traite une touche ; renvoie vrai si elle correspond à un raccourci.</summary>
    public bool HandleKey(ShortcutKey key, bool shift, bool control, bool alt)
    {
        var command = ShortcutResolver.Resolve(key, shift, control, alt, Context, Cut.IsOpen);
        return Execute(command);
    }

    /// <summary>Traite un caractère saisi (« + » et « − » du clavier principal pour le zoom des photos).</summary>
    public bool HandleText(string text) => Execute(ShortcutResolver.ResolveText(text, Context));

    private bool Execute(PlayerCommand command)
    {
        switch (command)
        {
            case PlayerCommand.None:
                return false;
            case PlayerCommand.TogglePlayPause:
                TogglePlayPause();
                break;
            case PlayerCommand.NextFile:
                Navigate(+1, "flèche droite");
                break;
            case PlayerCommand.PreviousFile:
                Navigate(-1, "flèche gauche");
                break;
            case PlayerCommand.SeekForward:
                SeekForward();
                break;
            case PlayerCommand.SeekBackward:
                SeekBackward();
                break;
            case PlayerCommand.FrameForward:
                StepFrame(forward: true);
                break;
            case PlayerCommand.FrameBackward:
                StepFrame(forward: false);
                break;
            case PlayerCommand.VolumeUp:
                ChangeVolume(+VolumeStep);
                break;
            case PlayerCommand.VolumeDown:
                ChangeVolume(-VolumeStep);
                break;
            case PlayerCommand.ToggleFullscreen:
                ToggleFullscreen();
                break;
            case PlayerCommand.Escape:
                HandleEscape();
                break;
            case PlayerCommand.ToggleMute:
                ToggleMute();
                break;
            case PlayerCommand.SpeedNormal:
            case PlayerCommand.SpeedOneAndHalf:
            case PlayerCommand.Speed2:
            case PlayerCommand.Speed3:
                SetSpeed(command switch
                {
                    PlayerCommand.SpeedOneAndHalf => 1.5,
                    PlayerCommand.Speed2 => 2.0,
                    PlayerCommand.Speed3 => 3.0,
                    _ => PlaybackSpeeds.Normal,
                });
                break;
            case PlayerCommand.ToggleLoopClip:
                ToggleLoopClip();
                break;
            case PlayerCommand.RotateClockwise:
                RotateClockwise();
                break;
            case PlayerCommand.ZoomIn:
                ZoomIn();
                break;
            case PlayerCommand.ZoomOut:
                ZoomOut();
                break;
            case PlayerCommand.ResetZoom:
                if (IsPhotoMode)
                {
                    ZoomFit();
                }
                else if (!ResetVideoZoom() && IsVideoMode)
                {
                    ShowZoomIndicator(1.0);
                }

                break;
            case PlayerCommand.CutSetStart:
                Cut.SetStartToCurrent();
                break;
            case PlayerCommand.CutSetEnd:
                Cut.SetEndToCurrent();
                break;
            default:
                return false;
        }

        if (command is not PlayerCommand.Escape)
        {
            UserActivity();
        }

        return true;
    }

    /// <summary>
    /// Échap : quitte le plein écran ; à défaut, ferme le menu, le panneau des réglages ou le mode Cut ;
    /// à défaut, ramène le zoom de la vidéo à 100 %.
    /// </summary>
    private void HandleEscape()
    {
        _hold.Cancel();
        if (IsFullscreen)
        {
            ToggleFullscreen();
        }
        else if (IsQuickMenuOpen || IsSpeedMenuOpen)
        {
            CloseMenus();
        }
        else if (IsSettingsOpen)
        {
            IsSettingsOpen = false;
        }
        else if (Cut.IsOpen)
        {
            Cut.Close();
        }
        else
        {
            ResetVideoZoom();
        }
    }
}
