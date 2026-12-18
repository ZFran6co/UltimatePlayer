using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.App.Controls;

/// <summary>
/// Barre de progression façon lecteur web : pleine largeur, remplissage à la couleur d'accent, plus épaisse au survol,
/// clic ou glissement pour se déplacer, temps affiché au-dessus du curseur.
/// </summary>
public sealed class SeekBar : FrameworkElement
{
    private const double BarThickness = 4;
    private const double HoverThickness = 7;
    private const double ThumbRadius = 7;
    private const double HitZoneHeight = 18;

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(SeekBar), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(SeekBar), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SeekCommandProperty = DependencyProperty.Register(
        nameof(SeekCommand), typeof(ICommand), typeof(SeekBar));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(SeekBar), new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush TrackBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush HoverBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush TipBackground = Freeze(new SolidColorBrush(Color.FromArgb(0xE6, 0x10, 0x10, 0x10)));
    private static readonly Typeface TipTypeface = new("Segoe UI");

    private bool _hovering;
    private bool _dragging;
    private double _dragValue;
    private double _hoverX;

    public SeekBar()
    {
        Cursor = Cursors.Hand;
        Focusable = false;
        Height = 44;
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Exécutée avec la position demandée, en secondes.</summary>
    public ICommand? SeekCommand
    {
        get => (ICommand?)GetValue(SeekCommandProperty);
        set => SetValue(SeekCommandProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    private double BarCenterY => ActualHeight - HitZoneHeight / 2;

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        var width = ActualWidth;
        var centerY = BarCenterY;

        // Zone sensible (transparente) un peu plus haute que la barre, pour viser facilement.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, ActualHeight - HitZoneHeight, width, HitZoneHeight));

        var thickness = _hovering || _dragging ? HoverThickness : BarThickness;
        var track = new Rect(0, centerY - thickness / 2, width, thickness);
        dc.DrawRoundedRectangle(TrackBrush, null, track, thickness / 2, thickness / 2);

        var max = Maximum;
        if (max <= 0)
        {
            return;
        }

        if (_hovering && !_dragging)
        {
            var hoverWidth = Math.Clamp(_hoverX, 0, width);
            dc.DrawRoundedRectangle(HoverBrush, null, new Rect(0, track.Y, hoverWidth, thickness), thickness / 2, thickness / 2);
        }

        var value = _dragging ? _dragValue : Value;
        var fillWidth = Math.Clamp(value / max, 0, 1) * width;
        dc.DrawRoundedRectangle(Fill, null, new Rect(0, track.Y, fillWidth, thickness), thickness / 2, thickness / 2);

        if (_hovering || _dragging)
        {
            dc.DrawEllipse(Fill, null, new Point(fillWidth, centerY), ThumbRadius, ThumbRadius);
            var tipSeconds = _dragging ? _dragValue : ValueAt(_hoverX);
            DrawTip(dc, TimeFormat.Clock(TimeSpan.FromSeconds(tipSeconds), TimeSpan.FromSeconds(max)), _dragging ? fillWidth : _hoverX, width);
        }
    }

    private void DrawTip(DrawingContext dc, string text, double x, double width)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, TipTypeface, 12, Brushes.White, dpi);
        var boxWidth = formatted.Width + 14;
        var boxHeight = formatted.Height + 6;
        var left = Math.Clamp(x - boxWidth / 2, 0, Math.Max(0, width - boxWidth));
        var top = ActualHeight - HitZoneHeight - boxHeight - 2;
        dc.DrawRoundedRectangle(TipBackground, null, new Rect(left, top, boxWidth, boxHeight), 4, 4);
        dc.DrawText(formatted, new Point(left + 7, top + 3));
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
    {
        // Seule la bande inférieure réagit : la bulle de temps ne capte pas la souris.
        var p = hitTestParameters.HitPoint;
        return p.Y >= ActualHeight - HitZoneHeight && p.Y <= ActualHeight && p.X >= 0 && p.X <= ActualWidth
            ? new PointHitTestResult(this, p)
            : null;
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _hovering = true;
        _hoverX = e.GetPosition(this).X;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hovering = false;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _hoverX = e.GetPosition(this).X;
        if (_dragging)
        {
            _dragValue = ValueAt(_hoverX);
            Seek(_dragValue);
        }

        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Maximum <= 0)
        {
            return;
        }

        e.Handled = true;
        _dragging = CaptureMouse();
        _dragValue = ValueAt(e.GetPosition(this).X);
        Seek(_dragValue);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragging)
        {
            e.Handled = true;
            ReleaseMouseCapture();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging)
        {
            _dragging = false;
            InvalidateVisual();
        }
    }

    private double ValueAt(double x) => ActualWidth <= 0 ? 0 : Math.Clamp(x / ActualWidth, 0, 1) * Maximum;

    private void Seek(double seconds)
    {
        var command = SeekCommand;
        if (command?.CanExecute(seconds) == true)
        {
            command.Execute(seconds);
        }
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>Accessibilité (lecteurs d'écran, UI Automation) : position lisible et réglable en secondes.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new SeekBarAutomationPeer(this);

    private sealed class SeekBarAutomationPeer(SeekBar owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        private SeekBar Bar => (SeekBar)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

        protected override string GetClassNameCore() => nameof(SeekBar);

        protected override string GetNameCore() => "Position de lecture";

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);

        public double Value => Bar.Value;

        public double Minimum => 0;

        public double Maximum => Bar.Maximum;

        public double SmallChange => 1;

        public double LargeChange => 10;

        public bool IsReadOnly => !Bar.IsEnabled || Bar.Maximum <= 0;

        public void SetValue(double value)
        {
            if (IsReadOnly)
            {
                throw new ElementNotEnabledException();
            }

            Bar.Seek(Math.Clamp(value, 0, Bar.Maximum));
        }
    }
}
