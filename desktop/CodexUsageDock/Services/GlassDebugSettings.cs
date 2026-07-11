#if DEBUG
namespace CodexUsageDock.Services;

internal sealed class GlassDebugSettings
{
    public double WindowTintAlpha { get; set; } = GlassTheme.IsLightMode ? 0.05d : 0.26d;
    public double CardTintAlpha { get; set; } = 0.03d;
    public double SpecularAlpha { get; set; } = 0.08d;
    public double PointerSpecularAlpha { get; set; } = 0.07d;
    public double BorderAlpha { get; set; } = 0.04d;
    public double BottomShadowAlpha { get; set; } = 0.05d;
    public double AmbientAlpha { get; set; } = 0.035d;
    public double AcrylicTintAlpha { get; set; } = GlassTheme.IsLightMode ? 0.05d : 0.094d;
    public double AcrylicOpacity { get; set; } = 1d;
    public double NoiseOpacity { get; set; }
    public bool BackdropOnly { get; set; }
    public CompactGlassDebugMode CompactMode { get; set; } = CompactGlassDebugMode.FullGlass;

    public void Reset()
    {
        WindowTintAlpha = GlassTheme.IsLightMode ? 0.05d : 0.26d;
        CardTintAlpha = 0.03d;
        SpecularAlpha = 0.08d;
        PointerSpecularAlpha = 0.07d;
        BorderAlpha = 0.04d;
        BottomShadowAlpha = 0.05d;
        AmbientAlpha = 0.035d;
        AcrylicTintAlpha = GlassTheme.IsLightMode ? 0.05d : 0.094d;
        AcrylicOpacity = 1d;
        NoiseOpacity = 0d;
        BackdropOnly = false;
        CompactMode = CompactGlassDebugMode.FullGlass;
    }

    public Dictionary<string, object> ToValues() => new()
    {
        [nameof(WindowTintAlpha)] = WindowTintAlpha,
        [nameof(CardTintAlpha)] = CardTintAlpha,
        [nameof(SpecularAlpha)] = SpecularAlpha,
        [nameof(PointerSpecularAlpha)] = PointerSpecularAlpha,
        [nameof(BorderAlpha)] = BorderAlpha,
        [nameof(BottomShadowAlpha)] = BottomShadowAlpha,
        [nameof(AmbientAlpha)] = AmbientAlpha,
        [nameof(AcrylicTintAlpha)] = AcrylicTintAlpha,
        [nameof(AcrylicOpacity)] = AcrylicOpacity,
        [nameof(NoiseOpacity)] = NoiseOpacity,
        [nameof(BackdropOnly)] = BackdropOnly,
        [nameof(CompactMode)] = CompactMode.ToString()
    };
}
#endif
