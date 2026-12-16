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
    private bool _rightPressed;
    private bool _zoomedDuringRightPress;
    private bool _middlePanning;
    private Point _lastMiddlePoint;
    private bool _miniMapDragging;

    /// <summary>Hauteur (unités d'interface) du bord haut de l'écran qui fait apparaître la barre de fenêtre en plein écran.</summary>
    private const double WindowBarTrigger = 2;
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
        InputSurface.MouseRightButtonDown += OnSurfaceRightButtonDown; // Aucun menu contextuel.
        InputSurface.MouseRightButtonUp += OnSurfaceRightButtonUp;
        InputSurface.MouseDown += OnSurfaceMiddleButtonDown;
        InputSurface.MouseUp += OnSurfaceMiddleButtonUp;
        PreviewMouseMove += OnAnyMouseMove;
        MouseMove += OnSurfaceMouseMove;

        foreach (var bar in new FrameworkElement[] { TopBar, BottomBar, QuickMenu, SpeedMenu, SettingsPanel, PreviousArrow, NextArrow, MiniMap })
        {
            bar.MouseEnter += (_, _) => _vm.SetControlsHovered(true);
            bar.MouseLeave += (_, _) => _vm.SetControlsHovered(IsOverControls());
        }

        PreviewMouseDown += CloseMenusOnOutsideClick;
        WindowBar.MouseEnter += (_, _) => _vm.KeepWindowBar();
        WindowBar.MouseLeave += (_, _) => _vm.ScheduleWindowBarHide();
        MiniMapSurface.MouseLeftButtonDown += OnMiniMapDown;
        MiniMapSurface.MouseMove += OnMiniMapMove;
        MiniMapSurface.MouseLeftButtonUp += OnMiniMapUp;
        MiniMapSurface.LostMouseCapture += (_, _) => _miniMapDragging = false;
        MiniMap.MouseRightButtonUp += (_, e) => e.Handled = true; // Pas de masquage du HUD depuis la mini-carte.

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
    /// sauf sur un champ de saisie, qui a besoin du clavier. Il active en revanche la fenêtre principale si elle ne
    /// l'était pas : cliquer sur la vidéo ramène Ultimate Player au premier plan, comme n'importe quelle fenêtre Windows
    /// (sans « toujours au premier plan »). Avant la v0.4, seul un clic sur la barre de titre le faisait.
    /// </summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (Win32.IsKeyboardMenuRequest(msg, wParam, lParam))
        {
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == Win32.WM_MOUSEACTIVATE)
        {
            handled = true;
            if (IsTextBoxUnderCursor())
            {
                return Win32.MA_ACTIVATE;
            }

            if (!_owner.IsActive)
            {
                // Après le traitement du message en cours (pas d'activation imbriquée).
                Dispatcher.BeginInvoke(() => _owner.Activate());
            }

            return Win32.MA_NOACTIVATE;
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
        if (_rightPressed || _middlePanning)
        {
            e.Handled = true; // Un geste de zoom ou de déplacement est en cours : le clic gauche n'y ajoute rien.
            return;
        }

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

    /// <summary>
    /// Clic droit enfoncé : début d'un clic droit simple (masquer le HUD) ou d'un zoom (molette pendant le maintien).
    /// La capture garantit le relâchement, même hors de la fenêtre.
    /// </summary>
    private void OnSurfaceRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_pressingVideo || _panning || _middlePanning)
        {
            return; // Bouton gauche ou central encore enfoncé : on ne mélange pas les gestes.
        }

        _rightPressed = true;
        _zoomedDuringRightPress = false;
        InputSurface.CaptureMouse();
    }

    /// <summary>
    /// Relâchement du clic droit : s'il y a eu de la molette pendant le maintien, c'était un zoom (le HUD ne bouge pas) ;
    /// sinon c'est un clic droit simple, et tout le HUD disparaît (la lecture continue) jusqu'au prochain mouvement.
    /// </summary>
    private void OnSurfaceRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_rightPressed)
        {
            return;
        }

        var zoomGesture = _zoomedDuringRightPress;
        _rightPressed = false;
        _zoomedDuringRightPress = false;
        if (InputSurface.IsMouseCaptured)
        {
            InputSurface.ReleaseMouseCapture();
        }

        var screen = PointToScreen(e.GetPosition(this));
        _lastMouseScreenPoint = screen;
        if (!zoomGesture)
        {
            _vm.HideHud(screen.X, screen.Y);
        }
    }

    /// <summary>
    /// Molette pendant le maintien du clic droit : zoom de la vidéo autour du curseur (ou de la photo). Renvoie vrai si
    /// la molette a été utilisée. Appelée aussi par la fenêtre principale quand c'est elle qui reçoit la molette.
    /// </summary>
    internal bool TryZoomWithWheel(int delta, Point positionInRoot)
    {
        if (!_rightPressed && Mouse.RightButton != MouseButtonState.Pressed)
        {
            return false;
        }

        _zoomedDuringRightPress = true;
        if (_vm.IsPhotoMode)
        {
            _vm.PhotoWheel(delta, positionInRoot.X, positionInRoot.Y);
        }
        else
        {
            _vm.ZoomVideoWheel(positionInRoot.X, positionInRoot.Y, delta);
        }

        return true;
    }

    /// <summary>Bouton central : déplacer l'image zoomée (vidéo ou photo).</summary>
    private void OnSurfaceMiddleButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        e.Handled = true;
        var zoomed = _vm.IsVideoZoomed || (_vm.IsPhotoMode && _vm.CanPanPhoto);
        if (!zoomed || _pressingVideo || _panning || _rightPressed || !InputSurface.CaptureMouse())
        {
            return;
        }

        _middlePanning = true;
        _lastMiddlePoint = e.GetPosition(Root);
        InputSurface.Cursor = Cursors.SizeAll;
    }

    private void OnSurfaceMiddleButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || !_middlePanning)
        {
            return;
        }

        e.Handled = true;
        _middlePanning = false;
        InputSurface.Cursor = null;
        if (InputSurface.IsMouseCaptured)
        {
            InputSurface.ReleaseMouseCapture();
        }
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

        _rightPressed = false;
        _zoomedDuringRightPress = false;
        if (_middlePanning)
        {
            _middlePanning = false;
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
        else if (_middlePanning)
        {
            var point = e.GetPosition(Root);
            var dx = point.X - _lastMiddlePoint.X;
            var dy = point.Y - _lastMiddlePoint.Y;
            _lastMiddlePoint = point;
            if (_vm.IsPhotoMode)
            {
                _vm.PhotoPan(dx, dy);
            }
            else
            {
                _vm.PanVideo(dx, dy);
            }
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
        if (TryZoomWithWheel(e.Delta, e.GetPosition(Root)))
        {
            e.Handled = true;
            return;
        }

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
        UpdateWindowBar(e.GetPosition(Root), screen);
        if (_rightPressed || _middlePanning)
        {
            return; // Pendant un zoom ou un déplacement, la souris ne fait ni apparaître ni disparaître le HUD.
        }

        _vm.PointerMoved(screen.X, screen.Y);
    }

    /// <summary>
    /// Plein écran : la souris qui touche le haut de l'écran fait apparaître la barre de fenêtre ; elle disparaît peu après
    /// que la souris s'en éloigne (le survol de la barre la garde).
    /// </summary>
    private void UpdateWindowBar(Point position, Point screen)
    {
        if (!_vm.IsFullscreen)
        {
            return;
        }

        if (position.Y <= WindowBarTrigger || IsAtMonitorTop(screen))
        {
            _vm.RevealWindowBar();
        }
        else if (_vm.IsWindowBarVisible && !WindowBar.IsMouseOver && position.Y > WindowBar.ActualHeight)
        {
            _vm.ScheduleWindowBarHide();
        }
    }

    /// <summary>Souris contre le bord haut de l'écran (la fenêtre plein écran peut déborder de quelques pixels).</summary>
    private bool IsAtMonitorTop(Point screen)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || Win32.MonitorTop(handle) is not { } top)
        {
            return false;
        }

        var scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        return screen.Y <= top + (WindowBarTrigger * scale);
    }

    /// <summary>Un clic hors du menu ouvert (et hors des boutons qui l'ouvrent) le ferme.</summary>
    private void CloseMenusOnOutsideClick(object sender, MouseButtonEventArgs e)
    {
        if (!_vm.IsQuickMenuOpen && !_vm.IsSpeedMenuOpen)
        {
            return;
        }

        // La zone vidéo s'en charge elle-même : elle ferme le menu et ignore ce clic (ni pause, ni 2x).
        if (e.OriginalSource is DependencyObject source
            && (IsWithin(source, QuickMenu) || IsWithin(source, SpeedMenu) || IsWithin(source, SpeedButton)
                || IsWithin(source, QuickMenuButton) || IsWithin(source, InputSurface)))
        {
            return;
        }

        _vm.CloseMenus();
    }

    private static bool IsWithin(DependencyObject element, DependencyObject container)
    {
        for (var current = element; current is not null; current = current is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, container))
            {
                return true;
            }
        }

        return false;
    }

    // ----- Mini-carte du zoom -----

    private void OnMiniMapDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!MiniMapSurface.CaptureMouse())
        {
            return;
        }

        _miniMapDragging = true;
        NavigateMiniMap(e.GetPosition(MiniMapSurface), animate: true);
    }

    private void OnMiniMapMove(object sender, MouseEventArgs e)
    {
        if (_miniMapDragging)
        {
            NavigateMiniMap(e.GetPosition(MiniMapSurface), animate: false);
        }
    }

    private void OnMiniMapUp(object sender, MouseButtonEventArgs e)
    {
        if (!_miniMapDragging)
        {
            return;
        }

        e.Handled = true;
        _miniMapDragging = false;
        MiniMapSurface.ReleaseMouseCapture();
    }

    private void NavigateMiniMap(Point point, bool animate)
    {
        if (MiniMapSurface.ActualWidth <= 0 || MiniMapSurface.ActualHeight <= 0)
        {
            return;
        }

        _vm.MiniMapNavigate(point.X / MiniMapSurface.ActualWidth, point.Y / MiniMapSurface.ActualHeight, animate);
    }

    private bool IsOverControls() =>
        TopBar.IsMouseOver || BottomBar.IsMouseOver || QuickMenu.IsMouseOver || SettingsPanel.IsMouseOver
        || PreviousArrow.IsMouseOver || NextArrow.IsMouseOver || SpeedMenu.IsMouseOver || MiniMap.IsMouseOver;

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
