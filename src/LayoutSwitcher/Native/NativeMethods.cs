using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace LayoutSwitcher.Native;

/// <summary>
/// Минимальный набор WinAPI, используемый приложением.
/// Все вызовы сосредоточены здесь, чтобы остальной код не работал с P/Invoke напрямую.
/// </summary>
internal static class NativeMethods
{
    internal const int WH_KEYBOARD_LL = 13;
    internal const int WH_MOUSE_LL = 14;
    internal const int HC_ACTION = 0;

    internal const int WM_KEYDOWN = 0x0100;
    internal const int WM_KEYUP = 0x0101;
    internal const int WM_SYSKEYDOWN = 0x0104;
    internal const int WM_SYSKEYUP = 0x0105;
    internal const int WM_INPUTLANGCHANGEREQUEST = 0x0050;

    internal const int WM_LBUTTONDOWN = 0x0201;
    internal const int WM_RBUTTONDOWN = 0x0204;
    internal const int WM_MBUTTONDOWN = 0x0207;
    internal const int WM_MOUSEWHEEL = 0x020A;
    internal const int WM_XBUTTONDOWN = 0x020B;

    internal const int VK_BACK = 0x08;
    internal const int VK_TAB = 0x09;
    internal const int VK_RETURN = 0x0D;
    internal const int VK_SHIFT = 0x10;
    internal const int VK_CONTROL = 0x11;
    internal const int VK_MENU = 0x12;
    internal const int VK_ESCAPE = 0x1B;
    internal const int VK_SPACE = 0x20;
    internal const int VK_PRIOR = 0x21;
    internal const int VK_NEXT = 0x22;
    internal const int VK_END = 0x23;
    internal const int VK_HOME = 0x24;
    internal const int VK_LEFT = 0x25;
    internal const int VK_UP = 0x26;
    internal const int VK_RIGHT = 0x27;
    internal const int VK_DOWN = 0x28;
    internal const int VK_DELETE = 0x2E;
    internal const int VK_LWIN = 0x5B;
    internal const int VK_RWIN = 0x5C;
    internal const int VK_LSHIFT = 0xA0;
    internal const int VK_RSHIFT = 0xA1;
    internal const int VK_LCONTROL = 0xA2;
    internal const int VK_RCONTROL = 0xA3;

    internal const int LLKHF_EXTENDED = 0x01;
    internal const int LLKHF_INJECTED = 0x10;
    internal const int LLKHF_LOWER_IL_INJECTED = 0x02;
    internal const int LLMHF_INJECTED = 0x01;
    internal const int LLMHF_LOWER_IL_INJECTED = 0x02;

    internal const uint INPUT_KEYBOARD = 1;
    internal const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    internal const uint KEYEVENTF_KEYUP = 0x0002;
    internal const uint KEYEVENTF_SCANCODE = 0x0008;
    internal const uint MAPVK_VK_TO_VSC = 0;
    internal const uint KLF_ACTIVATE = 0x00000001;

    internal delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    internal static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetKeyboardLayout(uint idThread);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetKeyboardState(byte[] lpKeyState);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int ToUnicodeEx(
        uint wVirtKey,
        uint wScanCode,
        byte[] lpKeyState,
        [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszBuff,
        int cchBuff,
        uint wFlags,
        IntPtr dwhkl);

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint SendInput(uint cInputs, Input[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    internal static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr LoadKeyboardLayout(string pwszKLID, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Выделяет count символов слева от курсора через Shift+Left без использования буфера обмена.
    /// </summary>
    internal static bool SelectPreviousCharacters(int count)
    {
        if (count <= 0)
        {
            return true;
        }

        var inputs = new Input[count * 2 + 2];
        var index = 0;
        inputs[index++] = ScanCodeInput(VK_LSHIFT, keyUp: false);
        for (var i = 0; i < count; i++)
        {
            inputs[index++] = ScanCodeInput(VK_LEFT, keyUp: false, extended: true);
            inputs[index++] = ScanCodeInput(VK_LEFT, keyUp: true, extended: true);
        }

        inputs[index] = ScanCodeInput(VK_LSHIFT, keyUp: true);
        return SendInputs(inputs);
    }

    /// <summary>
    /// Отправляет последовательность физических virtual-key событий.
    /// Используется для replay последнего слова после смены раскладки.
    /// </summary>
    internal static bool SendVirtualKeyStrokes(IReadOnlyList<VirtualKeyStroke> keyStrokes)
    {
        if (keyStrokes.Count == 0)
        {
            return true;
        }

        var inputs = new List<Input>(keyStrokes.Count * 4);
        foreach (var keyStroke in keyStrokes)
        {
            if (keyStroke.Shift)
            {
                inputs.Add(KeyInput(VK_LSHIFT, keyUp: false));
            }

            inputs.Add(KeyInput(keyStroke.VirtualKey, keyUp: false));
            inputs.Add(KeyInput(keyStroke.VirtualKey, keyUp: true));

            if (keyStroke.Shift)
            {
                inputs.Add(KeyInput(VK_LSHIFT, keyUp: true));
            }
        }

        return SendInputs(inputs.ToArray());
    }

    /// <summary>
    /// Возвращает последнее Win32-исключение для логирования.
    /// </summary>
    internal static Win32Exception LastWin32Exception()
    {
        return new Win32Exception(Marshal.GetLastWin32Error());
    }

    /// <summary>
    /// Общая отправка массива INPUT через SendInput.
    /// </summary>
    private static bool SendInputs(Input[] inputs)
    {
        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        return sent == inputs.Length;
    }

    /// <summary>
    /// Создаёт обычное keydown/keyup событие по virtual key.
    /// </summary>
    private static Input KeyInput(int virtualKey, bool keyUp)
    {
        return KeyInput((ushort)virtualKey, keyUp);
    }

    private static Input KeyInput(ushort virtualKey, bool keyUp)
    {
        return new Input
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                ki = new KeyboardInput
                {
                    wVk = virtualKey,
                    dwFlags = keyUp ? KEYEVENTF_KEYUP : 0
                }
            }
        };
    }

    /// <summary>
    /// Создаёт scancode-событие. Нужно для Shift+Left, где extended flag важен.
    /// </summary>
    private static Input ScanCodeInput(int virtualKey, bool keyUp, bool extended = false)
    {
        return new Input
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                ki = new KeyboardInput
                {
                    wScan = GetScanCode(virtualKey),
                    dwFlags = KEYEVENTF_SCANCODE
                        | (keyUp ? KEYEVENTF_KEYUP : 0)
                        | (extended ? KEYEVENTF_EXTENDEDKEY : 0)
                }
            }
        };
    }

    /// <summary>
    /// Получает scancode для virtual key, с fallback для используемых клавиш.
    /// </summary>
    private static ushort GetScanCode(int virtualKey)
    {
        var scanCode = MapVirtualKey((uint)virtualKey, MAPVK_VK_TO_VSC);
        if (scanCode != 0)
        {
            return (ushort)scanCode;
        }

        return virtualKey switch
        {
            VK_LSHIFT => 0x2A,
            VK_LEFT => 0x4B,
            VK_BACK => 0x0E,
            _ => 0
        };
    }

    /// <summary>
    /// Нативная структура события клавиатурного hook.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct KeyboardHookStruct
    {
        public readonly uint vkCode;
        public readonly uint scanCode;
        public readonly uint flags;
        public readonly uint time;
        public readonly UIntPtr dwExtraInfo;
    }

    /// <summary>
    /// Нативная структура события мышиного hook.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct MouseHookStruct
    {
        public readonly Point pt;
        public readonly uint mouseData;
        public readonly uint flags;
        public readonly uint time;
        public readonly UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Input
    {
        public uint type;
        public InputUnion U;
    }

    /// <summary>
    /// Одна физическая клавиша для SendInput replay.
    /// </summary>
    internal readonly record struct VirtualKeyStroke(ushort VirtualKey, bool Shift);

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput mi;

        [FieldOffset(0)]
        public KeyboardInput ki;

        [FieldOffset(0)]
        public HardwareInput hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseInput
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardInput
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct HardwareInput
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
