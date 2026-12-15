using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace UltimatePlayer.App.Controls;

/// <summary>
/// Frise du Cut : deux poignées (début et fin), zones hors sélection assombries, tête de lecture.
/// Un clic ailleurs sur la frise déplace la lecture.
/// </summary>
public sealed class CutTimeline : FrameworkElement
{
    private const double TrackHeight = 30;
    private const double HandleWidth = 10;

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(CutTimeline), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StartProperty = DependencyProperty.Register(
        nameof(Start), typeof(double), typeof(CutTimeline),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty EndProperty = DependencyProperty.Register(
        nameof(End), typeof(double), typeof(CutTimeline),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
        nameof(Position), typeof(double), typeof(CutTimeline), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SeekCommandProperty = DependencyProperty.Register(
        nameof(SeekCommand), typeof(ICommand), typeof(CutTimeline));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(CutTimeline), new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush TrackBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush DimBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0x00, 0x00, 0x00)));
    private static readonly Brush PlayheadBrush = Freeze(new SolidColorBrush(Colors.White));

    private enum DragTarget
    {
        None,
        Start,
        End,
        Seek,
    }

    private DragTarget _drag;

    public CutTimeline()
    {
        Height = TrackHeight + 8;
        Cursor = Cursors.Hand;
        Focusable = false;
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Start
    {
        get => (double)GetValue(StartProperty);
        set => SetValue(StartProperty, value);
    }

    public double End
    {
        get => (double)GetValue(EndProperty);
        set => SetValue(EndProperty, value);
    }

    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public ICommand? SeekCommand
    {
        get => (ICommand?)GetValue(SeekCommandProperty);
        set => SetValue(SeekCommandProperty, value);
    }

    public Brush Accent
    {
        get => (Brush)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    private double Usable => Math.Max(1, ActualWidth - HandleWidth * 2);

    private double XOf(double seconds) => Maximum <= 0 ? HandleWidth : HandleWidth + Math.Clamp(seconds / Maximum, 0, 1) * Usable;

    private double SecondsAt(double x) => Maximum <= 0 ? 0 : Math.Clamp((x - HandleWidth) / Usable, 0, 1) * Maximum;

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        var top = (ActualHeight - TrackHeight) / 2;
        var track = new Rect(HandleWidth, top, Usable, TrackHeight);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        dc.DrawRoundedRectangle(TrackBrush, null, track, 4, 4);
        if (Maximum <= 0)
        {
            return;
        }

        var startX = XOf(Start);
        var endX = XOf(End);
        var accentPen = new Pen(Accent, 2);
        accentPen.Freeze();

        // Sélection encadrée, hors sélection assombri.
        dc.DrawRectangle(DimBrush, null, new Rect(track.X, top, Math.Max(0, startX - track.X), TrackHeight));
        dc.DrawRectangle(DimBrush, null, new Rect(endX, top, Math.Max(0, track.Right - endX), TrackHeight));
        dc.DrawRectangle(null, accentPen, new Rect(startX, top + 1, Math.Max(0, endX - startX), TrackHeight - 2));

        DrawHandle(dc, startX - HandleWidth, top);
        DrawHandle(dc, endX, top);

        var playX = XOf(Position);
        dc.DrawRectangle(PlayheadBrush, null, new Rect(playX - 1, top - 4, 2, TrackHeight + 8));
    }

    private void DrawHandle(DrawingContext dc, double x, double top)
    {
        dc.DrawRoundedRectangle(Accent, null, new Rect(x, top, HandleWidth, TrackHeight), 3, 3);
        var grip = new Pen(Brushes.White, 1.2);
        grip.Freeze();
        var center = x + HandleWidth / 2;
        dc.DrawLine(grip, new Point(center - 1.5, top + 10), new Point(center - 1.5, top + TrackHeight - 10));
        dc.DrawLine(grip, new Point(center + 1.5, top + 10), new Point(center + 1.5, top + TrackHeight - 10));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Maximum <= 0)
        {
            return;
        }

        e.Handled = true;
        var x = e.GetPosition(this).X;
        var startX = XOf(Start);
        var endX = XOf(End);
        if (x >= startX - HandleWidth - 4 && x <= startX + 4 && Math.Abs(x - startX) <= Math.Abs(x - endX))
        {
            _drag = DragTarget.Start;
        }
        else if (x >= endX - 4 && x <= endX + HandleWidth + 4)
        {
            _drag = DragTarget.End;
        }
        else
        {
            _drag = DragTarget.Seek;
            Seek(SecondsAt(x));
        }

        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag == DragTarget.None)
        {
            return;
        }

        var x = e.GetPosition(this).X;
        switch (_drag)
        {
            case DragTarget.Start:
                SetCurrentValue(StartProperty, Math.Min(SecondsAt(x + HandleWidth / 2), End));
                break;
            case DragTarget.End:
                SetCurrentValue(EndProperty, Math.Max(SecondsAt(x - HandleWidth / 2), Start));
                break;
            case DragTarget.Seek:
                Seek(SecondsAt(x));
                break;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_drag != DragTarget.None)
        {
            e.Handled = true;
            ReleaseMouseCapture();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = DragTarget.None;
    }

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
}
