using Microsoft.Win32;
using System.Windows;
using System.Windows.Media;

namespace CodexUsageDock.Services;

internal static class GlassTheme
{
    public static bool IsLightMode { get; private set; }

    public static void Initialize(ResourceDictionary resources)
    {
        IsLightMode = ReadWindowsLightMode();
        if (!IsLightMode)
            return;

        SetBrush(resources, "BackgroundBrush", "#DDECF0");
        SetBrush(resources, "TextBrush", "#172A34");
        SetBrush(resources, "MutedBrush", "#596F79");
        SetBrush(resources, "GreenBrush", "#248A70");
        SetBrush(resources, "OrangeBrush", "#A56E25");
        SetBrush(resources, "RedBrush", "#B54D5A");
        SetBrush(resources, "BlueBrush", "#397E9B");

        SetBrush(resources, "GlassBaseTint", "#0CE6F0F3");
        SetBrush(resources, "GlassSurfaceClear", "#06E6F0F3");
        SetBrush(resources, "GlassSurfaceRegular", "#0AE8F1F4");
        SetBrush(resources, "GlassSurfaceDense", "#C8F1F6F7");
        SetBrush(resources, "GlassEdgeLight", "#0CFFFFFF");
        SetBrush(resources, "GlassEdgeDark", "#0C0B3039");
        SetBrush(resources, "GlassHighlight", "#18FFFFFF");
        SetBrush(resources, "GlassAmbientCyan", "#0A559EAA");
        SetBrush(resources, "GlassAmbientMint", "#0948A98D");
        SetBrush(resources, "GlassInnerShadow", "#0D0A2830");
        SetBrush(resources, "GlassOuterShadow", "#200A2830");
        SetBrush(resources, "GlassHoverHighlight", "#16FFFFFF");
        SetBrush(resources, "GlassPressedTint", "#1A68AFBA");
        SetBrush(resources, "GlassInactiveTint", "#10E6EFF0");
        SetBrush(resources, "GlassOrbTint", "#50E1EDF1");
        SetBrush(resources, "SurfaceBrush", "#0AE8F1F4");
        SetBrush(resources, "SurfaceElevatedBrush", "#C8F1F6F7");
        SetBrush(resources, "BorderBrush", "#A6FFFFFF");

        resources["GlassWindowBrush"] = VerticalGradient(
            ("#10E8F1F4", 0d),
            ("#0BE6F0F3", 0.32d),
            ("#0DE4EEF2", 1d));
        resources["GlassMajorSurfaceBrush"] = VerticalGradient(
            ("#0BFFFFFF", 0d),
            ("#06FFFFFF", 0.42d),
            ("#08DFECEF", 1d));
        resources["GlassDirectionalEdgeBrush"] = Gradient(
            ("#0CFFFFFF", 0d),
            ("#08FFFFFF", 0.36d),
            ("#050E333B", 0.7d),
            ("#0C072028", 1d));
        resources["GlassTopHighlightBrush"] = HorizontalGradient(
            ("#00FFFFFF", 0d),
            ("#24FFFFFF", 0.22d),
            ("#12FFFFFF", 0.62d),
            ("#00FFFFFF", 1d));
    }

    private static bool ReadWindowsLightMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
        }
        catch
        {
            return false;
        }
    }

    private static void SetBrush(ResourceDictionary resources, string key, string color)
    {
        resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }

    private static LinearGradientBrush Gradient(params (string Color, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0d, 0d), EndPoint = new Point(1d, 1d) };
        foreach (var stop in stops)
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(stop.Color), stop.Offset));
        return brush;
    }

    private static LinearGradientBrush HorizontalGradient(params (string Color, double Offset)[] stops)
    {
        var brush = Gradient(stops);
        brush.EndPoint = new Point(1d, 0d);
        return brush;
    }

    private static LinearGradientBrush VerticalGradient(params (string Color, double Offset)[] stops)
    {
        var brush = Gradient(stops);
        brush.EndPoint = new Point(0d, 1d);
        return brush;
    }
}
