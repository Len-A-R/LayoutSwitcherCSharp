using System.Collections.Frozen;
using System.Text;

namespace LayoutSwitcher.Core;

/// <summary>
/// Конвертирует текст между стандартными раскладками Windows EN/RU.
/// Класс не зависит от текущей системной раскладки: он работает только по таблице соответствия клавиш.
/// </summary>
public sealed class LayoutConverter
{
    /// <summary>
    /// Направление преобразования для символа или всей строки.
    /// </summary>
    private enum ConversionDirection
    {
        Unknown,
        EnglishToRussian,
        RussianToEnglish
    }

    // Таблица физического соответствия клавиш стандартной EN/RU раскладки Windows.
    private static readonly KeyMapping[] KeyMappings =
    [
        new('q', 'Q', 'й', 'Й'),
        new('w', 'W', 'ц', 'Ц'),
        new('e', 'E', 'у', 'У'),
        new('r', 'R', 'к', 'К'),
        new('t', 'T', 'е', 'Е'),
        new('y', 'Y', 'н', 'Н'),
        new('u', 'U', 'г', 'Г'),
        new('i', 'I', 'ш', 'Ш'),
        new('o', 'O', 'щ', 'Щ'),
        new('p', 'P', 'з', 'З'),
        new('[', '{', 'х', 'Х'),
        new(']', '}', 'ъ', 'Ъ'),
        new('a', 'A', 'ф', 'Ф'),
        new('s', 'S', 'ы', 'Ы'),
        new('d', 'D', 'в', 'В'),
        new('f', 'F', 'а', 'А'),
        new('g', 'G', 'п', 'П'),
        new('h', 'H', 'р', 'Р'),
        new('j', 'J', 'о', 'О'),
        new('k', 'K', 'л', 'Л'),
        new('l', 'L', 'д', 'Д'),
        new(';', ':', 'ж', 'Ж'),
        new('\'', '"', 'э', 'Э'),
        new('z', 'Z', 'я', 'Я'),
        new('x', 'X', 'ч', 'Ч'),
        new('c', 'C', 'с', 'С'),
        new('v', 'V', 'м', 'М'),
        new('b', 'B', 'и', 'И'),
        new('n', 'N', 'т', 'Т'),
        new('m', 'M', 'ь', 'Ь'),
        new(',', '<', 'б', 'Б'),
        new('.', '>', 'ю', 'Ю'),
        new('/', '?', '.', ','),
        new('`', '~', 'ё', 'Ё'),

        new('1', '!', '1', '!'),
        new('2', '@', '2', '"'),
        new('3', '#', '3', '№'),
        new('4', '$', '4', ';'),
        new('5', '%', '5', '%'),
        new('6', '^', '6', ':'),
        new('7', '&', '7', '?'),
        new('8', '*', '8', '*'),
        new('9', '(', '9', '('),
        new('0', ')', '0', ')'),
        new('-', '_', '-', '_'),
        new('=', '+', '=', '+'),
        new('\\', '|', '\\', '/')
    ];

    private static readonly FrozenDictionary<char, char> EnglishToRussian =
        BuildDictionary(mapping => [(mapping.English, mapping.Russian), (mapping.EnglishShifted, mapping.RussianShifted)]);

    private static readonly FrozenDictionary<char, char> RussianToEnglish =
        BuildDictionary(mapping => [(mapping.Russian, mapping.English), (mapping.RussianShifted, mapping.EnglishShifted)]);

    /// <summary>
    /// Возвращает только преобразованный текст. Используется тестами и простыми сценариями.
    /// </summary>
    public string ConvertLayout(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var globalDirection = DetectGlobalDirection(text);
        return ConvertLayout(text, globalDirection);
    }

    /// <summary>
    /// Возвращает преобразованный текст и целевую раскладку для активного окна.
    /// </summary>
    public LayoutConversionResult ConvertLayoutWithInfo(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new LayoutConversionResult(string.Empty, TextKeyboardLayout.Unknown);
        }

        var globalDirection = DetectGlobalDirection(text);
        return new LayoutConversionResult(ConvertLayout(text, globalDirection), GetTargetLayout(globalDirection));
    }

    /// <summary>
    /// Применяет выбранное направление к каждому символу строки.
    /// Для неоднозначных знаков пунктуации направление берётся от ближайшей буквы.
    /// </summary>
    private static string ConvertLayout(string text, ConversionDirection globalDirection)
    {
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            var direction = DetectCharacterDirection(ch);
            if (direction == ConversionDirection.Unknown)
            {
                direction = FindNearestDirection(text, i, globalDirection);
            }

            result.Append(ConvertCharacter(ch, direction));
        }

        return result.ToString();
    }

    /// <summary>
    /// Преобразует направление конвертации в раскладку, которую нужно включить после замены.
    /// </summary>
    private static TextKeyboardLayout GetTargetLayout(ConversionDirection direction)
    {
        return direction switch
        {
            ConversionDirection.EnglishToRussian => TextKeyboardLayout.Russian,
            ConversionDirection.RussianToEnglish => TextKeyboardLayout.English,
            _ => TextKeyboardLayout.Unknown
        };
    }

    /// <summary>
    /// Преобразует один символ, сохраняя регистр и поддерживаемые shifted-символы.
    /// </summary>
    private static char ConvertCharacter(char ch, ConversionDirection direction)
    {
        return direction switch
        {
            ConversionDirection.EnglishToRussian when EnglishToRussian.TryGetValue(ch, out var converted) => converted,
            ConversionDirection.RussianToEnglish when RussianToEnglish.TryGetValue(ch, out var converted) => converted,
            _ when EnglishToRussian.TryGetValue(ch, out var converted) && !RussianToEnglish.ContainsKey(ch) => converted,
            _ when RussianToEnglish.TryGetValue(ch, out var converted) && !EnglishToRussian.ContainsKey(ch) => converted,
            _ => ch
        };
    }

    /// <summary>
    /// Определяет направление по конкретной букве.
    /// </summary>
    private static ConversionDirection DetectCharacterDirection(char ch)
    {
        if (IsLatinLetter(ch))
        {
            return ConversionDirection.EnglishToRussian;
        }

        return IsCyrillicLetter(ch) ? ConversionDirection.RussianToEnglish : ConversionDirection.Unknown;
    }

    /// <summary>
    /// Определяет преобладающее направление по количеству латинских и кириллических букв.
    /// </summary>
    private static ConversionDirection DetectGlobalDirection(string text)
    {
        var latin = 0;
        var cyrillic = 0;
        foreach (var ch in text)
        {
            if (IsLatinLetter(ch))
            {
                latin++;
            }
            else if (IsCyrillicLetter(ch))
            {
                cyrillic++;
            }
        }

        if (latin > cyrillic)
        {
            return ConversionDirection.EnglishToRussian;
        }

        if (cyrillic > latin)
        {
            return ConversionDirection.RussianToEnglish;
        }

        return ConversionDirection.Unknown;
    }

    /// <summary>
    /// Для пунктуации и цифр ищет ближайшую букву, чтобы понять, в какую сторону конвертировать символ.
    /// </summary>
    private static ConversionDirection FindNearestDirection(string text, int index, ConversionDirection fallback)
    {
        for (var offset = 1; index - offset >= 0 || index + offset < text.Length; offset++)
        {
            if (index - offset >= 0)
            {
                var left = DetectCharacterDirection(text[index - offset]);
                if (left != ConversionDirection.Unknown)
                {
                    return left;
                }
            }

            if (index + offset < text.Length)
            {
                var right = DetectCharacterDirection(text[index + offset]);
                if (right != ConversionDirection.Unknown)
                {
                    return right;
                }
            }
        }

        return fallback == ConversionDirection.Unknown
            ? ConversionDirection.EnglishToRussian
            : fallback;
    }

    /// <summary>
    /// Создаёт быстрый immutable dictionary для направления EN->RU или RU->EN.
    /// </summary>
    private static FrozenDictionary<char, char> BuildDictionary(Func<KeyMapping, (char Source, char Target)[]> selector)
    {
        var dictionary = new Dictionary<char, char>();
        foreach (var mapping in KeyMappings)
        {
            foreach (var pair in selector(mapping))
            {
                dictionary[pair.Source] = pair.Target;
            }
        }

        return dictionary.ToFrozenDictionary();
    }

    /// <summary>
    /// Проверяет латинские буквы, поддерживаемые стандартной клавиатурой.
    /// </summary>
    private static bool IsLatinLetter(char ch)
    {
        return ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    }

    /// <summary>
    /// Проверяет русские буквы, включая ё/Ё.
    /// </summary>
    private static bool IsCyrillicLetter(char ch)
    {
        return ch is >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё';
    }

    private readonly record struct KeyMapping(char English, char EnglishShifted, char Russian, char RussianShifted);
}
