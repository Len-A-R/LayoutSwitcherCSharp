using LayoutSwitcher.Core;
using LayoutSwitcher.Native;

namespace LayoutSwitcher.Services;

/// <summary>
/// Переключает раскладку активного окна после успешного RU/EN преобразования.
/// Использует WM_INPUTLANGCHANGEREQUEST, чтобы переключение применялось к целевому приложению.
/// </summary>
internal sealed class KeyboardLayoutService
{
    private const string EnglishUsLayoutId = "00000409";
    private const string RussianLayoutId = "00000419";
    private readonly Logger _logger;

    public KeyboardLayoutService(Logger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Запрашивает переключение активного окна на указанную раскладку.
    /// </summary>
    public void SwitchTo(TextKeyboardLayout layout)
    {
        var layoutId = layout switch
        {
            TextKeyboardLayout.English => EnglishUsLayoutId,
            TextKeyboardLayout.Russian => RussianLayoutId,
            _ => null
        };

        if (layoutId is null)
        {
            return;
        }

        var keyboardLayout = NativeMethods.LoadKeyboardLayout(layoutId, NativeMethods.KLF_ACTIVATE);
        if (keyboardLayout == IntPtr.Zero)
        {
            _logger.Error(NativeMethods.LastWin32Exception(), $"Failed to load keyboard layout {layoutId}.");
            return;
        }

        var foregroundWindow = NativeMethods.GetForegroundWindow();
        if (foregroundWindow == IntPtr.Zero)
        {
            return;
        }

        // Сообщение отправляется активному окну, потому что раскладка в Windows привязана к потоку окна.
        if (!NativeMethods.PostMessage(
                foregroundWindow,
                NativeMethods.WM_INPUTLANGCHANGEREQUEST,
                IntPtr.Zero,
                keyboardLayout))
        {
            _logger.Error(NativeMethods.LastWin32Exception(), $"Failed to switch keyboard layout to {layoutId}.");
        }
    }
}
