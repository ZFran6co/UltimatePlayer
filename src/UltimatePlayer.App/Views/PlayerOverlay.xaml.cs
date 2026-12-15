using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using UltimatePlayer.App.Infrastructure;
using UltimatePlayer.App.Interop;
using UltimatePlayer.App.ViewModels;

namespace UltimatePlayer.App.Views;

/// <summary>
/// Fenêtre transparente posée sur la vidéo : contrôles, menus, panneaux, messages, et toute la souris de la zone vidéo.
/// Elle n'est jamais activée par un clic (la fenêtre principale garde le clavier), sauf sur un champ de saisie.
/// </summary>
public partial class PlayerOverlay : Window
{
    private static readonly Duration FadeDuration = new(TimeSpan.FromMilliseconds(200));

    private readonly PlayerViewModel _vm;
    private readonly MainWindow _owner;
    private bool _pressingVideo;
    private bool _panning;
    private Point _lastPanPoint;
    private Point? _lastMouseScreenPoint;
    private bool _allowClose;

    public PlayerOverlay(PlayerViewModel vm, MainWindow owner)
    {
        _vm = vm;
        _owner = owner;
        InitializeComponent();
        DataContext = vm;

        SourceInitialized += OnSourceInitialized;
        InputSurface.MouseLeftButtonDown += OnSurfaceMouseDown;
        InputSurface.MouseLeftButtonUp += OnSurfaceMouseUp;
        InputSurface.LostMouseCapture += OnSurfaceLostCapture;
        InputSurface.MouseWheel += OnSurfaceWheel;
        InputSurface.MouseRightButtonDown += (_, e) => e.Handled = true; // Aucun menu contextuel.
        InputSurface.MouseRightButtonUp += OnSurfaceRightButtonUp;
        PreviewMouseMove += OnAnyMouseMove;
        MouseMove += OnSurfaceMouseMove;

        foreach (var bar in new FrameworkElement[] { TopBar, BottomBar, QuickMenu, SettingsPanel, PreviousArrow, NextArrow })
        {
            bar.MouseEnter += (_, _) => _vm.SetControlsHovered(true);
            bar.MouseLeave += (_, _) => _vm.SetControlsHovered(IsOverControls());
        }

        PreviewKeyDown += OnPreviewKeyDown;
        PreviewTextInput += (_, e) => KeyRouter.HandleTextInput(e, _vm);
        Drop += (_, e) => _owner.OpenDropped(e);
        DragOver += (_, e) => MainWindow.SetDropEffect(e);
        Deactivated += (_, _) => _vm.CancelHold();
        Closing += OnClosing;

        CutStartBox.KeyDown += OnTimeBoxKeyDown;
        CutEndBox.KeyDown += OnTimeBoxKeyDown;
        CutStartBox.LostKeyboardFocus += (_, _) => _vm.Cut.CommitStartTextCommand.Execute(null);
        CutEndBox.LostKeyboardFocus += (_, _) => _vm.Cut.CommitEndTextCommand.Execute(null);

        _vm.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <summary>Fermeture réelle (la fenêtre principale se ferme).</summary>
    internal void CloseForShutdown()
    {
        _allowClose = true;
        Close();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(WndProc);
        }
    }

    /// <summary>
    /// Un clic n'active pas cette fenêtre (le clavier reste à la fenêtre principale et sa barre de titre reste active),
    /// sauf sur un champ de saisie, qui a besoin du clavier.
    /// </summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_MOUSEACTIVATE)
        {
            handled = true;
            return IsTextBoxUnderCursor() ? Win32.MA_ACTIVATE : Win32.MA_NOACTIVATE;
        }

        return IntPtr.Zero;
    }

    private bool IsTextBoxUnderCursor()
    {
        if (!Win32.GetCursorPos(out var cursor))
        {
            return false;
        }

        var point = PointFromScreen(new Point(cursor.X, cursor.Y));
        var hit = InputHitTest(point) as DependencyObject;
        for (var element = hit; element is not null; element = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
        {
            if (element is TextBoxBase)
            {
                return true;
            }
        }

        return false;
    }

    // ----- Souris sur la zone vidéo / photo -----

    private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        _vm.UserActivity();
        if (_vm.IsQuickMenuOpen || _vm.IsSpeedMenuOpen)
        {
            _vm.CloseMenus();
            e.Handled = true;
            return;
        }

        var position = e.GetPosition(Root);
        if (_vm.IsPhotoMode)
        {
            if (e.ClickCount >= 2)
            {
                _vm.PhotoDoubleClick(position.X, position.Y);
            }
            else if (_vm.CanPanPhoto)
            {
                // Photo zoomée : glisser déplace l'image.
                if (InputSurface.CaptureMouse())
                {
                    _panning = true;
                    _lastPanPoint = position;
                    InputSurface.Cursor = Cursors.SizeAll;
                }
            }
            else if (InputSurface.CaptureMouse())
            {
                // Photo ajustée : glisser à gauche ou à droite change de photo.
                _pressingVideo = true;
                _vm.VideoPressed(1, position.X, position.Y);
            }

            e.Handled = true;
            return;
        }

        if (_vm.IsMediaMode && !_vm.HasError)
        {
            // Capture : le relâchement est reçu même si le curseur sort de la fenêtre.
            if (InputSurface.CaptureMouse())
            {
                _pressingVideo = true;
                _vm.VideoPressed(e.ClickCount, position.X, position.Y);
            }

            e.Handled = true;
        }
    }

    /// <summary>Clic droit sur la vidéo : tout le HUD disparaît (la lecture continue) jusqu'au prochain mouvement.</summary>
    private void OnSurfaceRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_pressingVideo || _panning)
        {
            return; // Bouton gauche encore enfoncé : on ne mélange pas les gestes.
        }

        var screen = PointToScreen(e.GetPosition(this));
        _lastMouseScreenPoint = screen;
        _vm.HideHud(screen.X, screen.Y);
    }

    private void OnSurfaceMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressingVideo)
        {
            _pressingVideo = false; // Avant la libération : la perte de capture ne doit pas annuler ce clic.
            _vm.VideoReleased();
            InputSurface.ReleaseMouseCapture();
            e.Handled = true;
        }
        else if (_panning)
        {
            _panning = false;
            InputSurface.ReleaseMouseCapture();
            InputSurface.Cursor = null;
            e.Handled = true;
        }
    }

    private void OnSurfaceLostCapture(object sender, MouseEventArgs e)
    {
        if (_pressingVideo)
        {
            // Capture perdue (autre fenêtre, Alt+Tab…) : vitesse d'origine rétablie.
            _pressingVideo = false;
            _vm.CancelHold();
        }

        if (_panning)
        {
            _panning = false;
            InputSurface.Cursor = null;
        }
    }

    private void OnSurfaceMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressingVideo)
        {
            var point = e.GetPosition(Root);
            _vm.VideoMoved(point.X, point.Y);
        }
        else if (_panning)
        {
            var position = e.GetPosition(Root);
            _vm.PhotoPan(position.X - _lastPanPoint.X, position.Y - _lastPanPoint.Y);
            _lastPanPoint = position;
        }
    }

    private void OnSurfaceWheel(object sender, MouseWheelEventArgs e)
    {
        if (_vm.IsPhotoMode)
        {
            var position = e.GetPosition(Root);
            _vm.PhotoWheel(e.Delta, position.X, position.Y);
            _vm.UserActivity();
            e.Handled = true;
        }
    }

    /// <summary>Mouvement réel de la souris (Windows envoie aussi des mouvements fictifs, ignorés ici).</summary>
    private void OnAnyMouseMove(object sender, MouseEventArgs e)
    {
        var screen = PointToScreen(e.GetPosition(this));
        if (_lastMouseScreenPoint is { } last && Math.Abs(last.X - screen.X) < 0.5 && Math.Abs(last.Y - screen.Y) < 0.5)
        {
            return;
        }

        _lastMouseScreenPoint = screen;
        _vm.PointerMoved(screen.X, screen.Y);
    }

    private bool IsOverControls() =>
        TopBar.IsMouseOver || BottomBar.IsMouseOver || QuickMenu.IsMouseOver || SettingsPanel.IsMouseOver
        || PreviousArrow.IsMouseOver || NextArrow.IsMouseOver;

    // ----- Affichage des contrôles -----

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PlayerViewModel.ControlsVisible):
                FadeControls(_vm.ControlsVisible);
                UpdateCursor();
                break;
            case nameof(PlayerViewModel.IsFullscreen):
                UpdateCursor();
                break;
        }
    }

    private void FadeControls(bool visible)
    {
        var animation = new DoubleAnimation(visible ? 1 : 0, FadeDuration) { FillBehavior = FillBehavior.HoldEnd };
        if (visible)
        {
            ControlsLayer.Visibility = Visibility.Visible;
            ControlsLayer.IsHitTestVisible = true;
        }
        else
        {
            ControlsLayer.IsHitTestVisible = false;
            animation.Completed += (_, _) =>
            {
                if (!_vm.ControlsVisible)
                {
                    // Masqué pour de bon : plus aucun rendu tant que les contrôles sont cachés.
                    ControlsLayer.Visibility = Visibility.Hidden;
                }
            };
        }

        ControlsLayer.BeginAnimation(OpacityProperty, animation);
    }

    /// <summary>En plein écran, le curseur disparaît avec les contrôles.</summary>
    private void UpdateCursor() =>
        Root.Cursor = _vm.IsFullscreen && !_vm.ControlsVisible ? Cursors.None : null;

    // ----- Clavier -----

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (KeyRouter.IsTyping())
        {
            return; // Les champs de temps gèrent Entrée et Échap eux-mêmes.
        }

        KeyRouter.HandleKeyDown(e, _vm);
    }

    private void OnTimeBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
        {
            return;
        }

        var box = (TextBox)sender;
        if (e.Key == Key.Enter)
        {
            if (box == CutStartBox)
            {
                _vm.Cut.CommitStartTextCommand.Execute(null);
            }
            else
            {
                _vm.Cut.CommitEndTextCommand.Execute(null);
            }
        }

        // Fin de saisie : le clavier revient au lecteur.
        e.Handled = true;
        Keyboard.ClearFocus();
        _owner.Activate();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_allowClose)
        {
            // Alt+F4 pendant la saisie d'un temps : c'est l'application qui se ferme.
            e.Cancel = true;
            _owner.Close();
        }
    }
}
