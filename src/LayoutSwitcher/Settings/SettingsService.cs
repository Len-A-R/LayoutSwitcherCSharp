using System.Text.Json;
using System.IO;
using Microsoft.Win32;

namespace LayoutSwitcher.Settings;

/// <summary>
/// Загружает, сохраняет настройки и управляет автозапуском через HKCU Run.
/// </summary>
internal sealed class SettingsService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "LayoutSwitcher";
    private readonly Logger _logger;
    private readonly string _settingsPath;

    public SettingsService(Logger logger)
    {
        _logger = logger;
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LayoutSwitcher");

        Directory.CreateDirectory(directory);
        _settingsPath = Path.Combine(directory, "settings.json");
        Current = Load();
        Current.StartWithWindows = IsRunAtStartupEnabled();
    }

    /// <summary>
    /// Текущие настройки в памяти.
    /// </summary>
    public LayoutSwitcherSettings Current { get; }

    /// <summary>
    /// Сохраняет настройки в settings.json.
    /// </summary>
    public void Save()
    {
        var json = JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_settingsPath, json);
    }

    /// <summary>
    /// Включает или выключает запуск приложения вместе с Windows.
    /// </summary>
    public void SetRunAtStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);

        if (key is null)
        {
            throw new InvalidOperationException("Cannot open the current-user Run registry key.");
        }

        if (enabled)
        {
            var executable = Environment.ProcessPath
                ?? Application.ExecutablePath;
            key.SetValue(RunValueName, $"\"{executable}\"");
        }
        else
        {
            key.DeleteValue(RunValueName, throwOnMissingValue: false);
        }

        Current.StartWithWindows = enabled;
        Save();
    }

    /// <summary>
    /// Безопасно загружает настройки, возвращая defaults при ошибке.
    /// </summary>
    private LayoutSwitcherSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return new LayoutSwitcherSettings();
            }

            return JsonSerializer.Deserialize<LayoutSwitcherSettings>(File.ReadAllText(_settingsPath))
                ?? new LayoutSwitcherSettings();
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Failed to load settings. Defaults will be used.");
            return new LayoutSwitcherSettings();
        }
    }

    /// <summary>
    /// Проверяет наличие записи автозапуска.
    /// </summary>
    private static bool IsRunAtStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(RunValueName) is string value
            && !string.IsNullOrWhiteSpace(value);
    }
}
