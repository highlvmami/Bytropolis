using System.Windows;
using Bytropolis.Core;
using Bytropolis.Storage;
using Microsoft.Win32;

namespace Bytropolis.App;

/// <summary>Tema, hareket ve pil durumu. WPF ile sahne aynı değeri görür.</summary>
public sealed class Appearance
{
    private readonly SettingsStore _settings;

    public Appearance(SettingsStore settings)
    {
        _settings = settings;
        SystemEvents.UserPreferenceChanged += (_, _) => Changed?.Invoke();
        SystemEvents.PowerModeChanged += (_, _) => Changed?.Invoke();
    }

    public event Action? Changed;

    public bool Dark => _settings.Current.Theme switch
    {
        "dark" => true,
        "light" => false,
        _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0,
    };

    public bool ReduceMotion => _settings.Current.ReduceMotion || !SystemParameters.ClientAreaAnimation;

    public static bool OnBattery =>
        System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;

    public void Apply()
    {
        System.Windows.Application.Current.ThemeMode = _settings.Current.Theme switch
        {
            "dark" => ThemeMode.Dark,
            "light" => ThemeMode.Light,
            _ => ThemeMode.System,
        };
        Texts.Current.Use(_settings.Current.Language);
    }
}
