#if DEBUG
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CodexUsageDock.Services;

namespace CodexUsageDock;

internal sealed class GlassDebugWindow : Window
{
    private readonly GlassDebugSettings _settings;
    private readonly Action _changed;

    public GlassDebugWindow(GlassDebugSettings settings, Action changed)
    {
        _settings = settings;
        _changed = changed;
        Title = "Glass Diagnostics";
        Width = 390;
        Height = 650;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(20, 31, 38));
        Foreground = Brushes.White;

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock { Text = "Liquid Glass Diagnostics", FontSize = 16, FontWeight = FontWeights.SemiBold });
        root.Children.Add(new TextBlock
        {
            Text = "Ctrl + Shift + G · Debug build only",
            Foreground = new SolidColorBrush(Color.FromRgb(165, 181, 190)),
            Margin = new Thickness(0, 3, 0, 12)
        });

        var enabled = new CheckBox { Content = "EnableGlassDiagnostics (write Debug log)", IsChecked = GlassDiagnostics.EnableGlassDiagnostics, Margin = new Thickness(0, 0, 0, 8) };
        enabled.Checked += (_, _) => { GlassDiagnostics.EnableGlassDiagnostics = true; _changed(); };
        enabled.Unchecked += (_, _) => { GlassDiagnostics.EnableGlassDiagnostics = false; _changed(); };
        root.Children.Add(enabled);

        var backdropOnly = new CheckBox { Content = "Hide all XAML tint (DWM backdrop only)", IsChecked = settings.BackdropOnly, Margin = new Thickness(0, 0, 0, 8) };
        backdropOnly.Checked += (_, _) => { settings.BackdropOnly = true; _changed(); };
        backdropOnly.Unchecked += (_, _) => { settings.BackdropOnly = false; _changed(); };
        root.Children.Add(backdropOnly);

        var mode = new ComboBox { ItemsSource = Enum.GetValues<CompactGlassDebugMode>(), SelectedItem = settings.CompactMode, Margin = new Thickness(0, 0, 0, 12) };
        mode.SelectionChanged += (_, _) => { if (mode.SelectedItem is CompactGlassDebugMode value) { settings.CompactMode = value; _changed(); } };
        root.Children.Add(new TextBlock { Text = "CompactGlassDebugMode", Margin = new Thickness(0, 0, 0, 4) });
        root.Children.Add(mode);

        AddSlider(root, nameof(settings.WindowTintAlpha), 0d, 0.4d, () => settings.WindowTintAlpha, value => settings.WindowTintAlpha = value);
        AddSlider(root, nameof(settings.CardTintAlpha), 0d, 0.15d, () => settings.CardTintAlpha, value => settings.CardTintAlpha = value);
        AddSlider(root, nameof(settings.SpecularAlpha), 0d, 0.2d, () => settings.SpecularAlpha, value => settings.SpecularAlpha = value);
        AddSlider(root, nameof(settings.PointerSpecularAlpha), 0d, 0.15d, () => settings.PointerSpecularAlpha, value => settings.PointerSpecularAlpha = value);
        AddSlider(root, nameof(settings.BorderAlpha), 0d, 0.12d, () => settings.BorderAlpha, value => settings.BorderAlpha = value);
        AddSlider(root, nameof(settings.BottomShadowAlpha), 0d, 0.12d, () => settings.BottomShadowAlpha, value => settings.BottomShadowAlpha = value);
        AddSlider(root, nameof(settings.AmbientAlpha), 0d, 0.12d, () => settings.AmbientAlpha, value => settings.AmbientAlpha = value);
        AddSlider(root, nameof(settings.AcrylicTintAlpha), 0d, 0.3d, () => settings.AcrylicTintAlpha, value => settings.AcrylicTintAlpha = value);
        AddSlider(root, nameof(settings.AcrylicOpacity), 0d, 1d, () => settings.AcrylicOpacity, value => settings.AcrylicOpacity = value);
        AddSlider(root, nameof(settings.NoiseOpacity), 0d, 0.018d, () => settings.NoiseOpacity, value => settings.NoiseOpacity = value);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(ActionButton("Reset", (_, _) => { settings.Reset(); Rebuild(); _changed(); }));
        buttons.Children.Add(ActionButton("Copy values", (_, _) => Clipboard.SetText(JsonSerializer.Serialize(settings.ToValues(), new JsonSerializerOptions { WriteIndented = true }))));
        buttons.Children.Add(ActionButton("Save debug JSON", (_, _) => SaveJson()));
        root.Children.Add(buttons);

        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private void AddSlider(Panel root, string name, double minimum, double maximum, Func<double> read, Action<double> write)
    {
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, FontSize = 11 };
        var valueText = new TextBlock { Text = read().ToString("0.000"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontSize = 11 };
        var slider = new Slider { Minimum = minimum, Maximum = maximum, Value = read(), SmallChange = (maximum - minimum) / 100d };
        slider.ValueChanged += (_, args) => { write(args.NewValue); valueText.Text = args.NewValue.ToString("0.000"); _changed(); };
        Grid.SetColumn(label, 0);
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(valueText, 2);
        grid.Children.Add(label);
        grid.Children.Add(slider);
        grid.Children.Add(valueText);
        root.Children.Add(grid);
    }

    private static Button ActionButton(string text, RoutedEventHandler click)
    {
        var button = new Button { Content = text, Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 7, 0) };
        button.Click += click;
        return button;
    }

    private void Rebuild()
    {
        Close();
    }

    private void SaveJson()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexUsageDock");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "glass-debug.json");
        File.WriteAllText(path, JsonSerializer.Serialize(_settings.ToValues(), new JsonSerializerOptions { WriteIndented = true }));
        GlassDiagnostics.Log($"Saved debug values: {path}");
    }
}
#endif
