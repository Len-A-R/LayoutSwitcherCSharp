namespace LayoutSwitcher.Settings;

/// <summary>
/// Пользовательские настройки приложения, сохраняемые в JSON в AppData.
/// </summary>
internal sealed class LayoutSwitcherSettings
{
    public bool Enabled { get; set; } = true;

    public bool StartWithWindows { get; set; }

    public int DoubleTapIntervalMilliseconds { get; set; } = 450;

    public bool RestoreStickyKeysPromptOnExit { get; set; } = true;
}
