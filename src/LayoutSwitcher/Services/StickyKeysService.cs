using System.Runtime.InteropServices;
using LayoutSwitcher.Settings;

namespace LayoutSwitcher.Services;

/// <summary>
/// Отключает системный prompt Sticky Keys для многократного Shift/Ctrl,
/// не выключая саму функцию Sticky Keys, если пользователь её включил.
/// </summary>
internal sealed class StickyKeysService : IDisposable
{
    private const uint SPI_GETSTICKYKEYS = 0x003A;
    private const uint SPI_SETSTICKYKEYS = 0x003B;
    private const uint SKF_HOTKEYACTIVE = 0x00000004;
    private const uint SKF_CONFIRMHOTKEY = 0x00000008;

    private readonly LayoutSwitcherSettings _settings;
    private readonly Logger _logger;
    private StickyKeys _original;
    private StickyKeys _applied;
    private bool _hasOriginal;
    private bool _shouldRestore;
    private bool _disposed;

    public StickyKeysService(LayoutSwitcherSettings settings, Logger logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// Считывает текущие настройки Sticky Keys и снимает только флаги горячего вызова prompt.
    /// </summary>
    public void DisablePrompt()
    {
        var current = new StickyKeys { cbSize = (uint)Marshal.SizeOf<StickyKeys>() };
        if (!SystemParametersInfo(SPI_GETSTICKYKEYS, current.cbSize, ref current, 0))
        {
            _logger.Error(Native.NativeMethods.LastWin32Exception(), "Failed to read Sticky Keys settings.");
            return;
        }

        _original = current;
        _hasOriginal = true;

        // Снимаем только флаги, которые показывают системный диалог при многократном Shift/Ctrl.
        var updated = current;
        updated.dwFlags &= ~(SKF_HOTKEYACTIVE | SKF_CONFIRMHOTKEY);
        if (updated.dwFlags == current.dwFlags)
        {
            _applied = updated;
            return;
        }

        if (!SystemParametersInfo(SPI_SETSTICKYKEYS, updated.cbSize, ref updated, 0))
        {
            _logger.Error(Native.NativeMethods.LastWin32Exception(), "Failed to update Sticky Keys settings.");
            return;
        }

        _applied = updated;
        _shouldRestore = true;
    }

    /// <summary>
    /// При выходе восстанавливает исходные флаги, если настройки не изменились извне.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (!_settings.RestoreStickyKeysPromptOnExit || !_hasOriginal || !_shouldRestore)
        {
            return;
        }

        try
        {
            var current = new StickyKeys { cbSize = (uint)Marshal.SizeOf<StickyKeys>() };
            if (!SystemParametersInfo(SPI_GETSTICKYKEYS, current.cbSize, ref current, 0))
            {
                _logger.Error(Native.NativeMethods.LastWin32Exception(), "Failed to read Sticky Keys settings during restore.");
                return;
            }

            if (current.dwFlags != _applied.dwFlags)
            {
                // Если пользователь или другая программа уже изменила настройки, не перезаписываем их старым снимком.
                _logger.Info("Sticky Keys settings changed externally; original prompt flags were not restored.");
                return;
            }

            var original = _original;
            if (!SystemParametersInfo(SPI_SETSTICKYKEYS, original.cbSize, ref original, 0))
            {
                _logger.Error(Native.NativeMethods.LastWin32Exception(), "Failed to restore Sticky Keys settings.");
            }
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Unexpected Sticky Keys restore failure.");
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref StickyKeys pvParam, uint fWinIni);

    [StructLayout(LayoutKind.Sequential)]
    private struct StickyKeys
    {
        public uint cbSize;
        public uint dwFlags;
    }
}
