using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace MyFinance;

/// <summary>
/// Application-wide light/dark appearance. The preference is stored separately
/// from the encrypted finance database and follows the active (including isolated) profile.
/// </summary>
public static class ThemeService
{
    public const string Dark = "Dark";
    public const string Light = "Light";

    private static string? _settingsPath;
    private static readonly IReadOnlyDictionary<string, string> DarkPalette = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Theme.Background"] = "#071525",
        ["Theme.Sidebar"] = "#0B1F33",
        ["Theme.Surface"] = "#10283F",
        ["Theme.SurfaceElevated"] = "#163149",
        ["Theme.InputBackground"] = "#0B1F33",
        ["Theme.Border"] = "#29455F",
        ["Theme.BorderStrong"] = "#234057",
        ["Theme.BorderHover"] = "#3E6A7B",
        ["Theme.TextPrimary"] = "#F4F8FC",
        ["Theme.TextSecondary"] = "#A7B6C8",
        ["Theme.TextMuted"] = "#8298AD",
        ["Theme.Accent"] = "#00C987",
        ["Theme.AccentStrong"] = "#00A976",
        ["Theme.Success"] = "#00D68F",
        ["Theme.Warning"] = "#F5C451",
        ["Theme.Danger"] = "#F16D78",
        ["Theme.Hover"] = "#1A3A4D",
        ["Theme.Selection"] = "#0C654F",
        ["Theme.DangerSurface"] = "#4A2933",
        ["Theme.DangerText"] = "#FFB4AB",
        ["Theme.ChartGrid"] = "#172338",
        ["Theme.ChartLine"] = "#304159",
        ["Theme.ChartBlue"] = "#60A5FA",
        ["Theme.ChartBlueFill"] = "#BFDBFE",
        ["Theme.ProgressTrack"] = "#1F374B",
        ["Theme.OnAccent"] = "#062A26",
        ["Theme.AccentSoft"] = "#104B42",
        ["Theme.SurfaceAlt"] = "#0D2338"
    };

    private static readonly IReadOnlyDictionary<string, string> LightPalette = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Theme.Background"] = "#F4F7FA",
        ["Theme.Sidebar"] = "#FFFFFF",
        ["Theme.Surface"] = "#FFFFFF",
        ["Theme.SurfaceElevated"] = "#F8FAFC",
        ["Theme.InputBackground"] = "#FFFFFF",
        ["Theme.Border"] = "#DCE5EC",
        ["Theme.BorderStrong"] = "#CBD5E1",
        ["Theme.BorderHover"] = "#94A3B8",
        ["Theme.TextPrimary"] = "#0B1F3A",
        ["Theme.TextSecondary"] = "#53677B",
        ["Theme.TextMuted"] = "#53677B",
        ["Theme.Accent"] = "#007A5A",
        ["Theme.AccentStrong"] = "#006B4D",
        ["Theme.Success"] = "#007A5A",
        ["Theme.Warning"] = "#A16207",
        ["Theme.Danger"] = "#C74858",
        ["Theme.Hover"] = "#EDF3F7",
        ["Theme.Selection"] = "#D6F3E9",
        ["Theme.DangerSurface"] = "#FDECEE",
        ["Theme.DangerText"] = "#A12B3A",
        ["Theme.ChartGrid"] = "#E2E8F0",
        ["Theme.ChartLine"] = "#CBD5E1",
        ["Theme.ChartBlue"] = "#2563EB",
        ["Theme.ChartBlueFill"] = "#BFDBFE",
        ["Theme.ProgressTrack"] = "#E5EBF0",
        ["Theme.OnAccent"] = "#FFFFFF",
        ["Theme.AccentSoft"] = "#DDF4EB",
        ["Theme.SurfaceAlt"] = "#F1F5F9"
    };

    public static string CurrentTheme { get; private set; } = Dark;
    public static bool IsLight => string.Equals(CurrentTheme, Light, StringComparison.OrdinalIgnoreCase);

    public static void Initialize(string appDataFolder)
    {
        if (string.IsNullOrWhiteSpace(appDataFolder))
            throw new ArgumentException("Ilova ma'lumotlari papkasi ko'rsatilmagan.", nameof(appDataFolder));

        Directory.CreateDirectory(appDataFolder);
        _settingsPath = Path.Combine(appDataFolder, "ui-theme.txt");

        var theme = Dark;
        try
        {
            if (File.Exists(_settingsPath))
            {
                var saved = File.ReadAllText(_settingsPath).Trim();
                if (string.Equals(saved, Light, StringComparison.OrdinalIgnoreCase))
                    theme = Light;
            }
        }
        catch
        {
            // A broken/missing appearance preference must never prevent finance data from opening.
            theme = Dark;
        }

        ApplyCore(theme);
    }

    /// <summary>Applies the appearance immediately and persists the preference.</summary>
    public static string SetTheme(string theme)
    {
        if (!string.Equals(theme, Light, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(theme, Dark, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentOutOfRangeException(nameof(theme), "Mavzu Light yoki Dark bo'lishi kerak.");

        ApplyCore(theme);
        if (string.IsNullOrWhiteSpace(_settingsPath))
            return "Mavzu shu seans uchun almashtirildi; saqlash yo'li topilmadi.";

        try
        {
            var tempPath = _settingsPath + ".tmp";
            File.WriteAllText(tempPath, CurrentTheme, new System.Text.UTF8Encoding(false));
            File.Move(tempPath, _settingsPath, true);
            return IsLight ? "Kunduzgi rejim saqlandi." : "Tungi rejim saqlandi.";
        }
        catch (Exception ex)
        {
            return (IsLight ? "Kunduzgi" : "Tungi") + " rejim yoqildi, ammo tanlov diskka saqlanmadi: " + ex.Message;
        }
    }

    public static Brush GetBrush(string resourceKey)
    {
        if (Application.Current?.Resources[resourceKey] is Brush brush)
            return brush;
        return Brushes.Transparent;
    }

    private static void ApplyCore(string theme)
    {
        CurrentTheme = string.Equals(theme, Light, StringComparison.OrdinalIgnoreCase) ? Light : Dark;
        var palette = IsLight ? LightPalette : DarkPalette;
        var application = Application.Current ?? throw new InvalidOperationException("WPF Application hali ishga tushmagan.");
        foreach (var pair in palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(pair.Value);
            if (application.Resources.Contains(pair.Key) &&
                application.Resources[pair.Key] is SolidColorBrush existing && !existing.IsFrozen)
            {
                // Reuse mutable brushes so programmatically-created controls update too.
                existing.Color = color;
            }
            else
            {
                application.Resources[pair.Key] = new SolidColorBrush(color);
            }
        }
    }
}
