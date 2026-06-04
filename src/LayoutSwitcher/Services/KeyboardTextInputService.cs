using LayoutSwitcher.Core;
using LayoutSwitcher.Native;

namespace LayoutSwitcher.Services;

/// <summary>
/// Преобразует строку или сохранённые physical keystrokes в SendInput-события.
/// Это основной путь исправления последнего слова без обращения к буферу обмена.
/// </summary>
internal static class KeyboardTextInputService
{
    private const ushort VkReturn = 0x0D;
    private const ushort VkSpace = 0x20;
    private const ushort VkTab = 0x09;
    private const ushort VkOem1 = 0xBA;
    private const ushort VkOemPlus = 0xBB;
    private const ushort VkOemComma = 0xBC;
    private const ushort VkOemMinus = 0xBD;
    private const ushort VkOemPeriod = 0xBE;
    private const ushort VkOem2 = 0xBF;
    private const ushort VkOem3 = 0xC0;
    private const ushort VkOem4 = 0xDB;
    private const ushort VkOem5 = 0xDC;
    private const ushort VkOem6 = 0xDD;
    private const ushort VkOem7 = 0xDE;

    // Таблица для печати английского текста виртуальными клавишами.
    private static readonly Dictionary<char, KeyStrokeInfo> EnglishKeys = new()
    {
        ['a'] = Key('A'), ['b'] = Key('B'), ['c'] = Key('C'), ['d'] = Key('D'), ['e'] = Key('E'),
        ['f'] = Key('F'), ['g'] = Key('G'), ['h'] = Key('H'), ['i'] = Key('I'), ['j'] = Key('J'),
        ['k'] = Key('K'), ['l'] = Key('L'), ['m'] = Key('M'), ['n'] = Key('N'), ['o'] = Key('O'),
        ['p'] = Key('P'), ['q'] = Key('Q'), ['r'] = Key('R'), ['s'] = Key('S'), ['t'] = Key('T'),
        ['u'] = Key('U'), ['v'] = Key('V'), ['w'] = Key('W'), ['x'] = Key('X'), ['y'] = Key('Y'),
        ['z'] = Key('Z'),
        ['A'] = Key('A', true), ['B'] = Key('B', true), ['C'] = Key('C', true), ['D'] = Key('D', true), ['E'] = Key('E', true),
        ['F'] = Key('F', true), ['G'] = Key('G', true), ['H'] = Key('H', true), ['I'] = Key('I', true), ['J'] = Key('J', true),
        ['K'] = Key('K', true), ['L'] = Key('L', true), ['M'] = Key('M', true), ['N'] = Key('N', true), ['O'] = Key('O', true),
        ['P'] = Key('P', true), ['Q'] = Key('Q', true), ['R'] = Key('R', true), ['S'] = Key('S', true), ['T'] = Key('T', true),
        ['U'] = Key('U', true), ['V'] = Key('V', true), ['W'] = Key('W', true), ['X'] = Key('X', true), ['Y'] = Key('Y', true),
        ['Z'] = Key('Z', true),
        ['`'] = Key(VkOem3), ['~'] = Key(VkOem3, true),
        ['1'] = Key('1'), ['!'] = Key('1', true),
        ['2'] = Key('2'), ['@'] = Key('2', true),
        ['3'] = Key('3'), ['#'] = Key('3', true),
        ['4'] = Key('4'), ['$'] = Key('4', true),
        ['5'] = Key('5'), ['%'] = Key('5', true),
        ['6'] = Key('6'), ['^'] = Key('6', true),
        ['7'] = Key('7'), ['&'] = Key('7', true),
        ['8'] = Key('8'), ['*'] = Key('8', true),
        ['9'] = Key('9'), ['('] = Key('9', true),
        ['0'] = Key('0'), [')'] = Key('0', true),
        ['-'] = Key(VkOemMinus), ['_'] = Key(VkOemMinus, true),
        ['='] = Key(VkOemPlus), ['+'] = Key(VkOemPlus, true),
        ['['] = Key(VkOem4), ['{'] = Key(VkOem4, true),
        [']'] = Key(VkOem6), ['}'] = Key(VkOem6, true),
        ['\\'] = Key(VkOem5), ['|'] = Key(VkOem5, true),
        [';'] = Key(VkOem1), [':'] = Key(VkOem1, true),
        ['\''] = Key(VkOem7), ['"'] = Key(VkOem7, true),
        [','] = Key(VkOemComma), ['<'] = Key(VkOemComma, true),
        ['.'] = Key(VkOemPeriod), ['>'] = Key(VkOemPeriod, true),
        ['/'] = Key(VkOem2), ['?'] = Key(VkOem2, true)
    };

    // Таблица для печати русского текста виртуальными клавишами в русской раскладке.
    private static readonly Dictionary<char, KeyStrokeInfo> RussianKeys = new()
    {
        ['й'] = Key('Q'), ['ц'] = Key('W'), ['у'] = Key('E'), ['к'] = Key('R'), ['е'] = Key('T'),
        ['н'] = Key('Y'), ['г'] = Key('U'), ['ш'] = Key('I'), ['щ'] = Key('O'), ['з'] = Key('P'),
        ['х'] = Key(VkOem4), ['ъ'] = Key(VkOem6), ['ф'] = Key('A'), ['ы'] = Key('S'), ['в'] = Key('D'),
        ['а'] = Key('F'), ['п'] = Key('G'), ['р'] = Key('H'), ['о'] = Key('J'), ['л'] = Key('K'),
        ['д'] = Key('L'), ['ж'] = Key(VkOem1), ['э'] = Key(VkOem7), ['я'] = Key('Z'), ['ч'] = Key('X'),
        ['с'] = Key('C'), ['м'] = Key('V'), ['и'] = Key('B'), ['т'] = Key('N'), ['ь'] = Key('M'),
        ['б'] = Key(VkOemComma), ['ю'] = Key(VkOemPeriod), ['ё'] = Key(VkOem3),
        ['Й'] = Key('Q', true), ['Ц'] = Key('W', true), ['У'] = Key('E', true), ['К'] = Key('R', true), ['Е'] = Key('T', true),
        ['Н'] = Key('Y', true), ['Г'] = Key('U', true), ['Ш'] = Key('I', true), ['Щ'] = Key('O', true), ['З'] = Key('P', true),
        ['Х'] = Key(VkOem4, true), ['Ъ'] = Key(VkOem6, true), ['Ф'] = Key('A', true), ['Ы'] = Key('S', true), ['В'] = Key('D', true),
        ['А'] = Key('F', true), ['П'] = Key('G', true), ['Р'] = Key('H', true), ['О'] = Key('J', true), ['Л'] = Key('K', true),
        ['Д'] = Key('L', true), ['Ж'] = Key(VkOem1, true), ['Э'] = Key(VkOem7, true), ['Я'] = Key('Z', true), ['Ч'] = Key('X', true),
        ['С'] = Key('C', true), ['М'] = Key('V', true), ['И'] = Key('B', true), ['Т'] = Key('N', true), ['Ь'] = Key('M', true),
        ['Б'] = Key(VkOemComma, true), ['Ю'] = Key(VkOemPeriod, true), ['Ё'] = Key(VkOem3, true),
        ['.'] = Key(VkOem2), [','] = Key(VkOem2, true),
        ['1'] = Key('1'), ['!'] = Key('1', true),
        ['2'] = Key('2'), ['"'] = Key('2', true),
        ['3'] = Key('3'), ['№'] = Key('3', true),
        ['4'] = Key('4'), [';'] = Key('4', true),
        ['5'] = Key('5'), ['%'] = Key('5', true),
        ['6'] = Key('6'), [':'] = Key('6', true),
        ['7'] = Key('7'), ['?'] = Key('7', true),
        ['8'] = Key('8'), ['*'] = Key('8', true),
        ['9'] = Key('9'), ['('] = Key('9', true),
        ['0'] = Key('0'), [')'] = Key('0', true),
        ['-'] = Key(VkOemMinus), ['_'] = Key(VkOemMinus, true),
        ['='] = Key(VkOemPlus), ['+'] = Key(VkOemPlus, true),
        ['\\'] = Key(VkOem5), ['/'] = Key(VkOem5, true)
    };

    /// <summary>
    /// Определяет раскладку текста, если вызывающий код не передал предпочтительную.
    /// </summary>
    public static TextKeyboardLayout DetectLayout(string text, TextKeyboardLayout preferredLayout)
    {
        if (preferredLayout != TextKeyboardLayout.Unknown)
        {
            // Вызывающий код уже знает раскладку результата, например из LayoutConverter.
            return preferredLayout;
        }

        var latin = 0;
        var cyrillic = 0;
        foreach (var ch in text)
        {
            if (ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
            {
                latin++;
            }
            else if (ch is >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё')
            {
                cyrillic++;
            }
        }

        return cyrillic > latin ? TextKeyboardLayout.Russian : TextKeyboardLayout.English;
    }

    /// <summary>
    /// Пытается набрать текст виртуальными клавишами выбранной раскладки.
    /// </summary>
    public static bool TrySendText(string text, TextKeyboardLayout layout, out string? error)
    {
        if (!TryCreateKeyStrokes(text, layout, out var keyStrokes, out error))
        {
            return false;
        }

        return TrySendKeyStrokes(keyStrokes, out error);
    }

    /// <summary>
    /// Переигрывает сохранённые physical keystrokes. Это наиболее близкий к Punto/Caramba режим.
    /// </summary>
    public static bool TrySendKeyStrokes(IReadOnlyList<TrackedKeyStroke> keyStrokes, out string? error)
    {
        error = null;
        var nativeKeyStrokes = keyStrokes
            .Select(keyStroke => new NativeMethods.VirtualKeyStroke((ushort)keyStroke.VirtualKey, keyStroke.Shift))
            .ToArray();

        if (NativeMethods.SendVirtualKeyStrokes(nativeKeyStrokes))
        {
            return true;
        }

        error = NativeMethods.LastWin32Exception().Message;
        return false;
    }

    /// <summary>
    /// Создаёт physical keystrokes из текста, если все символы поддержаны таблицей.
    /// </summary>
    public static bool TryCreateKeyStrokes(
        string text,
        TextKeyboardLayout layout,
        out IReadOnlyList<TrackedKeyStroke> keyStrokes,
        out string? error)
    {
        layout = DetectLayout(text, layout);
        var map = layout == TextKeyboardLayout.Russian ? RussianKeys : EnglishKeys;
        var result = new List<TrackedKeyStroke>();
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '\r')
            {
                // Windows-строки CRLF отправляются как один Enter, чтобы не удвоить перенос.
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                result.Add(new TrackedKeyStroke(VkReturn, Shift: false));
                continue;
            }

            if (ch == '\n')
            {
                result.Add(new TrackedKeyStroke(VkReturn, Shift: false));
                continue;
            }

            if (ch == '\t')
            {
                result.Add(new TrackedKeyStroke(VkTab, Shift: false));
                continue;
            }

            if (ch == ' ')
            {
                result.Add(new TrackedKeyStroke(VkSpace, Shift: false));
                continue;
            }

            if (!map.TryGetValue(ch, out var key))
            {
                // Не падаем и не используем clipboard fallback: неподдержанный символ просто делает direct input невозможным.
                keyStrokes = [];
                error = $"Unsupported character for direct keyboard input: U+{(int)ch:X4}.";
                return false;
            }

            result.Add(new TrackedKeyStroke(key.VirtualKey, key.Shift));
        }

        keyStrokes = result;
        error = null;
        return true;
    }

    /// <summary>
    /// Удобный factory для буквенно-цифровых virtual keys.
    /// </summary>
    private static KeyStrokeInfo Key(char virtualKey, bool shift = false)
    {
        return new KeyStrokeInfo((ushort)virtualKey, shift);
    }

    /// <summary>
    /// Удобный factory для OEM virtual keys.
    /// </summary>
    private static KeyStrokeInfo Key(ushort virtualKey, bool shift = false)
    {
        return new KeyStrokeInfo(virtualKey, shift);
    }

    private readonly record struct KeyStrokeInfo(ushort VirtualKey, bool Shift);
}
