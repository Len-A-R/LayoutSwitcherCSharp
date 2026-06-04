using System.Runtime.InteropServices;
using LayoutSwitcher.Native;

namespace LayoutSwitcher.Services;

/// <summary>
/// Низкоуровневый mouse hook для обнаружения кликов/колеса мыши.
/// Такие события инвалидируют буфер последнего слова, потому что курсор мог переместиться.
/// </summary>
internal sealed class MouseHookService : IDisposable
{
    private readonly Logger _logger;
    private readonly NativeMethods.HookProc _hookProc;
    private IntPtr _hookHandle;
    private IntPtr _lastForegroundWindow;
    private bool _disposed;

    public MouseHookService(Logger logger)
    {
        _logger = logger;
        _hookProc = HookCallback;
    }

    public event EventHandler? CursorMoved;

    public event EventHandler? FocusChanged;

    /// <summary>
    /// Устанавливает глобальный mouse hook.
    /// </summary>
    public void Start()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            return;
        }

        var moduleHandle = NativeMethods.GetModuleHandle(null);
        _hookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _hookProc, moduleHandle, 0);
        if (_hookHandle == IntPtr.Zero)
        {
            throw NativeMethods.LastWin32Exception();
        }
    }

    /// <summary>
    /// Снимает hook при выходе.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hookHandle != IntPtr.Zero)
        {
            if (!NativeMethods.UnhookWindowsHookEx(_hookHandle))
            {
                _logger.Error(NativeMethods.LastWin32Exception(), "Failed to unhook the mouse hook.");
            }

            _hookHandle = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Главный callback WH_MOUSE_LL. Синтетические события игнорируются, чтобы программа не реагировала на свои действия.
    /// </summary>
    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode == NativeMethods.HC_ACTION)
            {
                var data = Marshal.PtrToStructure<NativeMethods.MouseHookStruct>(lParam);
                if ((data.flags & (NativeMethods.LLMHF_INJECTED | NativeMethods.LLMHF_LOWER_IL_INJECTED)) == 0)
                {
                    ProcessMouseEvent((int)wParam);
                }
            }
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Mouse hook processing failed.");
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    /// <summary>
    /// Реальные клики и колесо считаются потенциальным перемещением курсора в активном редакторе.
    /// </summary>
    private void ProcessMouseEvent(int message)
    {
        CheckForegroundWindow();

        if (message is NativeMethods.WM_LBUTTONDOWN
            or NativeMethods.WM_RBUTTONDOWN
            or NativeMethods.WM_MBUTTONDOWN
            or NativeMethods.WM_XBUTTONDOWN
            or NativeMethods.WM_MOUSEWHEEL)
        {
            CursorMoved?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// При смене активного окна буфер последнего слова становится ненадёжным.
    /// </summary>
    private void CheckForegroundWindow()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == _lastForegroundWindow)
        {
            return;
        }

        if (_lastForegroundWindow != IntPtr.Zero)
        {
            FocusChanged?.Invoke(this, EventArgs.Empty);
        }

        _lastForegroundWindow = foreground;
    }
}
