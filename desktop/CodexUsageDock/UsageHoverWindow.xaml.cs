using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CodexUsageDock.Models;
using CodexUsageDock.Services;

namespace CodexUsageDock;

public partial class UsageHoverWindow : Window
{
    private const double ExpandedWidth = 350d;
    private const double ExpandedHeight = 110d;
    private const double SurfaceWidth = 348d;
    private const double SurfaceHeight = 108d;
    private const double DropletSize = 82d;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    private readonly DispatcherTimer _hideDelayTimer;
    private int _animationVersion;
    private Window? _anchor;
    private Action? _afterCollapse;
    private UsageSnapshot? _snapshot;

    public event Action<bool>? MergeStateChanged;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr windowHandle,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    public UsageHoverWindow()
    {
        InitializeComponent();
        _hideDelayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(72) };
        _hideDelayTimer.Tick += (_, _) =>
        {
            _hideDelayTimer.Stop();
            BeginCollapse();
        };
        MouseEnter += (_, _) => _hideDelayTimer.Stop();
        MouseLeave += (_, _) => HideSmooth();
        SourceInitialized += (_, _) =>
        {
            DwmBackdrop.ApplyShapedBlur(this);
            DwmBackdrop.SetRoundedRegion(this, ExpandedHeight / 2d);
        };
        // Pre-create and prepare the HWND while hidden. This prevents Windows from presenting
        // one uncomposed black rectangle before the first hover animation frame.
        _ = new WindowInteropHelper(this).EnsureHandle();
    }

    public void Render(UsageSnapshot snapshot)
    {
        _snapshot = snapshot;
        var hasError = !string.IsNullOrWhiteSpace(snapshot.Error);
        RenderWindow(snapshot.Primary, PrimaryPanel, PrimaryLabel, PrimaryResetText, PrimaryRemainingText, PrimaryProgress);
        RenderWindow(snapshot.Secondary, SecondaryPanel, SecondaryLabel, SecondaryResetText, SecondaryRemainingText, SecondaryProgress);
    }

    public void ApplyLanguage()
    {
        if (_snapshot is not null)
            Render(_snapshot);
    }

    public void ShowNextTo(Window anchor)
    {
        _hideDelayTimer.Stop();
        _anchor = anchor;
        var version = ++_animationVersion;
        MergeStateChanged?.Invoke(true);
        var workArea = SystemParameters.WorkArea;
        var anchorCenterX = anchor.Left + anchor.Width / 2d;
        var anchorCenterY = anchor.Top + anchor.Height / 2d;
        // The capsule's rightmost point equals the orb's rightmost point.
        // With R89 and R42 their centers are 47 px apart, so the orb is internally tangent to the right arc.
        var preferredLeft = anchor.Left + anchor.Width - ExpandedWidth;
        var placedOnLeft = preferredLeft >= workArea.Left + 8d;
        var targetLeft = placedOnLeft
            ? preferredLeft
            : Math.Min(workArea.Right - ExpandedWidth - 8d, anchor.Left);
        var targetTop = Math.Clamp(
            anchorCenterY - ExpandedHeight / 2d,
            workArea.Top + 8d,
            workArea.Bottom - ExpandedHeight - 8d);

        var highlightHome = placedOnLeft ? new Point(0.84d, 0.12d) : new Point(0.16d, 0.12d);
        HoverHighlightBrush.BeginAnimation(RadialGradientBrush.CenterProperty, null);
        HoverHighlightBrush.BeginAnimation(RadialGradientBrush.GradientOriginProperty, null);
        HoverHighlightBrush.Center = highlightHome;
        HoverHighlightBrush.GradientOrigin = highlightHome;
        HoverAmbientLayer.FlowDirection = placedOnLeft ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;

        if (IsVisible)
            CaptureAndStopAnimations();

        var startScaleX = IsVisible ? HoverScale.ScaleX : DropletSize / SurfaceWidth;
        var startScaleY = IsVisible ? HoverScale.ScaleY : DropletSize / SurfaceHeight;
        var startOpacity = IsVisible ? HoverRoot.Opacity : 0d;
        var contentDirection = placedOnLeft ? 8d : -8d;

        Width = ExpandedWidth;
        Height = ExpandedHeight;
        Left = targetLeft;
        Top = targetTop;
        HoverRoot.HorizontalAlignment = placedOnLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        HoverRoot.VerticalAlignment = VerticalAlignment.Center;
        HoverRoot.RenderTransformOrigin = placedOnLeft ? new Point(1d, 0.5d) : new Point(0d, 0.5d);
        HoverDropletSeed.HorizontalAlignment = placedOnLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;

        if (!IsVisible)
        {
            HoverRoot.Width = SurfaceWidth;
            HoverRoot.Height = SurfaceHeight;
            HoverRoot.Opacity = 0d;
            HoverTintLayer.Opacity = 0.12d;
            HoverAmbientLayer.Opacity = 0d;
            HoverEdgeLayer.Opacity = 0.42d;
            HoverContent.Opacity = 0d;
            HoverContentShift.X = contentDirection;
            HoverScale.ScaleX = startScaleX;
            HoverScale.ScaleY = startScaleY;
            HoverSkew.AngleY = 0d;
            HoverDropletSeed.Opacity = 1d;
            Show();
        }

        DwmBackdrop.ApplyShapedBlur(this);
        DwmBackdrop.SetRoundedRegion(this, ExpandedHeight / 2d, false);
        Topmost = anchor.Topmost;
        PlaceBehindAnchor(anchor);

        var times = new[] { 0, 96, 200, 323, 477, 659, 830, 1000 };
        HoverRoot.Width = SurfaceWidth;
        HoverRoot.Height = SurfaceHeight;
        HoverRoot.Opacity = 1d;
        HoverScale.ScaleX = 1d;
        HoverScale.ScaleY = 1d;
        Animate(HoverScale, ScaleTransform.ScaleXProperty,
            new[] { startScaleX, 0.38d, 0.44d, 0.54d, 0.67d, 0.80d, 0.93d, 1d }, times);
        Animate(HoverScale, ScaleTransform.ScaleYProperty,
            new[] { startScaleY, 0.77d, 0.79d, 0.82d, 0.86d, 0.90d, 0.96d, 1d }, times,
            (_, _) => CompleteExpansion(version, targetLeft, targetTop));
        Animate(HoverRoot, UIElement.OpacityProperty,
            new[] { startOpacity, 0.22d, 0.44d, 0.66d, 0.84d, 0.94d, 0.985d, 1d }, times);
        Animate(HoverSkew, SkewTransform.AngleYProperty,
            new[] { 0d, placedOnLeft ? -0.9d : 0.9d, placedOnLeft ? -1.35d : 1.35d, placedOnLeft ? -0.8d : 0.8d, 0d },
            new[] { 0, 200, 409, 705, 1000 });
        Animate(HoverDropletSeed, UIElement.OpacityProperty,
            new[] { HoverDropletSeed.Opacity, 1d, 0.72d, 0.20d, 0d }, new[] { 0, 105, 236, 355, 466 });
        Animate(HoverTintLayer, UIElement.OpacityProperty, new[] { HoverTintLayer.Opacity, 0.34d, 0.72d, 1.04d, 1d }, new[] { 0, 182, 432, 841, 1000 });
        Animate(HoverAmbientLayer, UIElement.OpacityProperty, new[] { HoverAmbientLayer.Opacity, 0.22d, 0.68d, 1.08d, 1d }, new[] { 0, 227, 500, 864, 1000 });
        Animate(HoverEdgeLayer, UIElement.OpacityProperty, new[] { HoverEdgeLayer.Opacity, 0.62d, 0.88d, 1.04d, 1d }, new[] { 0, 159, 477, 864, 1000 });
        Animate(HoverContent, UIElement.OpacityProperty, new[] { HoverContent.Opacity, 0d, 0.24d, 0.78d, 1d }, new[] { 0, 330, 500, 773, 977 });
        Animate(HoverContentShift, TranslateTransform.XProperty, new[] { HoverContentShift.X, contentDirection * 0.72d, contentDirection * 0.28d, 0d }, new[] { 0, 432, 750, 1000 });
    }

    public void HideSmooth()
    {
        if (!IsVisible)
            return;
        _afterCollapse = null;
        _hideDelayTimer.Stop();
        _hideDelayTimer.Start();
    }

    public void CollapseForDetail(Action completed)
    {
        _hideDelayTimer.Stop();
        _afterCollapse = completed;
        if (!IsVisible)
        {
            var callback = _afterCollapse;
            _afterCollapse = null;
            callback?.Invoke();
            return;
        }
        BeginCollapse();
    }

    private void BeginCollapse()
    {
        if (!IsVisible)
            return;

        var version = ++_animationVersion;
        MergeStateChanged?.Invoke(false);
        DwmBackdrop.ApplyShapedBlur(this);
        DwmBackdrop.SetRoundedRegion(this, ExpandedHeight / 2d, false);
        CaptureAndStopAnimations();
        var startScaleX = HoverScale.ScaleX;
        var startScaleY = HoverScale.ScaleY;
        var startOpacity = HoverRoot.Opacity;
        var times = new[] { 0, 129, 276, 441, 629, 818, 1000 };
        HoverScale.ScaleX = DropletSize / SurfaceWidth;
        HoverScale.ScaleY = DropletSize / SurfaceHeight;
        HoverRoot.Opacity = 0d;
        Animate(HoverScale, ScaleTransform.ScaleXProperty,
            new[] { startScaleX, 0.90d, 0.76d, 0.62d, 0.50d, 0.40d, DropletSize / SurfaceWidth }, times);
        Animate(HoverScale, ScaleTransform.ScaleYProperty,
            new[] { startScaleY, 0.96d, 0.90d, 0.86d, 0.82d, 0.78d, DropletSize / SurfaceHeight }, times,
            (_, _) => CompleteCollapse(version));
        Animate(HoverRoot, UIElement.OpacityProperty,
            new[] { startOpacity, Math.Min(startOpacity, 0.97d), 0.90d, 0.76d, 0.56d, 0.28d, 0d }, times);
        Animate(HoverSkew, SkewTransform.AngleYProperty,
            new[] { HoverSkew.AngleY, _anchor is not null && Left < _anchor.Left ? -1.1d : 1.1d, 0d }, new[] { 0, 456, 1000 });
        Animate(HoverDropletSeed, UIElement.OpacityProperty,
            new[] { HoverDropletSeed.Opacity, 0d, 0.36d, 0.82d, 1d }, new[] { 0, 441, 691, 882, 1000 });
        Animate(HoverContent, UIElement.OpacityProperty, new[] { HoverContent.Opacity, 0.34d, 0d }, new[] { 0, 182, 329 });
        Animate(HoverContentShift, TranslateTransform.XProperty, new[] { HoverContentShift.X, HoverContentShift.X * 0.5d, 0d }, new[] { 0, 353, 882 });
        Animate(HoverTintLayer, UIElement.OpacityProperty, new[] { HoverTintLayer.Opacity, 0.76d, 0.18d }, new[] { 0, 500, 971 });
        Animate(HoverAmbientLayer, UIElement.OpacityProperty, new[] { HoverAmbientLayer.Opacity, 0.42d, 0d }, new[] { 0, 441, 912 });
        Animate(HoverEdgeLayer, UIElement.OpacityProperty, new[] { HoverEdgeLayer.Opacity, 0.86d, 0.44d }, new[] { 0, 441, 971 });
    }

    private void CompleteExpansion(int version, double targetLeft, double targetTop)
    {
        if (version != _animationVersion)
            return;
        ClearAllAnimations();
        Width = ExpandedWidth;
        Height = ExpandedHeight;
        Left = targetLeft;
        Top = targetTop;
        HoverRoot.Width = SurfaceWidth;
        HoverRoot.Height = SurfaceHeight;
        HoverRoot.Opacity = 1d;
        HoverScale.ScaleX = 1d;
        HoverScale.ScaleY = 1d;
        HoverSkew.AngleY = 0d;
        HoverDropletSeed.Opacity = 0d;
        HoverTintLayer.Opacity = 1d;
        HoverAmbientLayer.Opacity = 1d;
        HoverEdgeLayer.Opacity = 1d;
        HoverContent.Opacity = 1d;
        HoverContentShift.X = 0d;
        // 稳定态仍保持胶囊 HRGN；不切回系统圆角矩形，避免末帧轮廓跳变。
        DwmBackdrop.SetRoundedRegion(this, ExpandedHeight / 2d, false);
        if (_anchor is not null)
            PlaceBehindAnchor(_anchor);
    }

    private void CompleteCollapse(int version)
    {
        if (version != _animationVersion)
            return;
        ClearAllAnimations();
        Hide();
        HoverRoot.Width = DropletSize;
        HoverRoot.Height = DropletSize;
        HoverRoot.Opacity = 0d;
        HoverScale.ScaleX = DropletSize / SurfaceWidth;
        HoverScale.ScaleY = DropletSize / SurfaceHeight;
        HoverSkew.AngleY = 0d;
        HoverDropletSeed.Opacity = 1d;
        HoverTintLayer.Opacity = 1d;
        HoverAmbientLayer.Opacity = 1d;
        HoverEdgeLayer.Opacity = 1d;
        HoverContent.Opacity = 0d;
        var callback = _afterCollapse;
        _afterCollapse = null;
        callback?.Invoke();
    }

    private void CaptureAndStopAnimations()
    {
        var width = HoverRoot.Width;
        var height = HoverRoot.Height;
        var opacity = HoverRoot.Opacity;
        var tintOpacity = HoverTintLayer.Opacity;
        var ambientOpacity = HoverAmbientLayer.Opacity;
        var edgeOpacity = HoverEdgeLayer.Opacity;
        var contentOpacity = HoverContent.Opacity;
        var contentShift = HoverContentShift.X;
        var scaleX = HoverScale.ScaleX;
        var scaleY = HoverScale.ScaleY;
        var skew = HoverSkew.AngleY;
        var seedOpacity = HoverDropletSeed.Opacity;
        ClearAllAnimations();
        HoverRoot.Width = width;
        HoverRoot.Height = height;
        HoverRoot.Opacity = opacity;
        HoverTintLayer.Opacity = tintOpacity;
        HoverAmbientLayer.Opacity = ambientOpacity;
        HoverEdgeLayer.Opacity = edgeOpacity;
        HoverContent.Opacity = contentOpacity;
        HoverContentShift.X = contentShift;
        HoverScale.ScaleX = scaleX;
        HoverScale.ScaleY = scaleY;
        HoverSkew.AngleY = skew;
        HoverDropletSeed.Opacity = seedOpacity;
    }

    private void ClearAllAnimations()
    {
        HoverRoot.BeginAnimation(FrameworkElement.WidthProperty, null);
        HoverRoot.BeginAnimation(FrameworkElement.HeightProperty, null);
        HoverRoot.BeginAnimation(UIElement.OpacityProperty, null);
        HoverTintLayer.BeginAnimation(UIElement.OpacityProperty, null);
        HoverAmbientLayer.BeginAnimation(UIElement.OpacityProperty, null);
        HoverEdgeLayer.BeginAnimation(UIElement.OpacityProperty, null);
        HoverContent.BeginAnimation(UIElement.OpacityProperty, null);
        HoverContentShift.BeginAnimation(TranslateTransform.XProperty, null);
        HoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        HoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        HoverSkew.BeginAnimation(SkewTransform.AngleYProperty, null);
        HoverDropletSeed.BeginAnimation(UIElement.OpacityProperty, null);
    }

    private void PlaceBehindAnchor(Window anchor)
    {
        var handle = new WindowInteropHelper(this).Handle;
        var anchorHandle = new WindowInteropHelper(anchor).Handle;
        if (handle != IntPtr.Zero && anchorHandle != IntPtr.Zero)
            _ = SetWindowPos(handle, anchorHandle, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    private static void Animate(
        DependencyObject target,
        DependencyProperty property,
        IReadOnlyList<double> values,
        IReadOnlyList<int> times,
        EventHandler? completed = null)
    {
        var animation = BuildAnimation(values, times);
        if (completed is not null)
            animation.Completed += completed;
        if (target is UIElement element)
            element.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        else if (target is Animatable animatable)
            animatable.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        else
            throw new ArgumentException("Animation target must support WPF animations.", nameof(target));
    }

    private void Animate(
        DependencyProperty property,
        IReadOnlyList<double> values,
        IReadOnlyList<int> times,
        EventHandler? completed = null) => Animate(this, property, values, times, completed);

    private static DoubleAnimationUsingKeyFrames BuildAnimation(IReadOnlyList<double> values, IReadOnlyList<int> times)
    {
        var animation = new DoubleAnimationUsingKeyFrames();
        for (var index = 0; index < values.Count; index++)
        {
            var spline = index == 0
                ? new KeySpline(0d, 0d, 1d, 1d)
                : index == values.Count - 1
                    ? new KeySpline(0.22d, 0.78d, 0.24d, 1d)
                    : new KeySpline(0.24d, 0.72d, 0.30d, 1d);
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(values[index], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(times[index] * 0.5d)), spline));
        }
        Timeline.SetDesiredFrameRate(animation, 120);
        return animation;
    }

    private static void RenderWindow(
        RateLimitWindow? window,
        FrameworkElement panel,
        System.Windows.Controls.TextBlock label,
        System.Windows.Controls.TextBlock reset,
        System.Windows.Controls.TextBlock remaining,
        System.Windows.Controls.ProgressBar? progress)
    {
        if (window is null)
        {
            panel.Visibility = Visibility.Collapsed;
            return;
        }

        panel.Visibility = Visibility.Visible;
        label.Text = window.WindowDurationMins == 300
            ? LocalizationService.T("L.FiveHour")
            : LocalizationService.T("L.Weekly");
        reset.Text = FormatReset(window.ResetsAt);
        remaining.Text = $"{window.RemainingPercent:0}%";
        var brush = BrushFor(UsageColorScale.GetColor(window.UsedPercent));
        remaining.Foreground = brush;
        if (progress is not null)
        {
            progress.Value = window.RemainingPercent;
            progress.Foreground = brush;
        }
    }

    private static string FormatReset(DateTimeOffset? resetAt)
    {
        if (!resetAt.HasValue)
            return "重置时间未知";
        var local = resetAt.Value.ToLocalTime();
        var remaining = local - DateTimeOffset.Now;
        if (remaining <= TimeSpan.Zero)
            return "额度窗口正在重置";
        if (remaining < TimeSpan.FromDays(1))
            return $"{Math.Max(0, (int)remaining.TotalHours)} 小时 {remaining.Minutes} 分后重置";
        return $"{local:M月d日 HH:mm} 重置";
    }

    private static SolidColorBrush BrushFor(Color color) => new(color);

#if DEBUG
    internal void ApplyDebugSettings(GlassDebugSettings settings)
    {
        var tint = GlassTheme.IsLightMode ? Color.FromRgb(232, 243, 246) : Color.FromRgb(20, 46, 60);
        HoverTintLayer.Background = new SolidColorBrush(Color.FromArgb(
            (byte)Math.Clamp(Math.Round(settings.WindowTintAlpha * 255d), 0d, 255d), tint.R, tint.G, tint.B));
        HoverAmbientLayer.Opacity = settings.BackdropOnly ? 0d : Math.Clamp(settings.AmbientAlpha / 0.035d, 0d, 2d);
        HoverEdgeLayer.BorderBrush = new SolidColorBrush(Color.FromArgb(
            (byte)Math.Clamp(Math.Round(settings.BorderAlpha * 255d), 0d, 255d), 255, 255, 255));
        HoverHighlightBrush.GradientStops[0].Color = Color.FromArgb(
            (byte)Math.Clamp(Math.Round(settings.PointerSpecularAlpha * 255d), 0d, 255d), 255, 255, 255);
        HoverTintLayer.Opacity = settings.BackdropOnly ? 0d : 1d;
        HoverEdgeLayer.Opacity = settings.BackdropOnly ? 0d : 1d;
        DwmBackdrop.ReapplyDebugAcrylic(this, (byte)Math.Clamp(Math.Round(settings.AcrylicTintAlpha * 255d), 0d, 255d), settings.AcrylicOpacity);
    }
#endif
}
