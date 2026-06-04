using LayoutSwitcher.Core;

// Простой no-NuGet test harness: проект можно запускать без скачивания внешних пакетов.
var tests = new (string Name, Action Body)[]
{
    ("RU -> EN", LayoutConverterTests.RussianToEnglish),
    ("EN -> RU", LayoutConverterTests.EnglishToRussian),
    ("Target layout", LayoutConverterTests.TargetLayout),
    ("Preserve case", LayoutConverterTests.PreserveCase),
    ("Shifted symbols", LayoutConverterTests.ShiftedSymbols),
    ("Case converter upper/lower/invert", CaseConverterTests.UpperLowerInvert),
    ("Empty string handling", CommonTests.EmptyStringHandling),
    ("Mixed text handling", LayoutConverterTests.MixedText),
    ("Last word starts after cursor move", LastWordTrackerTests.StartsAfterCursorMove),
    ("Last word tracks physical keys", LastWordTrackerTests.TracksPhysicalKeys)
};

var failed = 0;
foreach (var test in tests)
{
    try
    {
        // Каждый тест - обычный Action; исключение означает провал.
        test.Body();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failed++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

if (failed > 0)
{
    Console.Error.WriteLine($"{failed} test(s) failed.");
    return 1;
}

Console.WriteLine("All tests passed.");
return 0;

internal static class LayoutConverterTests
{
    private static readonly LayoutConverter Converter = new();

    // Проверяет преобразование текста, набранного русскими буквами в неправильной раскладке.
    public static void RussianToEnglish()
    {
        AssertEqual("hello", Converter.ConvertLayout("руддщ"));
    }

    // Проверяет преобразование текста, набранного латинскими буквами вместо русских.
    public static void EnglishToRussian()
    {
        AssertEqual("привет", Converter.ConvertLayout("ghbdtn"));
    }

    // Проверяет сохранение регистра при конвертации раскладки.
    public static void PreserveCase()
    {
        AssertEqual("Привет", Converter.ConvertLayout("Ghbdtn"));
        AssertEqual("ПРИВЕТ", Converter.ConvertLayout("GHBDTN"));
        AssertEqual("Hello", Converter.ConvertLayout("Руддщ"));
    }

    // Проверяет, что converter возвращает целевую раскладку для последующего переключения клавиатуры.
    public static void TargetLayout()
    {
        var russian = Converter.ConvertLayoutWithInfo("Ghbdtn");
        AssertEqual("Привет", russian.Text);
        AssertEqual(TextKeyboardLayout.Russian.ToString(), russian.TargetLayout.ToString());

        var english = Converter.ConvertLayoutWithInfo("Руддщ");
        AssertEqual("Hello", english.Text);
        AssertEqual(TextKeyboardLayout.English.ToString(), english.TargetLayout.ToString());
    }

    // Проверяет смешанный текст: каждая часть должна конвертироваться по своей таблице.
    public static void MixedText()
    {
        AssertEqual("привет hello", Converter.ConvertLayout("ghbdtn руддщ"));
        AssertEqual("тест Test", Converter.ConvertLayout("ntcn Еуые"));
    }

    // Проверяет символы, которые вводятся с Shift и OEM-клавиш.
    public static void ShiftedSymbols()
    {
        AssertEqual("ХЖЭБЮ,Ё\"№;:?/", Converter.ConvertLayout("{:\"<>?~@#$^&|"));
        AssertEqual("~:\"<>?", Converter.ConvertLayout("ЁЖЭБЮ,"));
    }

    private static void AssertEqual(string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }
}

internal static class CaseConverterTests
{
    // Проверяет три варианта изменения регистра.
    public static void UpperLowerInvert()
    {
        AssertEqual("ПРИВЕТ HELLO", CaseConverter.ToUpper("Привет Hello"));
        AssertEqual("привет hello", CaseConverter.ToLower("Привет Hello"));
        AssertEqual("пРиВеТ hELLO 123", CaseConverter.InvertCase("ПрИвЕт Hello 123"));
    }

    private static void AssertEqual(string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }
}

internal static class CommonTests
{
    // Проверяет, что пустые и null-строки не приводят к исключениям.
    public static void EmptyStringHandling()
    {
        var converter = new LayoutConverter();
        AssertEqual(string.Empty, converter.ConvertLayout(string.Empty));
        AssertEqual(string.Empty, converter.ConvertLayout(null));
        AssertEqual(string.Empty, CaseConverter.ToUpper(string.Empty));
        AssertEqual(string.Empty, CaseConverter.ToLower(null));
        AssertEqual(string.Empty, CaseConverter.InvertCase(string.Empty));
    }

    private static void AssertEqual(string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }
}

internal static class LastWordTrackerTests
{
    // После перемещения курсора новый набор должен начать новое последнее слово.
    public static void StartsAfterCursorMove()
    {
        var tracker = new LastWordTracker();
        tracker.MarkCursorMoved();
        tracker.HandleTextInput("Ghb");

        if (!tracker.TryGetLastWord(out var word))
        {
            throw new InvalidOperationException("Expected a tracked word after fresh typing.");
        }

        if (!string.Equals("Ghb", word, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected 'Ghb', got '{word}'.");
        }
    }

    // Проверяет сохранение physical keystrokes, нужных для Punto/Caramba-подобного replay.
    public static void TracksPhysicalKeys()
    {
        var tracker = new LastWordTracker();
        tracker.HandleTextInput(new TrackedTextInput(
            "Ghb",
            [
                new TrackedKeyStroke('G', Shift: true),
                new TrackedKeyStroke('H', Shift: false),
                new TrackedKeyStroke('B', Shift: false)
            ]));

        if (!tracker.TryGetLastWordSnapshot(out var snapshot))
        {
            throw new InvalidOperationException("Expected a tracked word snapshot.");
        }

        if (!string.Equals("Ghb", snapshot.Text, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected 'Ghb', got '{snapshot.Text}'.");
        }

        if (snapshot.KeyStrokes.Count != 3 || snapshot.KeyStrokes[0] != new TrackedKeyStroke('G', Shift: true))
        {
            throw new InvalidOperationException("Expected tracked physical key strokes.");
        }
    }
}
