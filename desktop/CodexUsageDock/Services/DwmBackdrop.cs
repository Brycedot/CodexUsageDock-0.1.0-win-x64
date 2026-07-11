using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CodexUsageDock.Services;

internal static class DwmBackdrop
{
    private const int WindowCompositionAttributeAccentPolicy = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmWindowCornerPreferenceDoNotRound = 1;
    private const int DwmWindowCornerPreferenceRound = 2;
    private const int DwmSystemBackdropTypeNone = 1;
    private const int DwmSystemBackdropTypeTransientWindow = 3;
    private const int AccentEnableAcrylicBlurBehind = 4;
    private const uint DwmBlurBehindEnable = 0x00000001;
    private const uint DwmBlurBehindRegion = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DwmBlurBehind
    {
        public uint Flags;
        public int Enable;
        public IntPtr BlurRegion;
        public int TransitionOnMaximized;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr windowHandle, ref Margins margins);

    [DllImport("dwmapi.dll")]
    private static extern int DwmIsCompositionEnabled(out bool enabled);

    [DllImport("dwmapi.dll")]
    private static extern int DwmEnableBlurBehindWindow(IntPtr windowHandle, ref DwmBlurBehind blurBehind);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr windowHandle, int attribute, ref int value, int valueSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowCompositionAttribute(IntPtr windowHandle, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr windowHandle, out NativeRect rect);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateEllipticRgn(int left, int top, int right, int bottom);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr windowHandle, IntPtr regionHandle, bool redraw);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr objectHandle);

    public static bool Apply(Window window, bool extendFrame = true, bool useSystemCorners = true)
    {
        var handle = new WindowInteropHelper(window).Handle;
        GlassDiagnostics.Log($"SourceInitialized apply: window={window.GetType().Name}, hwnd=0x{handle.ToInt64():X}, created={handle != IntPtr.Zero}");
        if (handle == IntPtr.Zero)
            return false;

        var compositionResult = DwmIsCompositionEnabled(out var compositionEnabled);
        GlassDiagnostics.Log($"Windows={Environment.OSVersion.VersionString}, DWM composition={compositionEnabled}, result=0x{compositionResult:X8}");

        if (HwndSource.FromHwnd(handle) is { CompositionTarget: not null } source)
            source.CompositionTarget.BackgroundColor = Colors.Transparent;

        // Shaped compact windows use DwmEnableBlurBehindWindow with an HRGN.
        // Explicitly disable that legacy region before handing the HWND back to full-window Acrylic.
        var disabledBlur = new DwmBlurBehind
        {
            Flags = DwmBlurBehindEnable,
            Enable = 0,
            BlurRegion = IntPtr.Zero,
            TransitionOnMaximized = 0
        };
        _ = DwmEnableBlurBehindWindow(handle, ref disabledBlur);

        if (extendFrame)
        {
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            var frameResult = DwmExtendFrameIntoClientArea(handle, ref margins);
            GlassDiagnostics.Log($"DwmExtendFrameIntoClientArea result=0x{frameResult:X8}");
        }
        else
        {
            GlassDiagnostics.Log("DwmExtendFrameIntoClientArea skipped for shaped compact window");
        }

        var darkMode = GlassTheme.IsLightMode ? 0 : 1;
        var themeResult = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

        // 自定义 HRGN 轮廓不能再让 Windows 11 按 HWND 外接矩形生成系统圆角。
        var cornerPreference = useSystemCorners ? DwmWindowCornerPreferenceRound : DwmWindowCornerPreferenceDoNotRound;
        var cornerResult = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref cornerPreference, sizeof(int));
        GlassDiagnostics.Log($"Theme light={GlassTheme.IsLightMode}, immersiveDark={darkMode}, themeResult=0x{themeResult:X8}, corner={cornerPreference}, cornerResult=0x{cornerResult:X8}");

        // 先关闭系统固定深色调的 TransientWindow 材质，再使用非分层 Acrylic。
        // 这样仍由 DWM 模糊真实背景，但可以把着色层降到很低，避免发黑发灰。
        var backdropType = DwmSystemBackdropTypeNone;
        var backdropResult = DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref backdropType, sizeof(int));
        GlassDiagnostics.Log($"DWM backdrop type={backdropType} (None before custom Acrylic), result=0x{backdropResult:X8}");

        var tint = GlassTheme.IsLightMode ? Color.FromRgb(150, 172, 184) : Color.FromRgb(13, 43, 57);
        var tintAlpha = GlassTheme.IsLightMode ? (byte)0x0D : (byte)0x18;
        var acrylicApplied = TryApplyAcrylic(handle, tint, tintAlpha, out var accentResult, out var win32Error, out var gradientColor);
        GlassDiagnostics.Log($"SetWindowCompositionAttribute success={acrylicApplied}, return={accentResult}, win32Error={win32Error}, AccentState={AccentEnableAcrylicBlurBehind}, GradientColor=0x{gradientColor:X8}, alpha={tintAlpha / 255d:0.000}");
        if (acrylicApplied)
            return true;

        // 极少数禁用旧合成接口的系统使用官方 Windows 11 Acrylic 回退。
        backdropType = DwmSystemBackdropTypeTransientWindow;
        var fallbackResult = DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref backdropType, sizeof(int));
        GlassDiagnostics.Log($"Acrylic fallback backdrop type={backdropType}, result=0x{fallbackResult:X8}");
        return fallbackResult == 0;
    }

    public static bool ApplyShapedBlur(Window window, double? cornerRadius = null)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !GetClientRect(handle, out var rect))
            return false;

        if (HwndSource.FromHwnd(handle) is { CompositionTarget: not null } source)
            source.CompositionTarget.BackgroundColor = Colors.Transparent;

        DisableAccent(handle);
        var backdropType = DwmSystemBackdropTypeNone;
        _ = DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref backdropType, sizeof(int));
        var margins = new Margins();
        _ = DwmExtendFrameIntoClientArea(handle, ref margins);
        var cornerPreference = DwmWindowCornerPreferenceDoNotRound;
        _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref cornerPreference, sizeof(int));
        return SetShapedBlurRegion(window, cornerRadius ?? Math.Min(window.Width, window.Height) / 2d, true);
    }

    public static void DisableShapedBlur(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;
        var disabledBlur = new DwmBlurBehind
        {
            Flags = DwmBlurBehindEnable,
            Enable = 0,
            BlurRegion = IntPtr.Zero,
            TransitionOnMaximized = 0
        };
        _ = DwmEnableBlurBehindWindow(handle, ref disabledBlur);
    }

    public static bool SetShapedBlurRegion(Window window, double cornerRadius, bool log = false)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !GetClientRect(handle, out var rect))
            return false;

        var dpi = VisualTreeHelper.GetDpi(window);
        var diameterX = Math.Max(2, (int)Math.Round(cornerRadius * 2d * dpi.DpiScaleX));
        var diameterY = Math.Max(2, (int)Math.Round(cornerRadius * 2d * dpi.DpiScaleY));
        var isCircle = Math.Abs(rect.Right - rect.Bottom) <= 1 && diameterX >= rect.Right - 1 && diameterY >= rect.Bottom - 1;
        var region = isCircle
            ? CreateEllipticRgn(0, 0, rect.Right + 1, rect.Bottom + 1)
            : CreateRoundRectRgn(0, 0, rect.Right + 1, rect.Bottom + 1, diameterX, diameterY);
        if (region == IntPtr.Zero)
            return false;

        try
        {
            var blur = new DwmBlurBehind
            {
                Flags = DwmBlurBehindEnable | DwmBlurBehindRegion,
                Enable = 1,
                BlurRegion = region,
                TransitionOnMaximized = 0
            };
            var result = DwmEnableBlurBehindWindow(handle, ref blur);
            if (log)
                GlassDiagnostics.Log($"DwmEnableBlurBehindWindow client={rect.Right}x{rect.Bottom}, radius={cornerRadius:0.##}, circle={isCircle}, result=0x{result:X8}, hwnd=0x{handle.ToInt64():X}");
            return result == 0;
        }
        finally
        {
            _ = DeleteObject(region);
        }
    }

    private static void DisableAccent(IntPtr handle)
    {
        var policy = new AccentPolicy();
        var size = Marshal.SizeOf<AccentPolicy>();
        var pointer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, pointer, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WindowCompositionAttributeAccentPolicy,
                Data = pointer,
                SizeOfData = size
            };
            _ = SetWindowCompositionAttribute(handle, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }

#if DEBUG
    public static bool ReapplyDebugAcrylic(Window window, byte tintAlpha, double acrylicOpacity)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return false;
        var effectiveAlpha = (byte)Math.Clamp(Math.Round(tintAlpha * acrylicOpacity), 0d, 255d);
        var tint = GlassTheme.IsLightMode ? Color.FromRgb(150, 172, 184) : Color.FromRgb(13, 43, 57);
        var success = TryApplyAcrylic(handle, tint, effectiveAlpha, out var result, out var error, out var gradient);
        GlassDiagnostics.Log($"Debug Acrylic reapply success={success}, return={result}, error={error}, GradientColor=0x{gradient:X8}, effectiveAlpha={effectiveAlpha}");
        return success;
    }
#endif

    public static void SetRoundedRegion(Window window, double cornerRadius, bool log = true)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !GetClientRect(handle, out var rect))
            return;

        var dpi = VisualTreeHelper.GetDpi(window);
        var diameterX = Math.Max(2, (int)Math.Round(cornerRadius * 2d * dpi.DpiScaleX));
        var diameterY = Math.Max(2, (int)Math.Round(cornerRadius * 2d * dpi.DpiScaleY));
        var isCircle = Math.Abs(rect.Right - rect.Bottom) <= 1 &&
                       diameterX >= rect.Right - 1 &&
                       diameterY >= rect.Bottom - 1;
        var region = isCircle
            ? CreateEllipticRgn(0, 0, rect.Right + 1, rect.Bottom + 1)
            : CreateRoundRectRgn(0, 0, rect.Right + 1, rect.Bottom + 1, diameterX, diameterY);
        if (region == IntPtr.Zero)
            return;

        // 成功后区域句柄归系统所有；失败时必须由当前进程释放。
        var result = SetWindowRgn(handle, region, true);
        if (log)
            GlassDiagnostics.Log($"Rounded region radius={cornerRadius:0.##}, client={rect.Right}x{rect.Bottom}, dpi={dpi.DpiScaleX:0.##}x{dpi.DpiScaleY:0.##}, ellipse={diameterX}x{diameterY}, circle={isCircle}, result={result}, hwnd=0x{handle.ToInt64():X}");
        if (result == 0)
            _ = DeleteObject(region);
    }

    public static void ClearRoundedRegion(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
            _ = SetWindowRgn(handle, IntPtr.Zero, true);
    }

    private static bool TryApplyAcrylic(
        IntPtr windowHandle,
        Color tint,
        byte opacity,
        out int nativeResult,
        out int win32Error,
        out uint gradientColor)
    {
        gradientColor = (uint)opacity << 24 | (uint)tint.B << 16 | (uint)tint.G << 8 | tint.R;
        var policy = new AccentPolicy
        {
            AccentState = AccentEnableAcrylicBlurBehind,
            AccentFlags = 2,
            GradientColor = unchecked((int)gradientColor),
            AnimationId = 0
        };

        var size = Marshal.SizeOf<AccentPolicy>();
        var pointer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, pointer, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WindowCompositionAttributeAccentPolicy,
                Data = pointer,
                SizeOfData = size
            };
            nativeResult = SetWindowCompositionAttribute(windowHandle, ref data);
            win32Error = Marshal.GetLastWin32Error();
            return nativeResult != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }
}
