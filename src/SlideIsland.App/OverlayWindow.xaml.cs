using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using SlideIsland.App.Services;
using SlideIsland.Core;

namespace SlideIsland.App;

public partial class OverlayWindow : Window
{
    private const double BaseWindowWidth = 208;
    private const double BaseWindowHeight = 80;

    private static readonly Color NormalColor = Color.FromRgb(0x65, 0xE3, 0xD2);
    private static readonly Color WarningColor = Color.FromRgb(0xF5, 0xC1, 0x5D);
    private static readonly Color CriticalColor = Color.FromRgb(0xFF, 0x6D, 0x7D);
    private static readonly Color AlertRed = Color.FromRgb(0xFF, 0x3D, 0x5A);

    private readonly SolidColorBrush _accentBrush = new(NormalColor);
    private readonly SolidColorBrush _borderBrush = new(NormalColor) { Opacity = 0.56 };
    private readonly SolidColorBrush _digitBrush = new(Colors.White);

    private IntPtr _hwnd;
    private SessionMode _mode = SessionMode.Idle;
    private Color? _appliedStateColor;
    private Color? _appliedDisplayColor;
    private string? _lastTimeText;
    private double _scale = 1.0;

    private bool _dragging;
    private bool _dragMoved;
    private readonly bool _showInTaskbarForTesting;
    private double _dragFractionX;
    private double _dragFractionY;
    private NativeMethods.POINT _dragStartCursor;

    public OverlayWindow()
    {
        InitializeComponent();
        _showInTaskbarForTesting = string.Equals(
            Environment.GetEnvironmentVariable("SLIDEISLAND_SHOW_OVERLAY_IN_TASKBAR"),
            "1",
            StringComparison.Ordinal);
        if (_showInTaskbarForTesting)
        {
            ShowInTaskbar = true;
        }

        RingProgress.Stroke = _accentBrush;
        RingGlyph.Foreground = _accentBrush;
        TimeText.Foreground = _digitBrush;
        Island.BorderBrush = _borderBrush;
        ApplyScale(1.0);
        RingProgress.Data = BuildArcGeometry(1.0);
    }

    public event Action? OpenSettingsRequested;

    public event Action? RestartRequested;

    public event Action? StopTrialRequested;

    public event Action? ExitRequested;

    /// <summary>Relative position on a specific monitor, raised after a drag.</summary>
    public event Action<double, double, string>? PositionCommitted;

    public bool IsDragging => _dragging;

    public void PrepareSession(SessionMode mode, double scale)
    {
        _mode = mode;
        _lastTimeText = null;
        StopFlash();
        ApplyScale(scale);

        // Show invisibly first so the controller can place the window before it appears.
        Opacity = 0;
        BeginAnimation(OpacityProperty, null);
        if (!IsVisible)
        {
            Show();
        }
    }

    public void FadeIn()
    {
        if (!IsVisible)
        {
            return;
        }

        var animation = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        BeginAnimation(OpacityProperty, animation);
    }

    public void HideOverlay()
    {
        FinishDrag(persist: false);
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        _mode = SessionMode.Idle;
        StopFlash();
        if (IsVisible)
        {
            Hide();
        }
    }

    public void StopFlash()
    {
        AlertWash.BeginAnimation(OpacityProperty, null);
        AlertWash.Opacity = 0;
        IslandShadow.BeginAnimation(DropShadowEffect.ColorProperty, null);
        IslandShadow.BeginAnimation(DropShadowEffect.OpacityProperty, null);
        IslandShadow.Color = Colors.Black;
        IslandShadow.Opacity = 0.58;
        _accentBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        _borderBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        _digitBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        IslandScale.ScaleX = 1.0;
        IslandScale.ScaleY = 1.0;
        _accentBrush.Color = _appliedStateColor ?? NormalColor;
        _borderBrush.Color = _appliedDisplayColor ?? NormalColor;
        _digitBrush.Color = _appliedDisplayColor is Color color && color != NormalColor
            ? color
            : Colors.White;
    }

    /// <summary>
    /// Alert visuals are intentionally text-free: a red warning light blooms
    /// inside the pill, the border/ring/glow pulse red and the island scales
    /// gently. Repeated a few times by CSS-free WPF keyframe animations.
    /// </summary>
    public void FlashAlert(bool final)
    {
        try
        {
            var duration = TimeSpan.FromMilliseconds(950);
            var repeat = new RepeatBehavior(final ? 4 : 3);
            var baseAccent = _accentBrush.Color;
            var baseBorder = _borderBrush.Color;

            _accentBrush.BeginAnimation(
                SolidColorBrush.ColorProperty,
                BuildColorFlash(baseAccent, AlertRed, duration, repeat));
            _borderBrush.BeginAnimation(
                SolidColorBrush.ColorProperty,
                BuildColorFlash(baseBorder, AlertRed, duration, repeat));
            IslandShadow.BeginAnimation(
                DropShadowEffect.ColorProperty,
                BuildColorFlash(Colors.Black, AlertRed, duration, repeat));
            IslandShadow.BeginAnimation(
                DropShadowEffect.OpacityProperty,
                BuildDoubleFlash(0.58, 0.98, duration, repeat));
            AlertWash.BeginAnimation(
                OpacityProperty,
                BuildDoubleFlash(0.0, 1.0, duration, repeat));
            IslandScale.BeginAnimation(
                ScaleTransform.ScaleXProperty,
                BuildDoubleFlash(1.0, 1.035, duration, repeat));
            IslandScale.BeginAnimation(
                ScaleTransform.ScaleYProperty,
                BuildDoubleFlash(1.0, 1.035, duration, repeat));
        }
        catch (Exception ex)
        {
            Log.Warn("Alert animation failed; falling back to a simple pulse: " + ex.Message);
            Pulse();
        }
    }

    public void Pulse()
    {
        var scaleX = new DoubleAnimation(1.0, 1.04, TimeSpan.FromMilliseconds(210))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut },
        };
        var scaleY = (DoubleAnimation)scaleX.Clone();
        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
    }

    public void Render(CountdownSnapshot snapshot)
    {
        var completed = snapshot.Phase == TimerPhase.Completed;
        var urgency = completed ? UrgencyLevel.Critical : CountdownFormat.UrgencyFor(snapshot.Remaining);
        var stateColor = completed
            ? CriticalColor
            : urgency switch
            {
                UrgencyLevel.Warning => WarningColor,
                UrgencyLevel.Critical => CriticalColor,
                _ => NormalColor,
            };

        ApplyAccentColors(stateColor, completed);

        var timeText = CountdownFormat.Clock(TimeSpan.FromSeconds(snapshot.DisplaySeconds));
        if (!string.Equals(_lastTimeText, timeText, StringComparison.Ordinal))
        {
            _lastTimeText = timeText;
            TimeText.Text = timeText;
        }

        RingProgress.Data = BuildArcGeometry(snapshot.RemainingFraction);
    }

    public void EnsureTopmost()
    {
        if (_hwnd != IntPtr.Zero)
        {
            OverlayPositioner.RaiseTopmost(_hwnd);
        }
    }

    private void ApplyScale(double scale)
    {
        _scale = Math.Clamp(scale, 0.7, 1.6);
        ContentScale.ScaleX = _scale;
        ContentScale.ScaleY = _scale;
        Width = BaseWindowWidth * _scale;
        Height = BaseWindowHeight * _scale;
    }

    private void ApplyAccentColors(Color stateColor, bool completed)
    {
        if (_appliedStateColor != stateColor)
        {
            _appliedStateColor = stateColor;
            _accentBrush.Color = stateColor;
            RingGlyph.Foreground = _accentBrush;
        }

        if (_appliedDisplayColor != stateColor)
        {
            _appliedDisplayColor = stateColor;
            _borderBrush.Color = stateColor;
            _borderBrush.Opacity = 0.56;
            Island.BorderBrush = _borderBrush;
            _digitBrush.Color = stateColor == NormalColor && !completed ? Colors.White : stateColor;
            TimeText.Foreground = _digitBrush;
        }
    }

    private static ColorAnimationUsingKeyFrames BuildColorFlash(
        Color baseColor,
        Color peakColor,
        TimeSpan duration,
        RepeatBehavior repeat)
    {
        var animation = new ColorAnimationUsingKeyFrames
        {
            Duration = duration,
            RepeatBehavior = repeat,
            FillBehavior = FillBehavior.Stop,
        };
        animation.KeyFrames.Add(new LinearColorKeyFrame(baseColor, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new LinearColorKeyFrame(peakColor, Time(140)));
        animation.KeyFrames.Add(new LinearColorKeyFrame(baseColor, Time(380)));
        animation.KeyFrames.Add(new LinearColorKeyFrame(peakColor, Time(540)));
        animation.KeyFrames.Add(new LinearColorKeyFrame(baseColor, Time(820)));
        animation.KeyFrames.Add(new LinearColorKeyFrame(baseColor, Time(950)));
        return animation;
    }

    private static DoubleAnimationUsingKeyFrames BuildDoubleFlash(
        double baseValue,
        double peakValue,
        TimeSpan duration,
        RepeatBehavior repeat)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = duration,
            RepeatBehavior = repeat,
            FillBehavior = FillBehavior.Stop,
        };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(baseValue, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(peakValue, Time(140)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(baseValue, Time(380)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(peakValue, Time(540)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(baseValue, Time(820)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(baseValue, Time(950)));
        return animation;
    }

    private static KeyTime Time(double milliseconds) =>
        KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds));

    private static Geometry BuildArcGeometry(double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        if (fraction <= 0.001)
        {
            return Geometry.Empty;
        }

        fraction = Math.Min(fraction, 0.9999);
        const double centerX = 15;
        const double centerY = 15;
        const double radius = 12.6;
        const double startAngle = -90;
        var sweep = 360 * fraction;
        var endAngle = startAngle + sweep;
        var start = PointOnCircle(centerX, centerY, radius, startAngle);
        var end = PointOnCircle(centerX, centerY, radius, endAngle);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, isFilled: false, isClosed: false);
            context.ArcTo(
                end,
                new Size(radius, radius),
                rotationAngle: 0,
                isLargeArc: sweep > 180,
                sweepDirection: SweepDirection.Clockwise,
                isStroked: true,
                isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Point PointOnCircle(double centerX, double centerY, double radius, double angleDegrees)
    {
        var radians = angleDegrees * Math.PI / 180.0;
        return new Point(centerX + radius * Math.Cos(radians), centerY + radius * Math.Sin(radians));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(WndProc);
        }

        if (!_showInTaskbarForTesting)
        {
            var extendedStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(
                _hwnd,
                NativeMethods.GWL_EXSTYLE,
                extendedStyle | NativeMethods.WS_EX_TOOLWINDOW);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            // Never take keyboard focus from the running slide show when the user
            // drags or right-clicks the island.
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }

        return IntPtr.Zero;
    }

    private void Island_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        if (!NativeMethods.GetWindowRect(_hwnd, out var rect) ||
            !NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        _dragging = true;
        _dragMoved = false;
        _dragStartCursor = cursor;
        _dragFractionX = Math.Clamp((cursor.X - rect.Left) / (double)Math.Max(1, rect.Width), 0, 1);
        _dragFractionY = Math.Clamp((cursor.Y - rect.Top) / (double)Math.Max(1, rect.Height), 0, 1);
        Island.CaptureMouse();
        e.Handled = true;
    }

    private void Island_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        if (!_dragMoved)
        {
            if (Math.Abs(cursor.X - _dragStartCursor.X) < 4 &&
                Math.Abs(cursor.Y - _dragStartCursor.Y) < 4)
            {
                return;
            }

            _dragMoved = true;
        }

        if (!NativeMethods.GetWindowRect(_hwnd, out var rect))
        {
            return;
        }

        var width = rect.Width;
        var height = rect.Height;
        var x = cursor.X - (int)Math.Round(_dragFractionX * width);
        var y = cursor.Y - (int)Math.Round(_dragFractionY * height);

        var virtualLeft = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var virtualTop = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        var virtualWidth = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        var virtualHeight = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
        x = width >= virtualWidth ? virtualLeft : Math.Clamp(x, virtualLeft, virtualLeft + virtualWidth - width);
        y = height >= virtualHeight ? virtualTop : Math.Clamp(y, virtualTop, virtualTop + virtualHeight - height);

        NativeMethods.SetWindowPos(
            _hwnd,
            NativeMethods.HWND_TOPMOST,
            x,
            y,
            0,
            0,
            NativeMethods.SWP_NOSIZE |
            NativeMethods.SWP_NOACTIVATE |
            NativeMethods.SWP_NOOWNERZORDER |
            NativeMethods.SWP_NOSENDCHANGING);
    }

    private void Island_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragging)
        {
            FinishDrag(persist: true);
            e.Handled = true;
        }
    }

    private void Island_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_dragging)
        {
            FinishDrag(persist: true);
        }
    }

    private void FinishDrag(bool persist)
    {
        if (!_dragging)
        {
            return;
        }

        var moved = _dragMoved;
        _dragging = false;
        _dragMoved = false;
        if (Island.IsMouseCaptured)
        {
            Island.ReleaseMouseCapture();
        }

        if (!persist || !moved || !NativeMethods.GetWindowRect(_hwnd, out var rect))
        {
            return;
        }

        NativeMethods.GetCursorPos(out var cursor);
        var monitors = MonitorService.GetMonitors();
        MonitorInfo? bestMonitor = null;
        long bestArea = 0;
        foreach (var monitor in monitors)
        {
            var area = IntersectionArea(rect, monitor);
            if (area > bestArea)
            {
                bestArea = area;
                bestMonitor = monitor;
            }
        }

        var targetMonitor = bestMonitor
                            ?? MonitorService.FromPoint(cursor.X, cursor.Y)
                            ?? MonitorService.FromWindow(_hwnd);
        if (targetMonitor is null)
        {
            return;
        }

        var windowArea = (long)Math.Max(1, rect.Width) * Math.Max(1, rect.Height);
        if (bestArea * 2 < windowArea)
        {
            // Do not let the island get lost in a gap between monitors or mostly
            // outside the desktop. Snap it just inside the nearest screen.
            var maxX = targetMonitor.Left + Math.Max(0, targetMonitor.Width - rect.Width);
            var maxY = targetMonitor.Top + Math.Max(0, targetMonitor.Height - rect.Height);
            var x = Math.Clamp(rect.Left, targetMonitor.Left, maxX);
            var y = Math.Clamp(rect.Top, targetMonitor.Top, maxY);
            NativeMethods.SetWindowPos(
                _hwnd,
                NativeMethods.HWND_TOPMOST,
                x,
                y,
                0,
                0,
                NativeMethods.SWP_NOSIZE |
                NativeMethods.SWP_NOACTIVATE |
                NativeMethods.SWP_NOOWNERZORDER |
                NativeMethods.SWP_SHOWWINDOW);
            NativeMethods.GetWindowRect(_hwnd, out rect);
        }

        EnsureTopmost();
        var placement = OverlayPositioner.Normalize(rect, targetMonitor);
        PositionCommitted?.Invoke(placement.RelativeX, placement.RelativeY, targetMonitor.DeviceName);
    }

    private static long IntersectionArea(NativeMethods.RECT rect, MonitorInfo monitor)
    {
        var width = Math.Max(0, Math.Min(rect.Right, monitor.Right) - Math.Max(rect.Left, monitor.Left));
        var height = Math.Max(0, Math.Min(rect.Bottom, monitor.Bottom) - Math.Max(rect.Top, monitor.Top));
        return (long)width * height;
    }

    private void OverlayContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu menu && menu.Items.Count > 2 && menu.Items[2] is MenuItem stopItem)
        {
            stopItem.Visibility = _mode == SessionMode.Trial ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e) => OpenSettingsRequested?.Invoke();

    private void Restart_Click(object sender, RoutedEventArgs e) => RestartRequested?.Invoke();

    private void StopTrial_Click(object sender, RoutedEventArgs e) => StopTrialRequested?.Invoke();

    private void Exit_Click(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        // The override handles the hook; this XAML event keeps initialization explicit.
    }
}
