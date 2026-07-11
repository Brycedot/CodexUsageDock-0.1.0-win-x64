using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CodexUsageDock.Models;
using CodexUsageDock.Services;

namespace CodexUsageDock;

public partial class MainWindow : Window
{
    private const double OrbWindowSize = 84d;
    private const double OrbCornerRadius = 42d;
    private const double ExpandedCornerRadius = 26d;
    private const double ExpandedWidth = 420d;
    private const double ExpandedHeight = 680d;

    private readonly bool _demoMode;
    private readonly CodexAppServerClient _client = new();
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _taskClockTimer;
    private readonly UsageHoverWindow _hoverWindow;
    private readonly TaskDisplayPreferences _taskPreferences = new();
    private IReadOnlyList<CodexTaskItem> _taskItems = Array.Empty<CodexTaskItem>();
    private UsageSnapshot? _snapshot;
    private bool _refreshing;
    private bool _tasksRefreshing;
    private int _taskClockTicks;
    private bool _orbMode = true;
    private bool _detailTransitioning;
    private int _detailAnimationVersion;
    private double _orbLeft;
    private double _orbTop;
    private Point _orbPressScreenPoint;
    private bool _orbDragArmed;
    private bool _orbDragging;
#if DEBUG
    private readonly GlassDebugSettings _glassDebugSettings = new();
    private GlassDebugWindow? _glassDebugWindow;
    private const int GlassDebugHotKeyId = 0x474C;
    private const int WmHotKey = 0x0312;
    private const uint ModShift = 0x0004;
    private const uint ModControl = 0x0002;
    private const uint VirtualKeyG = 0x47;
#endif

    public MainWindow(bool demoMode)
    {
        _demoMode = demoMode;
        InitializeComponent();
        _hoverWindow = new UsageHoverWindow();
        _hoverWindow.MergeStateChanged += AnimateOrbMaterialMerge;
        UpdateLanguageChecks();
        SourceInitialized += (_, _) =>
        {
            DwmBackdrop.ApplyShapedBlur(this);
            // Acrylic 会触碰原生窗口属性；最后施加区域，确保 84×84 小组件是真圆而非系统圆角矩形。
            DwmBackdrop.SetRoundedRegion(this, OrbCornerRadius);
#if DEBUG
            var handle = new WindowInteropHelper(this).Handle;
            ComponentDispatcher.ThreadPreprocessMessage += DebugThreadMessage;
            var hotKeyRegistered = RegisterHotKey(handle, GlassDebugHotKeyId, ModControl | ModShift, VirtualKeyG);
            GlassDiagnostics.Log($"RegisterHotKey Ctrl+Shift+G success={hotKeyRegistered}, error={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
#endif
        };
        Activated += (_, _) => AnimateFocusState(true);
        Deactivated += (_, _) => AnimateFocusState(false);
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(
            DispatcherPriority.Render,
            new Action(() => DwmBackdrop.SetRoundedRegion(
                this,
                _orbMode ? Math.Min(Width, Height) / 2d : ExpandedCornerRadius,
                false)));

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _refreshTimer.Tick += async (_, _) => await RefreshUsageAsync();
        _client.RateLimitsChanged += (_, _) => Dispatcher.BeginInvoke(async () => await RefreshUsageAsync());
        _client.TasksChanged += (_, _) => Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() => RenderTasks(_client.GetObservedTasks())));
        _taskClockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _taskClockTimer.Tick += async (_, _) =>
        {
            TaskItemsControl.Items.Refresh();
            if (++_taskClockTicks % 10 == 0 && !_demoMode)
                await RefreshTasksAsync();
        };

        Loaded += async (_, _) =>
        {
            PositionInitialOrb();
            // WPF 在首轮布局中会再次调整 HWND；布局完成后重申圆形区域。
            await Dispatcher.BeginInvoke(
                DispatcherPriority.ContextIdle,
                new Action(() => DwmBackdrop.SetRoundedRegion(this, OrbCornerRadius)));
            _refreshTimer.Start();
            _taskClockTimer.Start();
            await RefreshUsageAsync();
        };
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape && !_orbMode)
            {
                ToggleOrbMode();
                args.Handled = true;
            }
        };
        Closed += async (_, _) =>
        {
            _refreshTimer.Stop();
            _taskClockTimer.Stop();
            _hoverWindow.Close();
#if DEBUG
            var handle = new WindowInteropHelper(this).Handle;
            _ = UnregisterHotKey(handle, GlassDebugHotKeyId);
            ComponentDispatcher.ThreadPreprocessMessage -= DebugThreadMessage;
#endif
            await _client.DisposeAsync();
        };
    }

    private async Task RefreshUsageAsync()
    {
        if (_refreshing)
            return;

        _refreshing = true;
        RefreshButton.IsEnabled = false;
        RefreshButton.Content = LocalizationService.T("L.Refreshing");
        ConnectionText.Text = LocalizationService.T("L.ReadingQuota");
        ConnectionDot.Fill = BrushFor(UsageColorScale.Orange);

        try
        {
            _snapshot = _demoMode ? DemoUsageFactory.Create() : await _client.RefreshAsync();
            RenderSnapshot(_snapshot);
            if (_demoMode)
                RenderTasks(CreateDemoTasks());
            else
                await RefreshTasksAsync();
        }
        finally
        {
            _refreshing = false;
            RefreshButton.IsEnabled = true;
            RefreshButton.Content = LocalizationService.T("L.Refresh");
        }
    }

    private async Task RefreshTasksAsync()
    {
        if (_tasksRefreshing)
            return;
        _tasksRefreshing = true;
        try
        {
            RenderTasks(await _client.RefreshTasksAsync());
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TaskSectionCaption.Text = Lang("任务同步稍后重试", "Task sync will retry");
        }
        finally
        {
            _tasksRefreshing = false;
        }
    }

    private void RenderTasks(IReadOnlyList<CodexTaskItem> tasks)
    {
        _taskItems = tasks
            .Where(item => !_taskPreferences.IsHidden(item.ThreadId))
            .OrderByDescending(item => item.IsRunning)
            .ThenByDescending(item => item.UpdatedAt)
            .ToArray();
        TaskItemsControl.ItemsSource = _taskItems;
        TaskEmptyText.Visibility = _taskItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var running = _taskItems.Count(item => item.IsRunning);
        var completed = _taskItems.Count - running;
        TaskSectionCaption.Text = _taskItems.Count == 0
            ? LocalizationService.T("L.AutoSync")
            : LocalizationService.IsEnglish
                ? $"{running} running · {completed} done"
                : $"{running} 运行 · {completed} 完成";
    }

    private static IReadOnlyList<CodexTaskItem> CreateDemoTasks()
    {
        var now = DateTimeOffset.Now;
        return new[]
        {
            new CodexTaskItem("demo-running", "重构用量监控的 Liquid Glass 界面", true, now.AddMinutes(-12), null, now, 24860),
            new CodexTaskItem("demo-completed", "检查悬停页动画与圆角边缘", false, now.AddMinutes(-31), now.AddMinutes(-7), now.AddMinutes(-7), 11840)
        };
    }

    private void RenderSnapshot(UsageSnapshot snapshot)
    {
        var hasError = !string.IsNullOrWhiteSpace(snapshot.Error);
        ErrorCard.Visibility = hasError ? Visibility.Visible : Visibility.Collapsed;
        ErrorText.Text = snapshot.Error ?? string.Empty;
        ConnectionDot.Fill = hasError ? BrushFor(UsageColorScale.Red) : BrushFor(UsageColorScale.Green);
        ConnectionText.Text = hasError
            ? Lang("数据暂不可用", "Data unavailable")
            : snapshot.IsDemo
                ? Lang("演示模式 · 非真实额度", "Demo mode · sample data")
                : Lang("官方额度 · 实时连接", "Official quota · live");
        PlanText.Text = snapshot.PlanType.ToUpperInvariant();
        SourceText.Text = snapshot.IsDemo ? Lang("演示数据", "Demo data") : Lang("官方 app-server", "Official app-server");
        LastUpdatedText.Text = LocalizationService.IsEnglish
            ? $"Updated {snapshot.UpdatedAt.LocalDateTime:HH:mm:ss}"
            : $"更新于 {snapshot.UpdatedAt.LocalDateTime:HH:mm:ss}";

        if (snapshot.Primary is not null)
        {
            RenderWindow(snapshot.Primary, PrimaryCard, PrimaryLabel, PrimaryResetText, PrimaryRemainingText, PrimaryUsedText, PrimaryProgress);
        }
        else
        {
            PrimaryCard.Visibility = hasError ? Visibility.Collapsed : Visibility.Visible;
        }

        if (snapshot.Secondary is not null)
        {
            RenderWindow(snapshot.Secondary, SecondaryCard, SecondaryLabel, SecondaryResetText, SecondaryRemainingText, SecondaryUsedText, SecondaryProgress);
        }
        else
        {
            SecondaryCard.Visibility = Visibility.Collapsed;
        }

        var heroRemaining = hasError ? 0d : snapshot.MostConstrainedRemaining;
        var heroUsed = 100d - heroRemaining;
        var heroColor = UsageColorScale.GetColor(heroUsed);
        var remainingText = hasError ? "--%" : $"{heroRemaining:0}%";
        HeroRemainingText.Text = remainingText;
        OrbRemainingText.Text = remainingText;
        HeroStatusText.Text = hasError
            ? LocalizationService.T("L.ConnectionFailed")
            : LocalizationService.IsEnglish
                ? GetEnglishUsageLabel(heroUsed)
                : UsageColorScale.GetChineseLabel(heroUsed);
        HeroStatusText.Foreground = BrushFor(heroColor);
        HeroStatusDot.Fill = BrushFor(heroColor);
        HeroStatusPill.Background = BrushFor(ColorWithOpacity(heroColor, 0.18));

        RenderUsageSummary(snapshot);
        RenderPace(snapshot);
        _hoverWindow.Render(snapshot);
    }

    private static void RenderWindow(
        RateLimitWindow window,
        FrameworkElement card,
        System.Windows.Controls.TextBlock label,
        System.Windows.Controls.TextBlock reset,
        System.Windows.Controls.TextBlock remaining,
        System.Windows.Controls.TextBlock used,
        System.Windows.Controls.ProgressBar progress)
    {
        card.Visibility = Visibility.Visible;
        label.Text = window.WindowDurationMins == 300
            ? LocalizationService.T("L.FiveHour")
            : LocalizationService.T("L.Weekly");
        reset.Text = FormatReset(window.ResetsAt);
        remaining.Text = LocalizationService.IsEnglish
            ? $"{window.RemainingPercent:0}% left"
            : $"{window.RemainingPercent:0}% 剩余";
        used.Text = LocalizationService.IsEnglish
            ? $"Used {window.UsedPercent:0}%"
            : $"已用 {window.UsedPercent:0}%";
        progress.Value = window.RemainingPercent;
        var brush = BrushFor(UsageColorScale.GetColor(window.UsedPercent));
        progress.Foreground = brush;
        remaining.Foreground = brush;
    }

    private void RenderUsageSummary(UsageSnapshot snapshot)
    {
        var summary = snapshot.Summary;
        LifetimeTokensText.Text = summary?.LifetimeTokens is long lifetime
            ? LocalizationService.IsEnglish ? $"Total {CompactNumber(lifetime)}" : $"累计 {CompactNumber(lifetime)}"
            : Lang("暂无汇总", "No summary");
        PeakTokensText.Text = summary?.PeakDailyTokens is long peak ? CompactNumber(peak) : "--";
        StreakText.Text = summary?.CurrentStreakDays is int streak
            ? LocalizationService.IsEnglish ? $"{streak} days" : $"{streak} 天"
            : "--";
        LongestTurnText.Text = summary?.LongestRunningTurnSec is long seconds ? FormatDuration(seconds) : "--";

        var recent = snapshot.DailyUsage.OrderBy(item => item.Date).TakeLast(7).ToArray();
        ActivityCaption.Text = recent.Length == 0
            ? Lang("当前服务尚未返回每日 Token 桶", "No daily Token buckets returned")
            : LocalizationService.IsEnglish
                ? $"{recent.First().Date:MMM d} — {recent.Last().Date:MMM d}"
                : $"{recent.First().Date:M月d日} — {recent.Last().Date:M月d日}";
        RenderActivityLine(recent);
    }

    private void RenderPace(UsageSnapshot snapshot)
    {
        var values = snapshot.DailyUsage.OrderBy(item => item.Date).TakeLast(7).Select(item => (double)item.Tokens).ToArray();
        if (values.Length < 3)
        {
            PaceText.Text = LocalizationService.T("L.EstablishingBaseline");
            PaceText.Foreground = FindResource("MutedBrush") as Brush;
            return;
        }

        var current = values[^1];
        var baseline = values[..^1].Average();
        var ratio = baseline <= 0 ? 0 : current / baseline;
        var (text, color) = ratio switch
        {
            < 1.2 => (Lang("正常  ↘", "Normal  ↘"), UsageColorScale.Green),
            < 1.8 => (Lang("偏快  →", "Elevated  →"), UsageColorScale.Orange),
            _ => (Lang("很快  ↗", "High  ↗"), UsageColorScale.Red)
        };
        PaceText.Text = text;
        PaceText.Foreground = BrushFor(color);
    }

    private void RenderActivityLine(IReadOnlyList<DailyUsageBucket> buckets)
    {
        var width = Math.Max(ActivityCanvas.ActualWidth, 280d);
        const double height = 49d;
        var points = new PointCollection();
        if (buckets.Count == 0)
        {
            ActivityLine.Points = points;
            ActivityGlowLine.Points = points;
            return;
        }

        var max = Math.Max(1d, buckets.Max(item => (double)item.Tokens));
        for (var index = 0; index < buckets.Count; index++)
        {
            var x = buckets.Count == 1 ? width / 2d : index * width / (buckets.Count - 1d);
            var y = 56d - buckets[index].Tokens / max * height;
            points.Add(new Point(x, y));
        }
        ActivityLine.Points = points;
        ActivityGlowLine.Points = points;
    }

    private static string FormatReset(DateTimeOffset? resetAt)
    {
        if (!resetAt.HasValue)
            return Lang("重置时间未知", "Reset time unknown");
        var local = resetAt.Value.ToLocalTime();
        var remaining = local - DateTimeOffset.Now;
        if (remaining <= TimeSpan.Zero)
            return Lang("额度窗口正在重置", "Resetting now");
        if (remaining < TimeSpan.FromDays(1))
            return LocalizationService.IsEnglish
                ? $"Resets in {Math.Max(0, (int)remaining.TotalHours)}h {remaining.Minutes}m"
                : $"{Math.Max(0, (int)remaining.TotalHours)} 小时 {remaining.Minutes} 分后重置";
        return LocalizationService.IsEnglish
            ? $"Resets {local:MMM d HH:mm}"
            : $"{local:M月d日 HH:mm} 重置";
    }

    private static string CompactNumber(long number) => number switch
    {
        >= 1_000_000 => $"{number / 1_000_000d:0.0}M",
        >= 1_000 => $"{number / 1_000d:0.0}K",
        _ => number.ToString("N0")
    };

    private static string FormatDuration(long seconds)
    {
        var duration = TimeSpan.FromSeconds(seconds);
        return duration.TotalHours >= 1 ? $"{(int)duration.TotalHours}h {duration.Minutes}m" : $"{duration.Minutes}m";
    }

    private static string Lang(string chinese, string english) =>
        LocalizationService.IsEnglish ? english : chinese;

    private static string GetEnglishUsageLabel(double usedPercent) => usedPercent switch
    {
        < 60d => "AVAILABLE",
        < 85d => "WATCH",
        _ => "LIMITED"
    };

    private static SolidColorBrush BrushFor(Color color) => new(color);

    private static Color ColorWithOpacity(Color color, double opacity) =>
        Color.FromArgb((byte)Math.Clamp(opacity * 255, 0, 255), color.R, color.G, color.B);

    private void PositionInitialOrb()
    {
        var workArea = SystemParameters.WorkArea;
        Width = OrbWindowSize;
        Height = OrbWindowSize;
        Left = workArea.Right - OrbWindowSize - 24d;
        Top = workArea.Top + Math.Max(24d, (workArea.Height - OrbWindowSize) / 2d);
        SaveOrbPosition();
    }

    private void DockToRight()
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 20d;
        Top = _orbMode
            ? Math.Clamp(Top, workArea.Top + 16d, workArea.Bottom - Height - 16d)
            : Math.Clamp(Top, workArea.Top + 16d, workArea.Bottom - Height - 16d);

        if (_orbMode)
            SaveOrbPosition();
    }

    private void ToggleOrbMode()
    {
        if (_detailTransitioning)
            return;
        if (_orbMode)
        {
            _detailTransitioning = true;
            _hoverWindow.CollapseForDetail(() =>
            {
                if (!_orbMode)
                    return;
                _detailTransitioning = false;
                ExpandDetailFromOrb();
            });
        }
        else
            CollapseDetailToOrb();
    }

    private void ExpandDetailFromOrb()
    {
        _detailTransitioning = true;
        var version = ++_detailAnimationVersion;
        SaveOrbPosition();
        _hoverWindow.HideSmooth();

        var workArea = SystemParameters.WorkArea;
        var targetWidth = Math.Min(ExpandedWidth, workArea.Width - 24d);
        var targetHeight = Math.Min(ExpandedHeight, workArea.Height - 24d);
        var targetLeft = Math.Clamp(_orbLeft + OrbWindowSize - targetWidth, workArea.Left + 12d, workArea.Right - targetWidth - 12d);
        var targetTop = Math.Clamp(_orbTop - 24d, workArea.Top + 12d, workArea.Bottom - targetHeight - 12d);
        var originX = _orbLeft + OrbWindowSize / 2d - targetLeft;
        var originY = _orbTop + OrbWindowSize / 2d - targetTop;

        Width = targetWidth;
        Height = targetHeight;
        Left = targetLeft;
        Top = targetTop;
        _orbMode = false;
        DwmBackdrop.ApplyShapedBlur(this);
        DwmBackdrop.SetRoundedRegion(this, ExpandedCornerRadius, false);

        OrbPanel.Visibility = Visibility.Collapsed;
        FullPanel.Visibility = Visibility.Visible;
        FullPanel.Opacity = 0d;
        FullPanelScale.ScaleX = 0.985d;
        FullPanelScale.ScaleY = 0.985d;
        DetailMorphLayer.Visibility = Visibility.Visible;
        DetailMorphText.Text = OrbRemainingText.Text;
        DetailMorphSeed.Margin = new Thickness(originX - OrbWindowSize / 2d, originY - OrbWindowSize / 2d, 0d, 0d);
        DetailMorphSeed.Opacity = 1d;
        DetailMorphSurface.RenderTransformOrigin = new Point(
            Math.Clamp(originX / targetWidth, 0d, 1d),
            Math.Clamp(originY / targetHeight, 0d, 1d));
        DetailMorphSurface.Opacity = 0.14d;
        DetailMorphScale.ScaleX = OrbWindowSize / targetWidth;
        DetailMorphScale.ScaleY = OrbWindowSize / targetHeight;
        DetailMorphSkew.AngleY = 0d;

        var times = new[] { 0, 81, 178, 289, 422, 589, 778, 1000 };
        AnimateKeyframes(DetailMorphScale, ScaleTransform.ScaleXProperty,
            new[] { OrbWindowSize / targetWidth, 0.24d, 0.34d, 0.48d, 0.66d, 0.82d, 0.94d, 1d }, times);
        AnimateKeyframes(DetailMorphScale, ScaleTransform.ScaleYProperty,
            new[] { OrbWindowSize / targetHeight, 0.18d, 0.28d, 0.42d, 0.60d, 0.78d, 0.92d, 1d }, times,
            (_, _) => CompleteDetailExpansion(version));
        AnimateKeyframes(DetailMorphSurface, UIElement.OpacityProperty,
            new[] { 0.14d, 0.34d, 0.66d, 0.90d, 1d, 0.86d, 0.42d, 0d }, times);
        AnimateKeyframes(DetailMorphSkew, SkewTransform.AngleYProperty,
            new[] { 0d, -0.8d, -1.4d, -0.7d, 0d }, new[] { 0, 204, 426, 722, 1000 });
        AnimateKeyframes(DetailMorphSeed, UIElement.OpacityProperty,
            new[] { 1d, 1d, 0.72d, 0.22d, 0d }, new[] { 0, 104, 207, 315, 419 });
        AnimateKeyframes(FullPanel, UIElement.OpacityProperty,
            new[] { 0d, 0d, 0.12d, 0.48d, 0.82d, 1d }, new[] { 0, 536, 636, 768, 893, 1000 });
        AnimateKeyframes(FullPanelScale, ScaleTransform.ScaleXProperty,
            new[] { 0.985d, 0.985d, 0.992d, 1d }, new[] { 0, 589, 804, 1000 });
        AnimateKeyframes(FullPanelScale, ScaleTransform.ScaleYProperty,
            new[] { 0.985d, 0.985d, 0.992d, 1d }, new[] { 0, 589, 804, 1000 });

    }

    private void CompleteDetailExpansion(int version)
    {
        if (version != _detailAnimationVersion)
            return;
        ClearDetailAnimations();
        DetailMorphLayer.Visibility = Visibility.Collapsed;
        DetailMorphSurface.Opacity = 0d;
        DetailMorphSeed.Opacity = 0d;
        FullPanel.Opacity = 1d;
        FullPanelScale.ScaleX = 1d;
        FullPanelScale.ScaleY = 1d;
        DwmBackdrop.Apply(this);
        DwmBackdrop.SetRoundedRegion(this, ExpandedCornerRadius, false);
        _detailTransitioning = false;
        Activate();
    }

    private void CollapseDetailToOrb()
    {
        _detailTransitioning = true;
        var version = ++_detailAnimationVersion;
        _hoverWindow.HideSmooth();
        var originX = _orbLeft + OrbWindowSize / 2d - Left;
        var originY = _orbTop + OrbWindowSize / 2d - Top;
        var startScaleX = OrbWindowSize / Width;
        var startScaleY = OrbWindowSize / Height;

        DetailMorphLayer.Visibility = Visibility.Visible;
        DetailMorphSurface.RenderTransformOrigin = new Point(
            Math.Clamp(originX / Width, 0d, 1d),
            Math.Clamp(originY / Height, 0d, 1d));
        DetailMorphSurface.Opacity = 0d;
        DetailMorphScale.ScaleX = 1d;
        DetailMorphScale.ScaleY = 1d;
        DetailMorphSkew.AngleY = 0d;
        DetailMorphText.Text = OrbRemainingText.Text;
        DetailMorphSeed.Margin = new Thickness(originX - OrbWindowSize / 2d, originY - OrbWindowSize / 2d, 0d, 0d);
        DetailMorphSeed.Opacity = 0d;

        var times = new[] { 0, 96, 208, 342, 492, 662, 827, 1000 };
        AnimateKeyframes(DetailMorphScale, ScaleTransform.ScaleXProperty,
            new[] { 1d, 0.94d, 0.82d, 0.66d, 0.48d, 0.34d, 0.24d, startScaleX }, times);
        AnimateKeyframes(DetailMorphScale, ScaleTransform.ScaleYProperty,
            new[] { 1d, 0.92d, 0.78d, 0.60d, 0.42d, 0.28d, 0.18d, startScaleY }, times,
            (_, _) => CompleteDetailCollapse(version));
        AnimateKeyframes(DetailMorphSurface, UIElement.OpacityProperty,
            new[] { 0d, 0.42d, 0.84d, 1d, 1d, 0.92d, 0.66d, 0.18d }, times);
        AnimateKeyframes(DetailMorphSkew, SkewTransform.AngleYProperty,
            new[] { 0d, -0.8d, -1.35d, -0.6d, 0d }, new[] { 0, 288, 538, 808, 1000 });
        AnimateKeyframes(DetailMorphSeed, UIElement.OpacityProperty,
            new[] { 0d, 0d, 0.24d, 0.68d, 1d }, new[] { 0, 615, 762, 888, 1000 });
        AnimateKeyframes(FullPanel, UIElement.OpacityProperty,
            new[] { FullPanel.Opacity, 0.82d, 0.48d, 0.12d, 0d }, new[] { 0, 115, 242, 377, 469 });
        AnimateKeyframes(FullPanelScale, ScaleTransform.ScaleXProperty,
            new[] { 1d, 0.994d, 0.985d }, new[] { 0, 231, 469 });
        AnimateKeyframes(FullPanelScale, ScaleTransform.ScaleYProperty,
            new[] { 1d, 0.994d, 0.985d }, new[] { 0, 231, 469 });

        var handoff = new DoubleAnimation(0d, 0d, new Duration(TimeSpan.FromMilliseconds(235)));
        Timeline.SetDesiredFrameRate(handoff, 120);
        handoff.Completed += (_, _) =>
        {
            if (version != _detailAnimationVersion)
                return;
            DwmBackdrop.ApplyShapedBlur(this, ExpandedCornerRadius);
            DwmBackdrop.SetRoundedRegion(this, ExpandedCornerRadius, false);
        };
        DetailMorphScale.BeginAnimation(ScaleTransform.CenterYProperty, handoff);
    }

    private void CompleteDetailCollapse(int version)
    {
        if (version != _detailAnimationVersion)
            return;
        ClearDetailAnimations();
        FullPanel.Visibility = Visibility.Collapsed;
        DetailMorphLayer.Visibility = Visibility.Collapsed;
        OrbPanel.Visibility = Visibility.Visible;
        OrbPanel.Opacity = 1d;
        OrbMaterialLayer.BeginAnimation(UIElement.OpacityProperty, null);
        OrbMaterialScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        OrbMaterialScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        OrbMaterialLayer.Opacity = 1d;
        OrbMaterialScale.ScaleX = 1d;
        OrbMaterialScale.ScaleY = 1d;
        Width = OrbWindowSize;
        Height = OrbWindowSize;
        Left = _orbLeft;
        Top = _orbTop;
        _orbMode = true;
        DwmBackdrop.ApplyShapedBlur(this);
        DwmBackdrop.SetRoundedRegion(this, OrbCornerRadius, false);
        _detailTransitioning = false;
    }

    private void SaveOrbPosition()
    {
        _orbLeft = Left;
        _orbTop = Top;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            DockToRight();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void OrbSurface_MouseEnter(object sender, MouseEventArgs e)
    {
        AnimateHighlightStrength(OrbHighlightCenter, 0x12, OrbHighlightMid, 0x05);
        if (_orbMode)
            _hoverWindow.ShowNextTo(this);
    }

    private void OrbSurface_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoverWindow.HideSmooth();
        AnimateHighlightHome(OrbHighlightBrush, new Point(0.2d, 0.12d));
        AnimateHighlightStrength(OrbHighlightCenter, 0x08, OrbHighlightMid, 0x03);
    }

    private void OrbSurface_MouseMove(object sender, MouseEventArgs e)
    {
        UpdatePointerHighlight(OrbHighlightBrush, e.GetPosition(OrbSurface), OrbSurface.RenderSize, 0.24d, 0.2d);
        if (!_orbDragArmed || _orbDragging || e.LeftButton != MouseButtonState.Pressed)
            return;

        var current = PointToScreen(e.GetPosition(this));
        var movedHorizontally = Math.Abs(current.X - _orbPressScreenPoint.X) >= SystemParameters.MinimumHorizontalDragDistance;
        var movedVertically = Math.Abs(current.Y - _orbPressScreenPoint.Y) >= SystemParameters.MinimumVerticalDragDistance;
        if (!movedHorizontally && !movedVertically)
            return;

        _orbDragArmed = false;
        _orbDragging = true;
        _hoverWindow.HideSmooth();
        try
        {
            DragMove();
            ClampOrbToWorkArea();
            SaveOrbPosition();
        }
        catch (InvalidOperationException)
        {
            // The button can be released between the threshold check and Windows taking over.
        }
        finally
        {
            _orbDragging = false;
        }
    }

    private void AnimateOrbMaterialMerge(bool merged)
    {
        if (merged)
            DwmBackdrop.DisableShapedBlur(this);
        else if (_orbMode)
            DwmBackdrop.ApplyShapedBlur(this);

        var startOpacity = OrbMaterialLayer.Opacity;
        var startScale = OrbMaterialScale.ScaleX;
        if (merged)
        {
            AnimateKeyframes(OrbMaterialLayer, UIElement.OpacityProperty,
                new[] { startOpacity, 0.90d, 0.65d, 0.32d, 0.10d, 0d }, new[] { 0, 146, 317, 537, 780, 1000 });
            AnimateKeyframes(OrbMaterialScale, ScaleTransform.ScaleXProperty,
                new[] { startScale, 1.012d, 1.028d, 1.045d, 1.06d }, new[] { 0, 195, 427, 695, 1000 });
            AnimateKeyframes(OrbMaterialScale, ScaleTransform.ScaleYProperty,
                new[] { OrbMaterialScale.ScaleY, 1.012d, 1.028d, 1.045d, 1.06d }, new[] { 0, 195, 427, 695, 1000 });
        }
        else
        {
            AnimateKeyframes(OrbMaterialLayer, UIElement.OpacityProperty,
                new[] { startOpacity, 0.18d, 0.48d, 0.78d, 1d }, new[] { 0, 206, 426, 691, 1000 });
            AnimateKeyframes(OrbMaterialScale, ScaleTransform.ScaleXProperty,
                new[] { startScale, 1.045d, 1.025d, 1.01d, 1d }, new[] { 0, 206, 441, 721, 1000 });
            AnimateKeyframes(OrbMaterialScale, ScaleTransform.ScaleYProperty,
                new[] { OrbMaterialScale.ScaleY, 1.045d, 1.025d, 1.01d, 1d }, new[] { 0, 206, 441, 721, 1000 });
        }
    }

    private void HeroGlass_MouseEnter(object sender, MouseEventArgs e)
    {
        AnimateHighlightStrength(HeroHighlightCenter, 0x12, HeroHighlightMid, 0x05);
    }

    private void HeroGlass_MouseMove(object sender, MouseEventArgs e)
    {
        UpdatePointerHighlight(HeroHighlightBrush, e.GetPosition(HeroGlass), HeroGlass.RenderSize, 0.28d, 0.18d);
    }

    private void HeroGlass_MouseLeave(object sender, MouseEventArgs e)
    {
        AnimateHighlightHome(HeroHighlightBrush, new Point(0.2d, 0.1d));
        AnimateHighlightStrength(HeroHighlightCenter, 0x08, HeroHighlightMid, 0x03);
    }

    private void OrbSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount >= 2)
        {
            _orbDragArmed = false;
            ToggleOrbMode();
            e.Handled = true;
            return;
        }

        if (e.ButtonState != MouseButtonState.Pressed)
            return;

        _orbPressScreenPoint = PointToScreen(e.GetPosition(this));
        _orbDragArmed = true;
        e.Handled = true;
    }

    private void OrbSurface_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _orbDragArmed = false;
    }

    private void ClampOrbToWorkArea()
    {
        var workArea = SystemParameters.WorkArea;
        Left = Math.Clamp(Left, workArea.Left + 8d, workArea.Right - Width - 8d);
        Top = Math.Clamp(Top, workArea.Top + 8d, workArea.Bottom - Height - 8d);
    }

    private void AnimateFocusState(bool active)
    {
        AnimateOpacity(FocusVisualLayer, active ? 1d : 0.52d, TimeSpan.FromMilliseconds(220));
        AnimateOpacity(FullEnvironmentLayer, active ? 1d : 0.62d, TimeSpan.FromMilliseconds(220));
    }

    private static void UpdatePointerHighlight(
        RadialGradientBrush brush,
        Point pointer,
        Size size,
        double horizontalTravel,
        double verticalTravel)
    {
        if (size.Width <= 0d || size.Height <= 0d)
            return;

        var x = Math.Clamp(pointer.X / size.Width, 0d, 1d);
        var y = Math.Clamp(pointer.Y / size.Height, 0d, 1d);
        var center = new Point(0.14d + x * horizontalTravel, 0.07d + y * verticalTravel);
        brush.BeginAnimation(RadialGradientBrush.CenterProperty, null);
        brush.BeginAnimation(RadialGradientBrush.GradientOriginProperty, null);
        brush.Center = center;
        brush.GradientOrigin = center;
    }

    private static void AnimateHighlightHome(RadialGradientBrush brush, Point home)
    {
        var duration = new Duration(TimeSpan.FromMilliseconds(220));
        brush.BeginAnimation(RadialGradientBrush.CenterProperty, new PointAnimation(home, duration)
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
        brush.BeginAnimation(RadialGradientBrush.GradientOriginProperty, new PointAnimation(home, duration)
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private static void AnimateHighlightStrength(
        GradientStop center,
        byte centerAlpha,
        GradientStop mid,
        byte midAlpha)
    {
        var duration = new Duration(TimeSpan.FromMilliseconds(220));
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        center.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(
            Color.FromArgb(centerAlpha, 255, 255, 255), duration) { EasingFunction = ease });
        mid.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(
            Color.FromArgb(midAlpha, 255, 255, 255), duration) { EasingFunction = ease });
    }

    private static void AnimatePanelIn(FrameworkElement element, double fromScale)
    {
        var scale = new ScaleTransform(fromScale, fromScale);
        element.RenderTransformOrigin = new Point(0.5d, 0.5d);
        element.RenderTransform = scale;
        var duration = new Duration(TimeSpan.FromMilliseconds(220));
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0d, 1d, duration) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(fromScale, 1d, duration) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(fromScale, 1d, duration) { EasingFunction = ease });
    }

    private static void AnimateKeyframes(
        DependencyObject target,
        DependencyProperty property,
        IReadOnlyList<double> values,
        IReadOnlyList<int> times,
        EventHandler? completed = null)
    {
        var animation = new DoubleAnimationUsingKeyFrames();
        for (var index = 0; index < values.Count; index++)
        {
            var spline = index == 0
                ? new KeySpline(0d, 0d, 1d, 1d)
                : index == values.Count - 1
                    ? new KeySpline(0.22d, 0.78d, 0.24d, 1d)
                    : new KeySpline(0.24d, 0.72d, 0.30d, 1d);
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(
                values[index],
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(times[index] * 0.5d)),
                spline));
        }
        if (completed is not null)
            animation.Completed += completed;
        Timeline.SetDesiredFrameRate(animation, 120);
        if (target is UIElement element)
            element.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        else if (target is Animatable animatable)
            animatable.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private void ClearDetailAnimations()
    {
        DetailMorphScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        DetailMorphScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        DetailMorphScale.BeginAnimation(ScaleTransform.CenterXProperty, null);
        DetailMorphScale.BeginAnimation(ScaleTransform.CenterYProperty, null);
        DetailMorphSkew.BeginAnimation(SkewTransform.AngleYProperty, null);
        DetailMorphSurface.BeginAnimation(UIElement.OpacityProperty, null);
        DetailMorphSeed.BeginAnimation(UIElement.OpacityProperty, null);
        FullPanel.BeginAnimation(UIElement.OpacityProperty, null);
        FullPanelScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        FullPanelScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    private static void AnimateOpacity(UIElement element, double target, TimeSpan time)
    {
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(target, new Duration(time))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

#if DEBUG
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr windowHandle, int id, uint modifiers, uint virtualKey);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr windowHandle, int id);

    private void DebugThreadMessage(ref MSG message, ref bool handled)
    {
        if (message.message == WmHotKey && message.wParam.ToInt32() == GlassDebugHotKeyId)
        {
            GlassDiagnostics.Log("WM_HOTKEY Ctrl+Shift+G received");
            ToggleGlassDebugPanel();
            handled = true;
        }
    }

    private void ToggleGlassDebugPanel()
    {
        try
        {
            if (_glassDebugWindow is { IsVisible: true })
            {
                _glassDebugWindow.Hide();
                return;
            }

            if (_glassDebugWindow is null)
            {
                _glassDebugWindow = new GlassDebugWindow(_glassDebugSettings, () => ApplyDebugGlassSettings(_glassDebugSettings));
                _glassDebugWindow.Closed += (_, _) => _glassDebugWindow = null;
            }
            _glassDebugWindow.Show();
            _glassDebugWindow.Activate();
            GlassDiagnostics.Log($"Debug panel opened. Log={GlassDiagnostics.LogPath}");
        }
        catch (Exception error)
        {
            GlassDiagnostics.Log($"Debug panel failed: {error}");
        }
    }

    private void ApplyDebugGlassSettings(GlassDebugSettings settings)
    {
        var light = GlassTheme.IsLightMode;
        var windowTint = light ? Color.FromRgb(232, 243, 246) : Color.FromRgb(20, 46, 60);
        var cardTint = light ? Color.FromRgb(238, 246, 248) : Color.FromRgb(20, 48, 61);
        WindowTintLayer.Background = TintBrush(windowTint, settings.WindowTintAlpha);
        var cardBrush = TintBrush(cardTint, settings.CardTintAlpha);
        HeroGlass.Background = cardBrush;
        QuotaGlass.Background = cardBrush.Clone();
        ActivityGlass.Background = cardBrush.Clone();

        var edge = TintBrush(Colors.White, settings.BorderAlpha);
        WindowEdgeLayer.BorderBrush = edge;
        HeroGlass.BorderBrush = edge.Clone();
        QuotaGlass.BorderBrush = edge.Clone();
        ActivityGlass.BorderBrush = edge.Clone();
        OrbEdge.Stroke = edge.Clone();

        WindowTopSpecular.Opacity = Math.Clamp(settings.SpecularAlpha / 0.13d, 0d, 1.4d);
        HeroTopSpecular.Opacity = Math.Clamp(settings.SpecularAlpha / 0.13d, 0d, 1.4d);
        WindowBottomShadow.Background = TintBrush(Color.FromRgb(3, 15, 21), settings.BottomShadowAlpha);
        FullEnvironmentLayer.Opacity = Math.Clamp(settings.AmbientAlpha / 0.035d, 0d, 2d);
        OrbAmbientMint.Opacity = Math.Clamp(settings.AmbientAlpha / 0.035d * 0.58d, 0d, 1d);
        NoiseLayer.Opacity = settings.NoiseOpacity;
        OrbNoiseLayer.Opacity = settings.NoiseOpacity;

        var pointerAlpha = (byte)Math.Clamp(Math.Round(settings.PointerSpecularAlpha * 255d), 0d, 255d);
        HeroHighlightCenter.BeginAnimation(GradientStop.ColorProperty, null);
        OrbHighlightCenter.BeginAnimation(GradientStop.ColorProperty, null);
        HeroHighlightCenter.Color = Color.FromArgb(pointerAlpha, 255, 255, 255);
        OrbHighlightCenter.Color = Color.FromArgb(pointerAlpha, 255, 255, 255);

        ApplyCompactDebugMode(settings.BackdropOnly ? CompactGlassDebugMode.BackdropOnly : settings.CompactMode);
        if (settings.BackdropOnly)
        {
            WindowTintLayer.Opacity = 0d;
            HeroGlass.Background = Brushes.Transparent;
            QuotaGlass.Background = Brushes.Transparent;
            ActivityGlass.Background = Brushes.Transparent;
            FullEnvironmentLayer.Opacity = 0d;
            FocusVisualLayer.Opacity = 0d;
            NoiseLayer.Opacity = 0d;
        }
        else
        {
            WindowTintLayer.Opacity = 1d;
            FocusVisualLayer.Opacity = IsActive ? 1d : 0.52d;
        }

        DwmBackdrop.ReapplyDebugAcrylic(this, (byte)Math.Clamp(Math.Round(settings.AcrylicTintAlpha * 255d), 0d, 255d), settings.AcrylicOpacity);
        _hoverWindow.ApplyDebugSettings(settings);
        GlassDiagnostics.Log($"Debug values applied: {System.Text.Json.JsonSerializer.Serialize(settings.ToValues())}");
    }

    private void ApplyCompactDebugMode(CompactGlassDebugMode mode)
    {
        var tintVisible = mode is not CompactGlassDebugMode.BackdropOnly;
        var edgesVisible = mode is CompactGlassDebugMode.BackdropPlusTintAndEdges or CompactGlassDebugMode.FullGlass;
        var fullVisible = mode is CompactGlassDebugMode.FullGlass;
        OrbSurface.Background = tintVisible ? FindResource("GlassOrbTint") as Brush : Brushes.Transparent;
        OrbEdge.Visibility = edgesVisible ? Visibility.Visible : Visibility.Collapsed;
        OrbAmbientMint.Visibility = fullVisible ? Visibility.Visible : Visibility.Collapsed;
        OrbPointerLayer.Visibility = fullVisible ? Visibility.Visible : Visibility.Collapsed;
        OrbNoiseLayer.Visibility = fullVisible ? Visibility.Visible : Visibility.Collapsed;
    }

    private static SolidColorBrush TintBrush(Color color, double alpha) => new(Color.FromArgb(
        (byte)Math.Clamp(Math.Round(alpha * 255d), 0d, 255d), color.R, color.G, color.B));
#endif

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await RefreshUsageAsync();
    private void DockButton_Click(object sender, RoutedEventArgs e) => DockToRight();
    private void CompactButton_Click(object sender, RoutedEventArgs e) => ToggleOrbMode();
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    private void ExitMenuItem_Click(object sender, RoutedEventArgs e) => Close();
    private void OpenDetailsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_orbMode && !_detailTransitioning)
            ToggleOrbMode();
    }

    private void ChineseLanguageMenuItem_Click(object sender, RoutedEventArgs e) => SetLanguage(AppLanguage.Chinese);
    private void EnglishLanguageMenuItem_Click(object sender, RoutedEventArgs e) => SetLanguage(AppLanguage.English);

    private void SetLanguage(AppLanguage language)
    {
        LocalizationService.SetLanguage(language);
        UpdateLanguageChecks();
        if (_snapshot is not null)
            RenderSnapshot(_snapshot);
        RenderTasks(_taskItems);
        _hoverWindow.ApplyLanguage();
        if (!_refreshing)
            RefreshButton.Content = LocalizationService.T("L.Refresh");
    }

    private void UpdateLanguageChecks()
    {
        ChineseLanguageMenuItem.IsChecked = LocalizationService.Current == AppLanguage.Chinese;
        EnglishLanguageMenuItem.IsChecked = LocalizationService.Current == AppLanguage.English;
    }

    private void PinButton_Click(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        PinButton.Opacity = Topmost ? 1d : 0.45d;
    }

    private void DashboardButton_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://chatgpt.com/codex/settings/usage") { UseShellExecute = true });
    }

    private void TaskRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2 || sender is not FrameworkElement { DataContext: CodexTaskItem task })
            return;

        if (!_demoMode)
            OpenCodexTask(task.ThreadId);
        e.Handled = true;
    }

    private void HideTaskMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.MenuItem { CommandParameter: CodexTaskItem task })
            return;
        _taskPreferences.Hide(task.ThreadId);
        RenderTasks(_taskItems);
    }

    private static void OpenCodexTask(string threadId)
    {
        Process.Start(new ProcessStartInfo($"codex://threads/{Uri.EscapeDataString(threadId)}")
        {
            UseShellExecute = true
        });
    }

    private void ActivityCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_snapshot is not null)
            RenderActivityLine(_snapshot.DailyUsage.OrderBy(item => item.Date).TakeLast(7).ToArray());
    }
}
