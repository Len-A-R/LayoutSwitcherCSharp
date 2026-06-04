namespace LayoutSwitcher.Core;

/// <summary>
/// Выполняет преобразования регистра без привязки к UI и Windows API.
/// Этот класс вынесен в Core, чтобы его можно было тестировать отдельно от tray-приложения.
/// </summary>
public static class CaseConverter
{
    /// <summary>
    /// Переводит строку в верхний регистр. Null трактуется как пустая строка.
    /// </summary>
    public static string ToUpper(string? text)
    {
        return string.IsNullOrEmpty(text) ? string.Empty : text.ToUpperInvariant();
    }

    /// <summary>
    /// Переводит строку в нижний регистр. Null трактуется как пустая строка.
    /// </summary>
    public static string ToLower(string? text)
    {
        return string.IsNullOrEmpty(text) ? string.Empty : text.ToLowerInvariant();
    }

    /// <summary>
    /// Инвертирует регистр каждой буквы, не меняя цифры, пробелы и знаки пунктуации.
    /// </summary>
    public static string InvertCase(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var ch = chars[i];
            if (char.IsUpper(ch))
            {
                chars[i] = char.ToLowerInvariant(ch);
            }
            else if (char.IsLower(ch))
            {
                chars[i] = char.ToUpperInvariant(ch);
            }
        }

        return new string(chars);
    }
}
