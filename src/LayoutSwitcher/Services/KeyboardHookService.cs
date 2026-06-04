using System.Runtime.InteropServices;
using System.Text;
using LayoutSwitcher.Core;
using LayoutSwitcher.Native;
using LayoutSwitcher.Settings;

namespace LayoutSwitcher.Services;

/// <summary>
/// Низкоуровневый keyboard hook: распознаёт двойные нажатия Shift/Ctrl,
/// отслеживает последнее слово и не обрабатывает события, сгенерированные самой программой.
/// </summary>
internal sealed class KeyboardHookService : IDisposable
{
    private readonly LayoutSwitcherSettings _settings;
    private readonly Logger _logger;
    private readonly NativeMethods.HookProc _hookProc;
    private readonly HashSet<int> _pressedKeys = [];
    private readonly TapDetector _shiftTap;
    private readonly TapDetector _leftCtrlTap;
    private readonly TapDetector _rightCtrlTap;
    private IntPtr _hookHandle;
    private IntPtr _lastForegroundWindow;

    // Эти флаги нужны для комбинации "левый Ctrl + правый Ctrl", которая инвертирует регистр.
    private bool _leftCtrlDown;
    private bool _rightCtrlDown;
    private bool _ctrlPairTriggered;
    private bool _pendingCtrlPairAction;
    private bool _disposed;

    public KeyboardHookService(LayoutSwitcherSettings settings, Logger logger)
    {
        _settings = settings;
        _logger = logger;
        _hookProc = HookCallback;
        _shiftTap = new TapDetector(() => TimeSpan.FromMilliseconds(_settings.DoubleTapIntervalMilliseconds));
        _leftCtrlTap = new TapDetector(() => TimeSpan.FromMilliseconds(_settings.DoubleTapIntervalMilliseconds));
        _rightCtrlTap = new TapDetector(() => TimeSpan.FromMilliseconds(_settings.DoubleTapIntervalMilliseconds));
    }

    public event EventHandler<HotkeyAction>? HotkeyTriggered;

    /// <summary>
    /// Срабатывает, когда hook смог превратить нажатую клавишу в видимый текст.
    /// </summary>
    public event EventHandler<TrackedTextInput>? TextInput;

    /// <summary>
    /// Отдельный сигнал Backspace нужен, чтобы LastWordTracker удалил ровно один символ.
    /// </summary>
    public event EventHandler? BackspacePressed;

    /// <summary>
    /// Срабатывает при клавишах навигации или модификаторах, после которых позиция курсора ненадёжна.
    /// </summary>
    public event EventHandler? CursorMoved;

    /// <summary>
    /// Срабатывает при смене foreground window.
    /// </summary>
    public event EventHandler? FocusChanged;

    /// <summary>
    /// Устанавливает глобальный keyboard hook.
    /// </summary>
    public void Start()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            return;
        }

        var moduleHandle = NativeMethods.GetModuleHandle(null);
        _hookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _hookProc, moduleHandle, 0);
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
                _logger.Error(NativeMethods.LastWin32Exception(), "Failed to unhook the keyboard hook.");
            }

            _hookHandle = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Главный callback WH_KEYBOARD_LL. Любая ошибка логируется, но hook chain не ломается.
    /// </summary>
    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode == NativeMethods.HC_ACTION)
            {
                var data = Marshal.PtrToStructure<NativeMethods.KeyboardHookStruct>(lParam);
                if (!IsInjected(data.flags))
                {
                    ProcessKeyboardEvent((int)wParam, data);
                }
            }
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Keyboard hook processing failed.");
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    /// <summary>
    /// Обрабатывает keydown/keyup и нормализует левый/правый Ctrl.
    /// </summary>
    private void ProcessKeyboardEvent(int message, NativeMethods.KeyboardHookStruct data)
    {
        CheckForegroundWindow();

        var isDown = message is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN;
        var isUp = message is NativeMethods.WM_KEYUP or NativeMethods.WM_SYSKEYUP;
        if (!isDown && !isUp)
        {
            return;
        }

        var virtualKey = NormalizeVirtualKey(data);
        if (isDown)
        {
            if (!_pressedKeys.Add(virtualKey))
            {
                return;
            }

            HandleKeyDown(virtualKey, data);
        }
        else
        {
            HandleKeyUp(virtualKey);
            _pressedKeys.Remove(virtualKey);
        }
    }

    /// <summary>
    /// Обрабатывает keydown: hotkey-кандидаты, Ctrl-pair и вводимые символы.
    /// </summary>
    private void HandleKeyDown(int virtualKey, NativeMethods.KeyboardHookStruct data)
    {
        if (virtualKey == NativeMethods.VK_LCONTROL)
        {
            _leftCtrlDown = true;
        }
        else if (virtualKey == NativeMethods.VK_RCONTROL)
        {
            _rightCtrlDown = true;
        }

        if (_leftCtrlDown && _rightCtrlDown && !_ctrlPairTriggered)
        {
            _ctrlPairTriggered = true;
            _pendingCtrlPairAction = true;
            _leftCtrlTap.CancelCurrentPress();
            _rightCtrlTap.CancelCurrentPress();
            _shiftTap.CancelCurrentPress();
            return;
        }

        if (IsShift(virtualKey))
        {
            CancelOtherTapCandidates(TapKind.Shift);
            _shiftTap.BeginPress();
            return;
        }

        if (virtualKey == NativeMethods.VK_LCONTROL)
        {
            CancelOtherTapCandidates(TapKind.LeftCtrl);
            _leftCtrlTap.BeginPress();
            return;
        }

        if (virtualKey == NativeMethods.VK_RCONTROL)
        {
            CancelOtherTapCandidates(TapKind.RightCtrl);
            _rightCtrlTap.BeginPress();
            return;
        }

        CancelOtherTapCandidates(TapKind.Other);
        if (_ctrlPairTriggered)
        {
            _pendingCtrlPairAction = false;
        }

        ProcessTrackingKey(virtualKey, data);
    }

    /// <summary>
    /// Обрабатывает keyup и завершает распознавание двойных нажатий.
    /// </summary>
    private void HandleKeyUp(int virtualKey)
    {
        if (IsShift(virtualKey))
        {
            if (_shiftTap.EndPress())
            {
                HotkeyTriggered?.Invoke(this, HotkeyAction.ConvertLayout);
            }
        }
        else if (virtualKey == NativeMethods.VK_LCONTROL)
        {
            if (_leftCtrlTap.EndPress())
            {
                HotkeyTriggered?.Invoke(this, HotkeyAction.UpperCase);
            }

            _leftCtrlDown = false;
        }
        else if (virtualKey == NativeMethods.VK_RCONTROL)
        {
            if (_rightCtrlTap.EndPress())
            {
                HotkeyTriggered?.Invoke(this, HotkeyAction.LowerCase);
            }

            _rightCtrlDown = false;
        }

        if (!_leftCtrlDown && !_rightCtrlDown)
        {
            if (_pendingCtrlPairAction)
            {
                _pendingCtrlPairAction = false;
                HotkeyTriggered?.Invoke(this, HotkeyAction.InvertCase);
            }

            _ctrlPairTriggered = false;
        }
    }

    /// <summary>
    /// Передаёт ввод в LastWordTracker либо инвалидирует буфер при навигации/модификаторах.
    /// </summary>
    private void ProcessTrackingKey(int virtualKey, NativeMethods.KeyboardHookStruct data)
    {
        if (IsNavigationKey(virtualKey))
        {
            CursorMoved?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (virtualKey == NativeMethods.VK_BACK)
        {
            BackspacePressed?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (virtualKey is NativeMethods.VK_DELETE or NativeMethods.VK_ESCAPE)
        {
            CursorMoved?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (IsCtrlAltOrWinDown())
        {
            CursorMoved?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (virtualKey == NativeMethods.VK_RETURN)
        {
            TextInput?.Invoke(this, new TrackedTextInput(Environment.NewLine, []));
            return;
        }

        if (virtualKey == NativeMethods.VK_TAB)
        {
            TextInput?.Invoke(this, new TrackedTextInput("\t", []));
            return;
        }

        if (virtualKey == NativeMethods.VK_SPACE)
        {
            TextInput?.Invoke(this, new TrackedTextInput(" ", []));
            return;
        }

        var text = TryTranslateToText(virtualKey, data.scanCode);
        if (!string.IsNullOrEmpty(text))
        {
            IReadOnlyList<TrackedKeyStroke> keyStrokes = text.Length == 1
                ? [new TrackedKeyStroke(virtualKey, IsShiftDown())]
                : [];

            TextInput?.Invoke(this, new TrackedTextInput(text, keyStrokes));
        }
    }

    private string? TryTranslateToText(int virtualKey, uint scanCode)
    {
        // ToUnicodeEx требует актуальный keyboard state, иначе Shift и текущая раскладка будут учтены неверно.
        var keyboardState = new byte[256];
        if (!NativeMethods.GetKeyboardState(keyboardState))
        {
            return null;
        }

        keyboardState[virtualKey] |= 0x80;
        if (_pressedKeys.Contains(NativeMethods.VK_SHIFT)
            || _pressedKeys.Contains(NativeMethods.VK_LSHIFT)
            || _pressedKeys.Contains(NativeMethods.VK_RSHIFT))
        {
            keyboardState[NativeMethods.VK_SHIFT] |= 0x80;
        }

        var foreground = NativeMethods.GetForegroundWindow();
        var threadId = NativeMethods.GetWindowThreadProcessId(foreground, out _);
        var layout = NativeMethods.GetKeyboardLayout(threadId);
        var buffer = new StringBuilder(8);
        var length = NativeMethods.ToUnicodeEx((uint)virtualKey, scanCode, keyboardState, buffer, buffer.Capacity, 0, layout);
        if (length <= 0)
        {
            return null;
        }

        return buffer.ToString(0, length);
    }

    /// <summary>
    /// Отслеживает смену активного окна и сообщает LastWordTracker, что прежний буфер больше небезопасен.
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

    /// <summary>
    /// Нажатие любой другой клавиши отменяет текущего кандидата на double-tap.
    /// </summary>
    private void CancelOtherTapCandidates(TapKind active)
    {
        if (active != TapKind.Shift)
        {
            _shiftTap.CancelCurrentPress();
        }

        if (active != TapKind.LeftCtrl)
        {
            _leftCtrlTap.CancelCurrentPress();
        }

        if (active != TapKind.RightCtrl)
        {
            _rightCtrlTap.CancelCurrentPress();
        }
    }

    /// <summary>
    /// Различает левый и правый Ctrl по extended flag из low-level hook.
    /// </summary>
    private static int NormalizeVirtualKey(NativeMethods.KeyboardHookStruct data)
    {
        var virtualKey = (int)data.vkCode;
        if (virtualKey == NativeMethods.VK_CONTROL)
        {
            return (data.flags & NativeMethods.LLKHF_EXTENDED) != 0
                ? NativeMethods.VK_RCONTROL
                : NativeMethods.VK_LCONTROL;
        }

        return virtualKey;
    }

    /// <summary>
    /// Проверяет любую клавишу Shift, включая обобщённый VK_SHIFT.
    /// </summary>
    private static bool IsShift(int virtualKey)
    {
        return virtualKey is NativeMethods.VK_SHIFT or NativeMethods.VK_LSHIFT or NativeMethods.VK_RSHIFT;
    }

    /// <summary>
    /// Игнорирует события, отправленные самим приложением через SendInput.
    /// </summary>
    private static bool IsInjected(uint flags)
    {
        return (flags & (NativeMethods.LLKHF_INJECTED | NativeMethods.LLKHF_LOWER_IL_INJECTED)) != 0;
    }

    /// <summary>
    /// Навигационные клавиши делают положение курсора неизвестным для буфера последнего слова.
    /// </summary>
    private static bool IsNavigationKey(int virtualKey)
    {
        return virtualKey is NativeMethods.VK_LEFT
            or NativeMethods.VK_UP
            or NativeMethods.VK_RIGHT
            or NativeMethods.VK_DOWN
            or NativeMethods.VK_HOME
            or NativeMethods.VK_END
            or NativeMethods.VK_PRIOR
            or NativeMethods.VK_NEXT;
    }

    /// <summary>
    /// Комбинации с Ctrl/Alt/Win считаются командами, а не текстовым вводом.
    /// </summary>
    private bool IsCtrlAltOrWinDown()
    {
        return _leftCtrlDown
            || _rightCtrlDown
            || IsKeyDown(NativeMethods.VK_MENU)
            || IsKeyDown(NativeMethods.VK_LWIN)
            || IsKeyDown(NativeMethods.VK_RWIN);
    }

    /// <summary>
    /// Читает фактическое состояние клавиши из Windows, когда локальный набор pressed keys может быть неполным.
    /// </summary>
    private static bool IsKeyDown(int virtualKey)
    {
        return (NativeMethods.GetAsyncKeyState(virtualKey) & unchecked((short)0x8000)) != 0;
    }

    /// <summary>
    /// Проверяет Shift и по локальному состоянию hook, и по системному состоянию клавиатуры.
    /// </summary>
    private bool IsShiftDown()
    {
        return _pressedKeys.Contains(NativeMethods.VK_SHIFT)
            || _pressedKeys.Contains(NativeMethods.VK_LSHIFT)
            || _pressedKeys.Contains(NativeMethods.VK_RSHIFT)
            || IsKeyDown(NativeMethods.VK_SHIFT)
            || IsKeyDown(NativeMethods.VK_LSHIFT)
            || IsKeyDown(NativeMethods.VK_RSHIFT);
    }

    private enum TapKind
    {
        Other,
        Shift,
        LeftCtrl,
        RightCtrl
    }

    /// <summary>
    /// Маленький автомат для распознавания double-tap одной клавиши в заданном интервале.
    /// </summary>
    private sealed class TapDetector
    {
        private readonly Func<TimeSpan> _intervalProvider;
        private DateTimeOffset? _lastTap;
        private bool _currentPressIsCandidate;

        public TapDetector(Func<TimeSpan> intervalProvider)
        {
            _intervalProvider = intervalProvider;
        }

        /// <summary>
        /// Начинает кандидат на tap, пока между down/up не нажата другая клавиша.
        /// </summary>
        public void BeginPress()
        {
            _currentPressIsCandidate = true;
        }

        /// <summary>
        /// Отменяет текущий tap-кандидат.
        /// </summary>
        public void CancelCurrentPress()
        {
            _currentPressIsCandidate = false;
        }

        /// <summary>
        /// Завершает tap и возвращает true, если это второе нажатие в допустимом интервале.
        /// </summary>
        public bool EndPress()
        {
            if (!_currentPressIsCandidate)
            {
                return false;
            }

            _currentPressIsCandidate = false;
            var now = DateTimeOffset.UtcNow;
            if (_lastTap.HasValue && now - _lastTap.Value <= _intervalProvider())
            {
                _lastTap = null;
                return true;
            }

            _lastTap = now;
            return false;
        }
    }
}
